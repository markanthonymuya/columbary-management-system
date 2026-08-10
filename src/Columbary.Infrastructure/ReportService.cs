using System.Globalization;
using Columbary.Application;

namespace Columbary.Infrastructure;

public sealed class ReportService(string databasePath):IReportService
{
    public Task<ReportResult> GenerateAsync(string type,DateOnly begin,DateOnly end,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(end<begin)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        using var db=NativeSqliteDatabase.Open(databasePath);EnsureReportSchema(db);var b=begin.ToString("yyyy-MM-dd");var e=end.ToString("yyyy-MM-dd");
        return Task.FromResult(type switch
        {
            "Cash Position Report"=>CashPosition(db,begin,end,b,e),
            "Trial Balance"=>TrialBalance(db,begin,end,b,e),
            "Statement of Assets, Liabilities, and Fund Equity"=>FinancialPosition(db,begin,end,e),
            "Budget and Variance Report"=>BudgetVariance(db,begin,end,b,e),
            "Full-Year 2026 Consolidated Report"=>FullYearConsolidated(db,begin,end),
            "Outstanding Donor Accounts"=>Outstanding(db,begin,end),
            "Niche Inventory"=>Inventory(db,begin,end),
            _=>ReceiptsDisbursements(db,begin,end,b,e)
        });
    }
    private static ReportResult FullYearConsolidated(NativeSqliteDatabase db,DateOnly begin,DateOnly end)
    {
        var rows=new List<ReportRow>();decimal receipts=0,disbursements=0;
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='historical_records')")==1)
        {
            foreach(var x in db.Query("""
                SELECT h.document_type,l.account_code,a.name,SUM(l.amount_cents) amount_cents
                  FROM historical_records h JOIN historical_record_lines l ON l.historical_record_id=h.id
                  JOIN account_codes a ON a.code=l.account_code
                 WHERE h.verification_status='Verified' AND h.transaction_date BETWEEN ?1 AND ?2
                   AND h.document_type IN (0,1,3)
                 GROUP BY h.document_type,l.account_code,a.name ORDER BY h.document_type,l.account_code
                """,begin.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd")))
            {
                var amount=Cents(long.Parse(x["amount_cents"]!));var type=int.Parse(x["document_type"]!);
                var section=type==0?"Receipt":"Disbursement";if(type==0)receipts+=amount;else disbursements+=amount;
                rows.Add(new(section,x["account_code"]!,x["name"]!,"Jan–Jun verified historical",Money(amount),"Historical — non-posting"));
            }
        }
        var liveBegin=new DateOnly(2026,7,1)>begin?new DateOnly(2026,7,1):begin;
        if(end>=liveBegin)
        {
            var b=liveBegin.ToString("yyyy-MM-dd");var e=end.ToString("yyyy-MM-dd");
            foreach(var x in db.Query("""
                SELECT a.code,a.name,SUM(t.amount_cents) amount_cents FROM account_transactions t
                JOIN account_codes a ON a.code=t.account_code
                WHERE t.transaction_date BETWEEN ?1 AND ?2 AND t.transaction_kind IN (1,3,5) AND t.status='Posted'
                AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
                GROUP BY a.code,a.name ORDER BY a.code
                """,b,e))
            {var amount=Cents(long.Parse(x["amount_cents"]!));receipts+=amount;rows.Add(new("Receipt",x["code"]!,x["name"]!,"Jul–Dec posted ledger",Money(amount),"Live — posted"));}
            foreach(var x in db.Query("""
                SELECT code,name,SUM(amount_cents) amount_cents FROM (
                SELECT a.code,a.name,v.amount_cents FROM cash_check_vouchers v JOIN account_codes a ON a.code=v.account_code AND a.account_class='Expense'
                WHERE v.voucher_date BETWEEN ?1 AND ?2 AND v.status<>'Voided'
                UNION ALL
                SELECT a.code,a.name,p.amount_cents FROM petty_cash_vouchers p JOIN cash_check_vouchers v ON v.document_number=p.replenishment_check_voucher
                AND v.account_code='1010' AND v.status<>'Voided' JOIN account_codes a ON a.code=p.account_code AND a.account_class='Expense'
                WHERE v.voucher_date BETWEEN ?1 AND ?2) x GROUP BY code,name ORDER BY code
                """,b,e))
            {var amount=Cents(long.Parse(x["amount_cents"]!));disbursements+=amount;rows.Add(new("Disbursement",x["code"]!,x["name"]!,"Jul–Dec posted ledger",Money(amount),"Live — posted"));}
        }
        rows.Add(new("","FULL-YEAR SURPLUS / (DEFICIT)","","Receipts less disbursements",Money(receipts-disbursements),"Historical + live"));
        return new("Full-Year 2026 Consolidated Report",begin,end,["Section","Code","Account","Source period","Amount","Record basis"],rows,receipts,disbursements);
    }
    private static ReportResult CashPosition(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string b,string e)
    {
        var rows=new List<ReportRow>();decimal totalBeginning=0,totalReceipts=0,totalDisbursements=0,totalEnding=0;
        foreach(var x in db.Query("SELECT a.code,a.name,COALESCE(SUM(CASE WHEN j.voucher_date<?1 THEN l.debit_cents-l.credit_cents ELSE 0 END),0) beginning_cents,COALESCE(SUM(CASE WHEN j.voucher_date BETWEEN ?1 AND ?2 THEN l.debit_cents ELSE 0 END),0) receipt_cents,COALESCE(SUM(CASE WHEN j.voucher_date BETWEEN ?1 AND ?2 THEN l.credit_cents ELSE 0 END),0) disbursement_cents,COALESCE(SUM(CASE WHEN j.voucher_date<=?2 THEN l.debit_cents-l.credit_cents ELSE 0 END),0) ending_cents FROM account_codes a LEFT JOIN journal_voucher_lines l ON l.account_code=a.code LEFT JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' WHERE a.code IN ('1000','1010','1020') GROUP BY a.code,a.name ORDER BY a.code",b,e))
        {var beginning=Cents(long.Parse(x["beginning_cents"]!));var receipts=Cents(long.Parse(x["receipt_cents"]!));var disbursements=Cents(long.Parse(x["disbursement_cents"]!));var ending=Cents(long.Parse(x["ending_cents"]!));totalBeginning+=beginning;totalReceipts+=receipts;totalDisbursements+=disbursements;totalEnding+=ending;rows.Add(new(x["name"]!,Money(beginning),Money(receipts),Money(disbursements),Money(0),Money(ending)));}
        return new("Cash Position Report",begin,end,["Bank / Cash Account","Beginning Balance","Receipts (+)","Disbursements (-)","Adjustments","Ending Balance"],rows,totalReceipts,totalDisbursements);
    }
    private static void EnsureReportSchema(NativeSqliteDatabase db){foreach(var name in new[]{"deduction_amount_cents","sss_deduction_cents","philhealth_deduction_cents","pagibig_deduction_cents","other_payable_deduction_cents"})if(db.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('cash_check_vouchers') WHERE name='{name}'")==0)db.Execute($"ALTER TABLE cash_check_vouchers ADD COLUMN {name} INTEGER NOT NULL DEFAULT 0");db.Execute("CREATE TABLE IF NOT EXISTS report_budgets(period_begin TEXT NOT NULL,period_end TEXT NOT NULL,account_code TEXT NOT NULL,budget_cents INTEGER NOT NULL,recorded_by TEXT NOT NULL,updated_at TEXT NOT NULL,PRIMARY KEY(period_begin,period_end,account_code),FOREIGN KEY(account_code) REFERENCES account_codes(code))");}

    public Task<IReadOnlyList<BudgetAccountLine>> GetBudgetAsync(DateOnly begin,DateOnly end,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(end<begin)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        using var db=NativeSqliteDatabase.Open(databasePath);EnsureReportSchema(db);var b=begin.ToString("yyyy-MM-dd");var e=end.ToString("yyyy-MM-dd");
        IReadOnlyList<BudgetAccountLine> rows=db.Query("SELECT a.code,a.name,a.account_class,COALESCE(rb.budget_cents,0) budget_cents FROM account_codes a LEFT JOIN report_budgets rb ON rb.account_code=a.code AND rb.period_begin=?1 AND rb.period_end=?2 WHERE a.is_active=1 AND a.account_class IN ('Revenue','Expense') ORDER BY a.code",b,e).Select(x=>new BudgetAccountLine(x["code"]!,x["name"]!,x["account_class"]!,Cents(long.Parse(x["budget_cents"]!)))).ToList();
        return Task.FromResult(rows);
    }

    public Task SaveBudgetAsync(DateOnly begin,DateOnly end,IReadOnlyDictionary<string,decimal> amounts,string recordedBy,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(end<begin)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureReportSchema(db);var b=begin.ToString("yyyy-MM-dd");var e=end.ToString("yyyy-MM-dd");db.Execute("BEGIN IMMEDIATE");
        try{foreach(var item in amounts){if(item.Value<0)throw new InvalidOperationException("Budget amounts cannot be negative.");db.Execute("INSERT INTO report_budgets(period_begin,period_end,account_code,budget_cents,recorded_by,updated_at) VALUES(?1,?2,?3,?4,?5,?6) ON CONFLICT(period_begin,period_end,account_code) DO UPDATE SET budget_cents=excluded.budget_cents,recorded_by=excluded.recorded_by,updated_at=excluded.updated_at",b,e,item.Key,(long)Math.Round(item.Value*100m,MidpointRounding.AwayFromZero),recordedBy,DateTimeOffset.UtcNow.ToString("O"));}db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    private static ReportResult BudgetVariance(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string b,string e)
    {
        var rows=new List<ReportRow>();decimal budgetTotal=0,actualTotal=0,varianceTotal=0;
        foreach(var x in db.Query("SELECT a.code,a.name,a.account_class,COALESCE(rb.budget_cents,0) budget_cents,COALESCE(SUM(CASE WHEN j.id IS NULL THEN 0 WHEN a.account_class='Revenue' THEN l.credit_cents-l.debit_cents ELSE l.debit_cents-l.credit_cents END),0) actual_cents FROM account_codes a LEFT JOIN report_budgets rb ON rb.account_code=a.code AND rb.period_begin=?1 AND rb.period_end=?2 LEFT JOIN journal_voucher_lines l ON l.account_code=a.code LEFT JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date BETWEEN ?1 AND ?2 WHERE a.is_active=1 AND a.account_class IN ('Revenue','Expense') GROUP BY a.code,a.name,a.account_class,rb.budget_cents ORDER BY a.code",b,e)){var budget=Cents(long.Parse(x["budget_cents"]!));var actual=Cents(long.Parse(x["actual_cents"]!));var variance=x["account_class"]=="Revenue"?actual-budget:budget-actual;budgetTotal+=budget;actualTotal+=actual;varianceTotal+=variance;rows.Add(new(x["code"]!,x["name"]!,x["account_class"]!,Money(budget),Money(actual),$"{Money(variance)} {(variance>=0?"F":"U")}"));}
        return new("Budget and Variance Report",begin,end,["Code","Account","Class","Budget","Actual","Variance (F/U)"],rows,budgetTotal,actualTotal);
    }
    private static ReportResult ReceiptsDisbursements(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string b,string e)
    {
        var rows=new List<ReportRow>();decimal receipts=0,disbursements=0;
        var receiptData=db.Query("SELECT a.code,a.name,SUM(t.amount_cents) amount_cents FROM account_transactions t JOIN account_codes a ON a.code=t.account_code WHERE t.transaction_date BETWEEN ?1 AND ?2 AND t.transaction_kind IN (1,3,5) AND t.status='Posted' AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id) AND NOT (a.account_type='Receivable' AND t.transaction_date<'2026-07-01') GROUP BY a.code,a.name ORDER BY a.code",b,e);
        receipts=receiptData.Sum(x=>Cents(long.Parse(x["amount_cents"]!)));
        foreach(var x in receiptData){var amount=Cents(long.Parse(x["amount_cents"]!));rows.Add(new("Receipt",x["code"]!,x["name"]!,"",Money(amount),receipts==0?"0.00%":$"{amount/receipts:P2}"));}
        var disbursementData=db.Query("SELECT code,name,SUM(amount_cents) amount_cents FROM (SELECT a.code,a.name,v.amount_cents FROM cash_check_vouchers v JOIN account_codes a ON a.code=v.account_code AND a.account_class='Expense' WHERE v.voucher_date BETWEEN ?1 AND ?2 AND v.status<>'Voided' UNION ALL SELECT a.code,a.name,p.amount_cents FROM petty_cash_vouchers p JOIN cash_check_vouchers v ON v.document_number=p.replenishment_check_voucher AND v.account_code='1010' AND v.status<>'Voided' JOIN account_codes a ON a.code=p.account_code AND a.account_class='Expense' WHERE v.voucher_date BETWEEN ?1 AND ?2) check_paid_expenses GROUP BY code,name ORDER BY code",b,e);
        disbursements=disbursementData.Sum(x=>Cents(long.Parse(x["amount_cents"]!)));
        foreach(var x in disbursementData){var amount=Cents(long.Parse(x["amount_cents"]!));rows.Add(new("Disbursement",x["code"]!,x["name"]!,"",Money(amount),disbursements==0?"0.00%":$"{amount/disbursements:P2}"));}
        return new("Statement of Receipts and Disbursements",begin,end,["Section","Code","Account","", "Amount","Percent"],rows,receipts,disbursements);
    }
    private static ReportResult TrialBalance(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string b,string e)
    {
        var rows=new List<ReportRow>();decimal debit=0,credit=0;
        foreach(var x in db.Query("SELECT a.code,a.name,a.normal_balance,COALESCE(SUM(l.debit_cents-l.credit_cents),0) net FROM account_codes a JOIN journal_voucher_lines l ON l.account_code=a.code JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date BETWEEN ?1 AND ?2 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' GROUP BY a.code,a.name,a.normal_balance HAVING net<>0 ORDER BY a.code",b,e)){var net=Cents(long.Parse(x["net"]!));var d=net>0?net:0;var c=net<0?-net:0;debit+=d;credit+=c;rows.Add(new(x["code"]!,x["name"]!,x["normal_balance"]!,"Posted journal entries",d==0?"-":Money(d),c==0?"-":Money(c)));}
        return new("Trial Balance",begin,end,["Code","Account","Normal Balance","Basis","Debit","Credit"],rows,debit,credit);
    }
    private static ReportResult IncomeStatement(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string b,string e)
    {var rows=new List<ReportRow>();decimal revenue=0,expense=0;foreach(var x in db.Query("SELECT a.code,a.name,a.account_class,COALESCE(SUM(l.credit_cents-l.debit_cents),0) credit_net FROM account_codes a JOIN journal_voucher_lines l ON l.account_code=a.code JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date BETWEEN ?1 AND ?2 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' WHERE a.account_class IN ('Revenue','Expense') GROUP BY a.code,a.name,a.account_class ORDER BY a.code",b,e)){var amount=Cents(long.Parse(x["credit_net"]!));if(x["account_class"]=="Revenue"){revenue+=amount;rows.Add(new(x["code"]!,x["name"]!,"Revenue","Period activity","-",Money(amount)));}else{amount=-amount;expense+=amount;rows.Add(new(x["code"]!,x["name"]!,"Expense","Period activity",Money(amount),"-"));}}rows.Add(new("","NET SURPLUS / (DEFICIT)","Result","Revenue less expenses","-",Money(revenue-expense)));return new("Income and Expense Statement",begin,end,["Code","Account","Class","Basis","Expense","Revenue"],rows,expense,revenue);}
    private static ReportResult FinancialPosition(NativeSqliteDatabase db,DateOnly begin,DateOnly end,string e)
    {var rows=new List<ReportRow>();decimal debits=0,credits=0;foreach(var x in db.Query("SELECT a.code,a.name,a.account_class,COALESCE(SUM(l.debit_cents-l.credit_cents),0) net FROM account_codes a JOIN journal_voucher_lines l ON l.account_code=a.code JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date<=?1 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' WHERE a.account_class IN ('Asset','Liability','Equity') GROUP BY a.code,a.name,a.account_class HAVING net<>0 ORDER BY a.code",e)){var net=Cents(long.Parse(x["net"]!));var d=net>0?net:0;var c=net<0?-net:0;debits+=d;credits+=c;rows.Add(new(x["code"]!,x["name"]!,x["account_class"]!,"As of ending date",d==0?"-":Money(d),c==0?"-":Money(c)));}return new("Statement of Assets, Liabilities, and Fund Equity",begin,end,["Code","Account","Class","Basis","Debit Balance","Credit Balance"],rows,debits,credits);}
    private static ReportResult Outstanding(NativeSqliteDatabase db,DateOnly begin,DateOnly end)
    {
        var rows=new List<ReportRow>();decimal total=0;foreach(var x in db.Query("SELECT n.niche_code,c.full_name,c.email,COALESCE(SUM(CASE WHEN t.transaction_kind=0 THEN t.amount_cents WHEN t.transaction_kind IN (1,2) THEN -t.amount_cents ELSE 0 END),0) balance FROM niches n JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL JOIN customers c ON c.id=na.customer_id LEFT JOIN account_transactions t ON t.niche_id=n.id AND NOT (t.transaction_date<'2026-07-01' AND EXISTS(SELECT 1 FROM account_codes ac WHERE ac.code=t.account_code AND ac.account_type='Receivable')) WHERE NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id) GROUP BY n.id,n.niche_code,c.full_name,c.email HAVING balance>0 ORDER BY c.full_name")){var amount=Cents(long.Parse(x["balance"]!));total+=amount;rows.Add(new(x["niche_code"]!,x["full_name"]!,x["email"]??"No email","Outstanding","-",Money(amount)));}return new("Outstanding Donor Accounts",begin,end,["Niche","Donor","Email","Status","Payment","Balance"],rows,0,total);
    }
    private static ReportResult Inventory(NativeSqliteDatabase db,DateOnly begin,DateOnly end)
    {var rows=db.Query("SELECT n.block_code,COALESCE(b.name,n.block_code) block_name,n.status,COUNT(*) count,SUM(n.capacity) capacity FROM niches n LEFT JOIN columbary_blocks b ON b.code=n.block_code GROUP BY n.block_code,b.name,n.status ORDER BY COALESCE(b.display_order,9999),n.block_code,n.status").Select(x=>new ReportRow($"Block {x["block_code"]} — {x["block_name"]}",Status(x["status"]!),x["count"]!,x["capacity"]!,"-","-")).ToList();return new("Niche Inventory",begin,end,["Block","Status","Niches","Capacity","Assigned","Available"],rows,0,0);}
    private static string Status(string? value)=>value switch{"1"=>"Available","2"=>"Reserved","3"=>"Acquired-Vacant","4"=>"Interment Scheduled","5"=>"Occupied","6"=>"Full","9"=>"Non-Assignable",_=>"Other"};
    private static decimal Cents(long value)=>value/100m;private static string Money(decimal value)=>$"₱{value:N2}";
}
