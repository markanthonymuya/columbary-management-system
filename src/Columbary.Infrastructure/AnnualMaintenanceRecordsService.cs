using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class AnnualMaintenanceRecordsService(string databasePath):IAnnualMaintenanceRecordsService
{
    public Task<AnnualMaintenanceOverview> GetOverviewAsync(int year,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        var rateRow=db.Query("SELECT amount_cents,due_date FROM annual_rates WHERE coverage_year=?1",year).SingleOrDefault();
        var rows=db.Query("""
            SELECT aa.id,n.niche_code,c.full_name,c.email,aa.coverage_year,aa.standard_rate_cents,
                   aa.assessed_amount_cents,aa.applied_advance_cents,aa.status,
                   EXISTS(SELECT 1 FROM interments i WHERE i.niche_id=n.id AND i.interment_date IS NOT NULL) has_completed_inurnment
            FROM annual_assessments aa JOIN niches n ON n.id=aa.niche_id
            JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL
            JOIN customers c ON c.id=na.customer_id WHERE aa.coverage_year=?1 ORDER BY c.full_name,n.niche_code
            """,year);
        var items=rows.Select(x=>{var assessed=Cents(x,"assessed_amount_cents");var advance=Cents(x,"applied_advance_cents");return new AnnualMaintenanceRow(Guid.Parse(x["id"]!),x["niche_code"]!,x["full_name"]!,x["email"],year,Cents(x,"standard_rate_cents"),assessed,advance,Math.Max(0,assessed-advance),x["status"]!,x["has_completed_inurnment"]=="1");}).ToList();
        var unpaid=items.Where(x=>x.Balance>0).ToList();
        return Task.FromResult(new AnnualMaintenanceOverview(year,rateRow is null?null:Cents(rateRow,"amount_cents"),rateRow is null?null:DateOnly.Parse(rateRow["due_date"]!),unpaid.Sum(x=>x.Balance),unpaid,items));
    }

    public Task SetRateAndAssessAsync(int year,decimal rate,DateOnly dueDate,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();Money.RequirePositive(rate);if(year<2000||year>9999)throw new InvalidOperationException("Enter a valid coverage year.");
        using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.Ensure(db);var exists=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM annual_rates WHERE coverage_year=?1)",year)==1;
        if(exists&&user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may correct an existing annual rate.");
        var assessmentDate=DateOnly.FromDateTime(DateTime.Today);
        AccountingPeriodControl.RequireOpen(db,assessmentDate,"Annual maintenance assessment");
        var now=DateTimeOffset.UtcNow.ToString("O");var cents=ToCents(rate);db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(exists)db.Execute("UPDATE annual_rates SET amount_cents=?1,due_date=?2,remarks='Administrator rate correction' WHERE coverage_year=?3",cents,dueDate.ToString("yyyy-MM-dd"),year);
            else db.Execute("INSERT INTO annual_rates(id,coverage_year,amount_cents,assessment_date,due_date,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7)",Guid.NewGuid().ToString(),year,cents,assessmentDate.ToString("yyyy-MM-dd"),dueDate.ToString("yyyy-MM-dd"),now,user.UserId.ToString());
            var niches=db.Query("SELECT n.id FROM niches n JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL");
            foreach(var niche in niches)
            {
                var nicheId=niche["id"]!;var advances=db.Query("SELECT amount_cents,accepted_protected_rate_cents,is_fully_protected FROM advance_allocations WHERE niche_id=?1 AND coverage_year=?2",nicheId,year);
                var advance=advances.Sum(x=>Cents(x,"amount_cents"));var directIncome=AnnualIncomeForYear(db,nicheId,year);var prepaid=advance+directIncome;
                var protectedRate=advances.Where(x=>x["is_fully_protected"]=="1").Select(x=>Cents(x,"accepted_protected_rate_cents")).DefaultIfEmpty(rate).Min();
                var assessed=advances.Any(x=>x["is_fully_protected"]=="1")?protectedRate:rate;
                var existingApplied=CentsValue(db.QueryInt64("SELECT COALESCE((SELECT applied_advance_cents FROM annual_assessments WHERE niche_id=?1 AND coverage_year=?2),0)",nicheId,year));
                var applied=Math.Min(assessed,Math.Max(existingApplied,prepaid));var status=applied>=assessed?"Paid":"Outstanding";
                db.Execute("INSERT INTO annual_assessments(id,niche_id,coverage_year,standard_rate_cents,assessed_amount_cents,applied_advance_cents,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9) ON CONFLICT(niche_id,coverage_year) DO UPDATE SET standard_rate_cents=excluded.standard_rate_cents,assessed_amount_cents=excluded.assessed_amount_cents,applied_advance_cents=excluded.applied_advance_cents,status=excluded.status",
                    Guid.NewGuid().ToString(),nicheId,year,cents,ToCents(assessed),ToCents(applied),status,now,user.UserId.ToString());
                var description=$"Annual maintenance fee - {year}";var existingCharge=db.QueryText("SELECT t.id FROM account_transactions t WHERE t.niche_id=?1 AND t.transaction_kind=0 AND t.account_code='1200' AND t.description=?2 AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)",nicheId,description);
                var chargeAmount=Math.Max(0,assessed-Math.Min(assessed,prepaid));
                if(chargeAmount<=0)
                {
                    if(existingCharge is not null)DeleteAnnualCharge(db,existingCharge);
                }
                else if(existingCharge is null)
                {
                    var chargeId=Guid.NewGuid().ToString();db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,description,status,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,0,?3,'1200',?4,?5,'Posted',?6,?7,?8,?9)",chargeId,nicheId,assessmentDate.ToString("yyyy-MM-dd"),ToCents(chargeAmount),description,now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString());
                    SyncAnnualChargeJournal(db,chargeId,year,assessmentDate,ToCents(chargeAmount),description,now,user);
                }
                else
                {
                    db.Execute("UPDATE account_transactions SET amount_cents=?1 WHERE id=?2",ToCents(chargeAmount),existingCharge);
                    SyncAnnualChargeJournal(db,existingCharge,year,assessmentDate,ToCents(chargeAmount),description,now,user);
                }
            }
            AuditLog.Record(db,user,exists?"UpdateAnnualMaintenanceRate":"SetAnnualMaintenanceRate","AnnualRate",year.ToString(),$"Coverage year {year}; rate {rate:N2}; due {dueDate:yyyy-MM-dd}",exists?"Update":"Insert");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task RecordAdvancePaymentAsync(string nicheCode,int coverageYear,decimal amount,string receiptNumber,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();Money.RequirePositive(amount);receiptNumber=receiptNumber.Trim();if(!DocumentNumber.IsValidPhysicalReceipt(receiptNumber))throw new InvalidOperationException("Enter the actual five-digit physical receipt number.");
        using var db=NativeSqliteDatabase.Open(databasePath);if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions t WHERE t.document_number=?1 AND t.transaction_kind IN (1,2,3,5) AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id AND r.status='Posted'))",receiptNumber)==1)throw new InvalidOperationException($"Receipt {receiptNumber} has already been used.");
        var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode)??throw new InvalidOperationException("Niche was not found.");var protectedRate=CentsValue(db.QueryInt64("SELECT COALESCE((SELECT amount_cents FROM annual_rates ORDER BY coverage_year DESC LIMIT 1),1)"));
        var transactionId=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");var installation=InstallationId().ToString();db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,document_type,document_number,description,status,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,3,?3,'2500',?4,0,?5,?6,'Posted',?7,?8,?9,?10)",transactionId.ToString(),nicheId,DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),ToCents(amount),receiptNumber,$"Advance annual maintenance trust fund payment for {coverageYear}",now,user.UserId.ToString(),installation,Guid.NewGuid().ToString());
            var journal=Guid.NewGuid().ToString();db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,'AccountTransaction',?10)",journal,$"AT-{transactionId.ToString("N")[..8]}",DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),receiptNumber,$"Annual maintenance trust fund payment for {coverageYear}",now,user.UserId.ToString(),installation,Guid.NewGuid().ToString(),transactionId.ToString());
            db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,'1000',?3,0)",Guid.NewGuid().ToString(),journal,ToCents(amount));db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,'2500',0,?3)",Guid.NewGuid().ToString(),journal,ToCents(amount));
            var fullyProtected=amount>=protectedRate?1:0;db.Execute("INSERT INTO advance_allocations(id,payment_transaction_id,niche_id,coverage_year,amount_cents,accepted_protected_rate_cents,is_fully_protected,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9)",Guid.NewGuid().ToString(),transactionId.ToString(),nicheId,coverageYear,ToCents(amount),ToCents(protectedRate),fullyProtected,now,user.UserId.ToString());
            var assessment=db.Query("SELECT assessed_amount_cents FROM annual_assessments WHERE niche_id=?1 AND coverage_year=?2",nicheId,coverageYear).SingleOrDefault();
            if(assessment is not null){var assessed=long.Parse(assessment["assessed_amount_cents"]!,CultureInfo.InvariantCulture);var total=db.QueryInt64("SELECT COALESCE(SUM(amount_cents),0) FROM advance_allocations WHERE niche_id=?1 AND coverage_year=?2",nicheId,coverageYear);var applied=Math.Min(assessed,total);db.Execute("UPDATE annual_assessments SET applied_advance_cents=?1,status=?2 WHERE niche_id=?3 AND coverage_year=?4",applied,applied>=assessed?"Paid":"Outstanding",nicheId,coverageYear);}
            db.Execute("UPDATE document_sequences SET next_value=MAX(next_value,?1),updated_utc=CURRENT_TIMESTAMP,updated_by_user_id=?2 WHERE document_type=0",DocumentNumber.ParseSequence(receiptNumber)+1,user.UserId.ToString());AuditLog.Record(db,user,"RecordAnnualMaintenanceAdvance","AccountTransaction",transactionId.ToString(),$"Niche {nicheCode}; coverage {coverageYear}; receipt {receiptNumber}; amount {amount:N2}","Insert");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }
    private static decimal Cents(IReadOnlyDictionary<string,string?> row,string key)=>long.Parse(row[key]??"0",CultureInfo.InvariantCulture)/100m;
    private static decimal CentsValue(long value)=>value/100m;
    private static long ToCents(decimal value)=>decimal.ToInt64(decimal.Round(value*100m));
    private static decimal AnnualIncomeForYear(NativeSqliteDatabase db,string nicheId,int year)
    {
        var rows=db.Query("""
            SELECT t.amount_cents,t.description FROM account_transactions t
            WHERE t.niche_id=?1 AND t.account_code IN ('2500','4200') AND t.status='Posted' AND t.transaction_kind IN (1,2,3)
              AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
            """,nicheId);
        var pattern=$@"(?<!\d){year}(?!\d)";
        return rows.Where(x=>!string.IsNullOrWhiteSpace(x["description"])&&Regex.IsMatch(x["description"]!,pattern,RegexOptions.CultureInvariant))
            .Sum(x=>Cents(x,"amount_cents"));
    }
    private static void DeleteAnnualCharge(NativeSqliteDatabase db,string chargeId)
    {
        var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",chargeId);
        if(journal is not null){db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);}
        db.Execute("DELETE FROM account_transactions WHERE id=?1",chargeId);
    }
    private static void SyncAnnualChargeJournal(NativeSqliteDatabase db,string chargeId,int year,DateOnly postingDate,long amount,string description,string now,AuthenticatedUser user)
    {
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='source_type'")==0)return;
        var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",chargeId);
        if(journal is null)
        {
            journal=Guid.NewGuid().ToString();db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,'AccountTransaction',?10)",journal,$"AM-{year}-{chargeId.Replace("-","")[..6]}",postingDate.ToString("yyyy-MM-dd"),year.ToString(),description,now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),chargeId);
        }
        else db.Execute("UPDATE journal_vouchers SET voucher_date=?1,reference=?2,explanation=?3 WHERE id=?4",postingDate.ToString("yyyy-MM-dd"),year.ToString(),description,journal);
        db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);
        db.Execute("UPDATE journal_vouchers SET status='Non-Posting',explanation=?1 WHERE id=?2",$"{description} — operational receivable only under cash basis",journal);
    }
    private static Guid InstallationId(){var bytes=SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName));return new Guid(bytes.AsSpan(0,16));}
}
