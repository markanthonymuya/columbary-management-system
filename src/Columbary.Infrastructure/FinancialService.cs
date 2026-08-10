using System.Globalization;
using System.Text;
using System.Text.Json;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class FinancialService(string databasePath) : IFinancialService
{
    private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid LineageId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public Task<IReadOnlyList<AccountCodeOption>> GetAccountCodesAsync(TransactionKind kind,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var rows = kind == TransactionKind.Payment
            ? db.Query("SELECT code,name,category,CASE WHEN account_class='Revenue' OR code GLOB '4[0-9][0-9][0-9]' THEN 'Donation' ELSE account_type END account_type FROM account_codes WHERE is_active=1 AND (code GLOB '1[0-9][0-9][0-9]' OR code GLOB '2[0-9][0-9][0-9]' OR code GLOB '4[0-9][0-9][0-9]') ORDER BY code")
            : db.Query("SELECT code,name,category,account_type FROM account_codes WHERE is_active=1 AND account_type=?1 ORDER BY code",
                kind switch{TransactionKind.Donation=>"Donation",TransactionKind.CustomerAdvance=>"CustomerAdvance",_=>"Receivable"});
        return Task.FromResult<IReadOnlyList<AccountCodeOption>>(rows.Select(x => new AccountCodeOption(
            x["code"]!, x["name"]!, x["category"]!, x["account_type"]!)).ToList());
    }

    public Task<string> SuggestNextReceiptNumberAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var next = db.QueryInt64("SELECT next_value FROM document_sequences WHERE document_type=0");
        return Task.FromResult(DocumentNumber.Format(DocumentType.AcknowledgementReceipt, next));
    }

    public Task<string> SuggestInvoiceNumberAsync(CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var next=db.QueryInt64("SELECT next_value FROM document_sequences WHERE document_type=4");return Task.FromResult(DocumentNumber.Format(DocumentType.Invoice,next));
    }

    public async Task<DonorInvoice> CreateInvoiceAsync(string nicheCode,DateOnly invoiceDate,DateOnly dueDate,IReadOnlyList<string> accountCodes,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(dueDate<invoiceDate)throw new InvalidOperationException("Due date cannot be earlier than the invoice date.");var account=await GetAccountAsync(nicheCode,cancellationToken);var selected=(account.OpenReceivables??[]).Where(x=>accountCodes.Contains(x.AccountCode,StringComparer.OrdinalIgnoreCase)).Select(x=>new InvoiceLine(x.AccountCode,x.AccountName,x.Balance)).ToList();if(selected.Count==0)throw new InvalidOperationException("Select at least one unpaid charge for the invoice.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode)??throw new InvalidOperationException("Niche was not found.");var sequence=db.QueryInt64("SELECT next_value FROM document_sequences WHERE document_type=4");var number=DocumentNumber.Format(DocumentType.Invoice,sequence);var id=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO invoices(id,invoice_number,niche_id,invoice_date,due_date,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,'Issued',?6,?7)",id.ToString(),number,nicheId,invoiceDate.ToString("yyyy-MM-dd"),dueDate.ToString("yyyy-MM-dd"),now,user.UserId.ToString());var line=0;foreach(var x in selected)db.Execute("INSERT INTO invoice_lines(id,invoice_id,line_number,account_code,description,amount_cents) VALUES(?1,?2,?3,?4,?5,?6)",Guid.NewGuid().ToString(),id.ToString(),++line,x.AccountCode,x.Description,ToCents(x.Amount));db.Execute("UPDATE document_sequences SET next_value=?1,updated_utc=?2,updated_by_user_id=?3 WHERE document_type=4",sequence+1,now,user.UserId.ToString());AuditLog.Record(db,user,"CreateInvoice","Invoice",id.ToString(),$"{number}; niche {nicheCode}; due {dueDate:yyyy-MM-dd}; total {selected.Sum(x=>x.Amount):N2}","Insert");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return new DonorInvoice(id,number,invoiceDate,dueDate,nicheCode,account.CustomerName,selected,selected.Sum(x=>x.Amount),user.DisplayName);
    }

    public async Task<DonorInvoice> GetOrCreateAnnualMaintenanceInvoiceAsync(string nicheCode,int coverageYear,DateOnly invoiceDate,DateOnly dueDate,decimal balance,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();Money.RequirePositive(balance);var account=await GetAccountAsync(nicheCode,cancellationToken);using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);
        var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode)??throw new InvalidOperationException("Niche was not found.");var description=$"Annual Maintenance Fee – {coverageYear}";
        var existing=db.Query("""
            SELECT i.id,i.invoice_number,i.invoice_date FROM invoices i
            JOIN invoice_lines l ON l.invoice_id=i.id
            WHERE i.niche_id=?1 AND i.status<>'Deleted' AND l.account_code='1200' AND l.description=?2
            ORDER BY i.created_utc DESC LIMIT 1
            """,nicheId,description).SingleOrDefault();
        var now=DateTimeOffset.UtcNow.ToString("O");var cents=ToCents(balance);Guid id;string number;DateOnly originalDate;
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(existing is null)
            {
                var sequence=db.QueryInt64("SELECT next_value FROM document_sequences WHERE document_type=4");number=DocumentNumber.Format(DocumentType.Invoice,sequence);id=Guid.NewGuid();originalDate=invoiceDate;
                db.Execute("INSERT INTO invoices(id,invoice_number,niche_id,invoice_date,due_date,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,'Issued',?6,?7)",id.ToString(),number,nicheId,invoiceDate.ToString("yyyy-MM-dd"),dueDate.ToString("yyyy-MM-dd"),now,user.UserId.ToString());
                db.Execute("INSERT INTO invoice_lines(id,invoice_id,line_number,account_code,description,amount_cents) VALUES(?1,?2,1,'1200',?3,?4)",Guid.NewGuid().ToString(),id.ToString(),description,cents);
                db.Execute("UPDATE document_sequences SET next_value=?1,updated_utc=?2,updated_by_user_id=?3 WHERE document_type=4",sequence+1,now,user.UserId.ToString());
                AuditLog.Record(db,user,"CreateAnnualMaintenanceInvoice","Invoice",id.ToString(),$"{number}; niche {nicheCode}; coverage {coverageYear}; due {dueDate:yyyy-MM-dd}; balance {balance:N2}","Insert");
            }
            else
            {
                id=Guid.Parse(existing["id"]!);number=existing["invoice_number"]!;originalDate=DateOnly.Parse(existing["invoice_date"]!);
                db.Execute("UPDATE invoices SET due_date=?1,status='Issued' WHERE id=?2",dueDate.ToString("yyyy-MM-dd"),id.ToString());
                db.Execute("UPDATE invoice_lines SET amount_cents=?1 WHERE invoice_id=?2 AND account_code='1200' AND description=?3",cents,id.ToString(),description);
                AuditLog.Record(db,user,"RefreshAnnualMaintenanceInvoice","Invoice",id.ToString(),$"{number}; niche {nicheCode}; coverage {coverageYear}; current balance {balance:N2}","Update");
            }
            db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}
        return new DonorInvoice(id,number,originalDate,dueDate,nicheCode,account.CustomerName,[new InvoiceLine("1200",description,balance)],balance,user.DisplayName);
    }

    public Task<IReadOnlyList<IssuedInvoiceItem>> GetInvoicesAsync(string nicheCode,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var rows=db.Query("SELECT i.id,i.invoice_number,i.invoice_date,i.due_date,i.status,i.deletion_reason,u.display_name,COALESCE(SUM(l.amount_cents),0) total_cents FROM invoices i JOIN niches n ON n.id=i.niche_id JOIN users u ON u.id=i.created_by_user_id LEFT JOIN invoice_lines l ON l.invoice_id=i.id WHERE n.niche_code=?1 AND i.status<>'Deleted' GROUP BY i.id ORDER BY i.invoice_date DESC,i.invoice_number DESC",nicheCode);return Task.FromResult<IReadOnlyList<IssuedInvoiceItem>>(rows.Select(x=>new IssuedInvoiceItem(Guid.Parse(x["id"]!),x["invoice_number"]!,DateOnly.Parse(x["invoice_date"]!),DateOnly.Parse(x["due_date"]!),long.Parse(x["total_cents"]!)/100m,x["status"]!,x["deletion_reason"],x["display_name"]!)).ToList());
    }

    public Task<IReadOnlyList<ManagedInvoiceItem>> SearchInvoicesAsync(DateOnly beginning,DateOnly ending,string? search,bool includeDeleted=true,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(ending<beginning)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var term=$"%{(search??"").Trim()}%";
        var rows=db.Query("""
            SELECT i.id,i.invoice_number,i.invoice_date,i.due_date,n.niche_code,COALESCE(c.full_name,'') donor_name,
                   GROUP_CONCAT(l.description,'; ') descriptions,COALESCE(SUM(l.amount_cents),0) total_cents,
                   i.status,i.deletion_reason,u.display_name
            FROM invoices i JOIN niches n ON n.id=i.niche_id
            LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL
            LEFT JOIN customers c ON c.id=na.customer_id JOIN users u ON u.id=i.created_by_user_id
            LEFT JOIN invoice_lines l ON l.invoice_id=i.id
            WHERE i.invoice_date BETWEEN ?1 AND ?2 AND (?3=1 OR i.status<>'Deleted')
              AND (i.invoice_number LIKE ?4 OR n.niche_code LIKE ?4 OR COALESCE(c.full_name,'') LIKE ?4 OR COALESCE(l.description,'') LIKE ?4)
            GROUP BY i.id ORDER BY i.invoice_date DESC,i.invoice_number DESC
            """,beginning.ToString("yyyy-MM-dd"),ending.ToString("yyyy-MM-dd"),includeDeleted?1:0,term);
        return Task.FromResult<IReadOnlyList<ManagedInvoiceItem>>(rows.Select(x=>new ManagedInvoiceItem(Guid.Parse(x["id"]!),x["invoice_number"]!,DateOnly.Parse(x["invoice_date"]!),DateOnly.Parse(x["due_date"]!),x["niche_code"]!,x["donor_name"]!,x["descriptions"]??"",Cents(x,"total_cents"),x["status"]!,x["deletion_reason"],x["display_name"]!)).ToList());
    }

    public Task<DonorInvoice> GetInvoiceAsync(Guid invoiceId,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var x=db.Query("SELECT i.id,i.invoice_number,i.invoice_date,i.due_date,n.niche_code,c.full_name,u.display_name FROM invoices i JOIN niches n ON n.id=i.niche_id LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL LEFT JOIN customers c ON c.id=na.customer_id JOIN users u ON u.id=i.created_by_user_id WHERE i.id=?1",invoiceId.ToString()).SingleOrDefault()??throw new InvalidOperationException("Invoice was not found.");var lines=db.Query("SELECT account_code,description,amount_cents FROM invoice_lines WHERE invoice_id=?1 ORDER BY line_number",invoiceId.ToString()).Select(l=>new InvoiceLine(l["account_code"]!,l["description"]!,Cents(l,"amount_cents"))).ToList();return Task.FromResult(new DonorInvoice(invoiceId,x["invoice_number"]!,DateOnly.Parse(x["invoice_date"]!),DateOnly.Parse(x["due_date"]!),x["niche_code"]!,x["full_name"],lines,lines.Sum(l=>l.Amount),x["display_name"]!));
    }

    public Task UpdateInvoiceAsync(Guid invoiceId,DateOnly invoiceDate,DateOnly dueDate,string status,IReadOnlyList<InvoiceLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may edit an issued invoice.");if(dueDate<invoiceDate)throw new InvalidOperationException("Due date cannot be earlier than invoice date.");if(status is not ("Issued" or "Paid"))throw new InvalidOperationException("Status must be Issued or Paid.");var valid=lines.Where(x=>!string.IsNullOrWhiteSpace(x.AccountCode)&&!string.IsNullOrWhiteSpace(x.Description)&&x.Amount>0).ToList();if(valid.Count==0)throw new InvalidOperationException("Enter at least one valid invoice line.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var number=db.QueryText("SELECT invoice_number FROM invoices WHERE id=?1 AND status<>'Deleted'",invoiceId.ToString())??throw new InvalidOperationException("Deleted or missing invoices cannot be edited.");db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("UPDATE invoices SET invoice_date=?1,due_date=?2,status=?3 WHERE id=?4",invoiceDate.ToString("yyyy-MM-dd"),dueDate.ToString("yyyy-MM-dd"),status,invoiceId.ToString());db.Execute("DELETE FROM invoice_lines WHERE invoice_id=?1",invoiceId.ToString());var n=0;foreach(var line in valid)db.Execute("INSERT INTO invoice_lines(id,invoice_id,line_number,account_code,description,amount_cents) VALUES(?1,?2,?3,?4,?5,?6)",Guid.NewGuid().ToString(),invoiceId.ToString(),++n,line.AccountCode.Trim(),line.Description.Trim(),ToCents(line.Amount));AuditLog.Record(db,user,"UpdateInvoice","Invoice",invoiceId.ToString(),$"{number}; date {invoiceDate:yyyy-MM-dd}; due {dueDate:yyyy-MM-dd}; status {status}; total {valid.Sum(x=>x.Amount):N2}","Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task DeleteInvoiceAsync(Guid invoiceId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter the reason for deleting the invoice.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureInvoices(db);var number=db.QueryText("SELECT invoice_number FROM invoices WHERE id=?1 AND status<>'Deleted'",invoiceId.ToString())??throw new InvalidOperationException("The invoice was not found or has already been deleted.");var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE invoices SET status='Deleted',deletion_reason=?1,deleted_utc=?2,deleted_by_user_id=?3 WHERE id=?4",reason.Trim(),now,user.UserId.ToString(),invoiceId.ToString());AuditLog.Record(db,user,"DeleteInvoice","Invoice",invoiceId.ToString(),$"{number}; reason: {reason.Trim()}","Cancel");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task<bool> NeedsAcquisitionVerificationAsync(string nicheCode,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureAcquisitionVerifications(db);var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode);if(nicheId is null)return Task.FromResult(false);var unresolved=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions t WHERE t.niche_id=?1 AND (t.transaction_date='1900-01-01' OR t.transaction_date<'2026-07-01' AND t.account_code='1100' OR LOWER(COALESCE(t.description,'')) LIKE '%follow-up%' OR LOWER(COALESCE(t.description,'')) LIKE '%filed document%') AND NOT EXISTS(SELECT 1 FROM acquisition_payment_verifications v WHERE v.niche_id=t.niche_id))",nicheId)==1;return Task.FromResult(unresolved);
    }

    public async Task VerifyAcquisitionPaymentAsync(string nicheCode,AcquisitionPaymentVerification verification,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();var contract=Money.RequirePositive(verification.ContractAmount);var paid=decimal.Round(verification.VerifiedAmountPaid,2,MidpointRounding.AwayFromZero);if(paid<0||paid>contract)throw new InvalidOperationException("Verified payment must be between zero and the contract amount.");using(var check=NativeSqliteDatabase.Open(databasePath)){EnsureAcquisitionVerifications(check);var nicheId=check.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode)??throw new InvalidOperationException("Niche was not found.");if(check.QueryInt64("SELECT EXISTS(SELECT 1 FROM acquisition_payment_verifications WHERE niche_id=?1)",nicheId)==1)throw new InvalidOperationException("This acquisition payment has already been verified.");}var outstanding=contract-paid;if(outstanding>0)await PostAsync(new PostAccountTransactionRequest(nicheCode,TransactionKind.Charge,new DateOnly(2026,7,1),"1100",outstanding,null,$"Verified opening niche acquisition balance. Contract {contract:N2}; historical payment {paid:N2}; reference {verification.Reference}"),user,cancellationToken);using var db=NativeSqliteDatabase.Open(databasePath);EnsureAcquisitionVerifications(db);var id=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode)!;db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO acquisition_payment_verifications(id,niche_id,contract_amount_cents,verified_paid_cents,payment_date,reference,verified_utc,verified_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8)",Guid.NewGuid().ToString(),id,ToCents(contract),ToCents(paid),verification.PaymentDate?.ToString("yyyy-MM-dd"),EmptyToNull(verification.Reference),DateTimeOffset.UtcNow.ToString("O"),user.UserId.ToString());AuditLog.Record(db,user,"VerifyAcquisitionPayment","Niche",nicheCode,$"Contract {contract:N2}; historical payment {paid:N2}; outstanding {outstanding:N2}; date {verification.PaymentDate:yyyy-MM-dd}; reference {verification.Reference}","Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}
    }

    private static void EnsureAcquisitionVerifications(NativeSqliteDatabase db)=>db.Execute("CREATE TABLE IF NOT EXISTS acquisition_payment_verifications(id TEXT PRIMARY KEY,niche_id TEXT NOT NULL UNIQUE REFERENCES niches(id),contract_amount_cents INTEGER NOT NULL,verified_paid_cents INTEGER NOT NULL,payment_date TEXT,reference TEXT,verified_utc TEXT NOT NULL,verified_by_user_id TEXT NOT NULL REFERENCES users(id))");

    private static void EnsureInvoices(NativeSqliteDatabase db)
    {
        db.Execute("INSERT OR IGNORE INTO document_sequences(document_type,next_value,updated_utc) VALUES(4,1,CURRENT_TIMESTAMP)");db.Execute("CREATE TABLE IF NOT EXISTS invoices(id TEXT PRIMARY KEY,invoice_number TEXT NOT NULL UNIQUE,niche_id TEXT NOT NULL REFERENCES niches(id),invoice_date TEXT NOT NULL,due_date TEXT NOT NULL,status TEXT NOT NULL,created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id))");if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('invoices') WHERE name='deletion_reason'")==0)db.Execute("ALTER TABLE invoices ADD COLUMN deletion_reason TEXT");if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('invoices') WHERE name='deleted_utc'")==0)db.Execute("ALTER TABLE invoices ADD COLUMN deleted_utc TEXT");if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('invoices') WHERE name='deleted_by_user_id'")==0)db.Execute("ALTER TABLE invoices ADD COLUMN deleted_by_user_id TEXT REFERENCES users(id)");db.Execute("CREATE TABLE IF NOT EXISTS invoice_lines(id TEXT PRIMARY KEY,invoice_id TEXT NOT NULL REFERENCES invoices(id),line_number INTEGER NOT NULL,account_code TEXT NOT NULL REFERENCES account_codes(code),description TEXT NOT NULL,amount_cents INTEGER NOT NULL CHECK(amount_cents>0),UNIQUE(invoice_id,line_number))");
    }

    public Task<AccountSnapshot> GetAccountAsync(string nicheCode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var customer = db.QueryText("""
            SELECT c.full_name FROM niches n
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL
            LEFT JOIN customers c ON c.id=a.customer_id WHERE n.niche_code=?1
            """, nicheCode);
        var customerEmail = db.QueryText("""
            SELECT c.email FROM niches n
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL
            LEFT JOIN customers c ON c.id=a.customer_id WHERE n.niche_code=?1
            """, nicheCode);
        var rows = db.Query("""
            SELECT t.id,t.transaction_kind,t.transaction_date,t.account_code,a.name account_name,
                   t.amount_cents,t.document_number,t.description,t.reverses_transaction_id,
                   t.created_utc,u.display_name recorded_by
            FROM account_transactions t
            JOIN niches n ON n.id=t.niche_id
            JOIN account_codes a ON a.code=t.account_code
            JOIN users u ON u.id=t.created_by_user_id
            WHERE n.niche_code=?1
              AND NOT (a.account_type='Receivable' AND t.transaction_date<'2026-07-01')
            ORDER BY t.transaction_date,t.created_utc,t.id
            """, nicheCode);
        var reversed = rows.Where(x => Int(x,"transaction_kind") == (int)TransactionKind.Reversal)
            .Select(x => x["reverses_transaction_id"]).Where(x => x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = rows.Select(x => new AccountTransactionItem(
            Guid.Parse(x["id"]!), DateOnly.Parse(x["transaction_date"]!), (TransactionKind)Int(x,"transaction_kind"),
            x["account_code"]!, x["account_name"]!, Cents(x,"amount_cents"), x["document_number"], LegacyVerificationDescription(x),
            x["reverses_transaction_id"] is null ? null : Guid.Parse(x["reverses_transaction_id"]!),
            reversed.Contains(x["id"]!), x["recorded_by"]!, DateTimeOffset.Parse(x["created_utc"]!))).ToList();
        var active = items.Where(x => x.Kind != TransactionKind.Reversal && !x.IsReversed&&!IsLegacyAcquisitionVerification(x)).ToList();
        var charges = active.Where(x => x.Kind == TransactionKind.Charge).Sum(x => x.Amount);
        var payments = active.Where(x => x.Kind is TransactionKind.Payment or TransactionKind.Credit).Sum(x => x.Amount);
        var donations = active.Where(x => x.Kind == TransactionKind.Donation).Sum(x => x.Amount);
        var openReceivables=active.Where(x=>x.Kind is TransactionKind.Charge or TransactionKind.Payment or TransactionKind.Credit)
            .GroupBy(x=>new{x.AccountCode,x.AccountName}).Select(g=>BuildCurrentDue(g.Key.AccountCode,g.Key.AccountName,
                g.OrderBy(x=>x.Date).ThenBy(x=>x.Kind==TransactionKind.Charge?0:1).ThenBy(x=>x.RecordedAt)))
            .Where(x=>x.Balance>0).OrderBy(x=>x.AccountCode).ToList();
        var nicheIdForAnnual=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",nicheCode);
        if(nicheIdForAnnual is not null&&db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='annual_assessments')")==1)
        {
            var annual=db.Query("SELECT COALESCE(SUM(assessed_amount_cents),0) assessed,COALESCE(SUM(applied_advance_cents),0) applied,GROUP_CONCAT(coverage_year,', ') years FROM annual_assessments WHERE niche_id=?1",nicheIdForAnnual).Single();
            var assessed=Cents(annual,"assessed");var applied=Math.Min(assessed,Cents(annual,"applied"));openReceivables.RemoveAll(x=>x.AccountCode=="1200");
            if(assessed>applied)openReceivables.Add(new ReceivableDueItem("1200","Annual Maintenance Fee Receivable",assessed,applied,assessed-applied,$"Annual maintenance coverage: {annual["years"]}"));
            openReceivables=openReceivables.OrderBy(x=>x.AccountCode).ToList();
        }
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='historical_records')")==1
           &&db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('historical_records') WHERE name='linked_niche_id'")==1)
        {
            var historical=db.Query("""
                SELECT l.id,h.transaction_date,h.document_number,h.particulars,l.description,l.account_code,a.name account_name,
                       l.amount_cents,h.created_utc,u.display_name
                FROM historical_records h
                JOIN historical_record_lines l ON l.historical_record_id=h.id
                JOIN account_codes a ON a.code=l.account_code
                JOIN users u ON u.id=h.created_by_user_id
                JOIN niches n ON n.id=h.linked_niche_id
                WHERE n.niche_code=?1 AND h.document_type=0 AND h.verification_status='Verified'
                ORDER BY h.transaction_date,h.document_number,l.line_number
                """,nicheCode);
            items.AddRange(historical.Select(x=>new AccountTransactionItem(
                Guid.Parse(x["id"]!),DateOnly.Parse(x["transaction_date"]!),TransactionKind.Payment,
                x["account_code"]!,x["account_name"]!,Cents(x,"amount_cents"),x["document_number"],
                $"{x["description"]} — {x["particulars"]} [HISTORICAL — NON-POSTING]",
                null,false,x["display_name"]!,DateTimeOffset.Parse(x["created_utc"]!),null,true)));
        }
        return Task.FromResult(new AccountSnapshot(nicheCode, customer, charges, payments, donations,
            openReceivables.Sum(x=>x.Balance),items.OrderByDescending(x => x.Date).ThenByDescending(x => x.RecordedAt).ToList(),openReceivables,customerEmail));
    }

    public Task<TransactionRegister> GetTransactionsAsync(DateOnly beginningDate, DateOnly endingDate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (endingDate < beginningDate) throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        EnsureReceiptBreakdownSchema(db);
        var rows = db.Query("""
            SELECT t.id,t.transaction_kind,t.transaction_date,n.niche_code,c.full_name,t.account_code,t.receipt_group_id,
                   COALESCE(a.name,'Retired / missing account code') account_name,t.amount_cents,t.document_number,t.description,t.reverses_transaction_id,
                   u.display_name recorded_by,t.status source_status
            FROM account_transactions t JOIN niches n ON n.id=t.niche_id
            LEFT JOIN account_codes a ON a.code=t.account_code JOIN users u ON u.id=t.created_by_user_id
            LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL
            LEFT JOIN customers c ON c.id=na.customer_id
            WHERE t.transaction_date BETWEEN ?1 AND ?2
              AND NOT (COALESCE(a.account_type,'')='Receivable' AND t.transaction_date<'2026-07-01')
            ORDER BY t.transaction_date DESC,t.created_utc DESC
            """, beginningDate.ToString("yyyy-MM-dd"), endingDate.ToString("yyyy-MM-dd"));
        var reversed = rows.Where(x => Int(x,"transaction_kind") == (int)TransactionKind.Reversal)
            .Select(x => x["reverses_transaction_id"]).Where(x => x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mapped = rows.Select(x =>
        {
            var kind=(TransactionKind)Int(x,"transaction_kind"); var isReversed=reversed.Contains(x["id"]!);var sourceStatus=x["source_status"]??"Posted";
            var item=new TransactionRegisterItem(Guid.Parse(x["id"]!),DateOnly.Parse(x["transaction_date"]!),kind,
                x["niche_code"]!,x["full_name"],x["account_code"]!,x["account_name"]!,Cents(x,"amount_cents"),
                x["document_number"],sourceStatus=="Cancelled"?"CANCELLED":x["description"],sourceStatus=="Cancelled"?"Cancelled":kind==TransactionKind.Reversal?"Reversal":isReversed?"Reversed":"Posted",x["recorded_by"]!);
            return (Item:item,Group:x["receipt_group_id"]);
        }).ToList();
        var receiptLines=mapped.Where(x=>(x.Item.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance)&&(x.Item.Status is "Posted" or "Cancelled")).ToList();
        var postedLines=receiptLines.Where(x=>x.Item.Status=="Posted").ToList();
        var receipts=receiptLines.GroupBy(x=>string.IsNullOrWhiteSpace(x.Group)?x.Item.Id.ToString():x.Group!,StringComparer.OrdinalIgnoreCase).Select(group=>
        {
            var lines=group.Select(x=>x.Item).ToList();var first=lines[0];if(lines.Count==1)return first.Status=="Cancelled"?first with{Amount=0}:first;
            if(lines.All(x=>x.Status=="Cancelled"))return first with{AccountCode="CANCELLED",AccountName="CANCELLED",Amount=0,Description="CANCELLED",Status="Cancelled"};
            var descriptions=string.Join("; ",lines.Select(x=>$"{x.AccountCode} {x.Description}").Where(x=>!string.IsNullOrWhiteSpace(x)));
            return first with{AccountCode="VARIOUS",AccountName="Various Accounts",Amount=lines.Sum(x=>x.Amount),Description=descriptions};
        })
            .OrderBy(x=>DocumentNumber.ParseSequence(x.ReceiptNumber!)).ThenBy(x=>x.Date).ThenBy(x=>x.Id).ToList();
        return Task.FromResult(new TransactionRegister(beginningDate,endingDate,
            0,postedLines.Where(x=>x.Item.Kind==TransactionKind.Payment).Sum(x=>x.Item.Amount),
            postedLines.Where(x=>x.Item.Kind==TransactionKind.Donation).Sum(x=>x.Item.Amount),receipts,
            postedLines.Where(x=>x.Item.Kind==TransactionKind.CustomerAdvance).Sum(x=>x.Item.Amount)));
    }
    public Task<TransactionRegisterItem?> GetTransactionAsync(Guid id,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        var x=db.Query("SELECT t.id,t.transaction_kind,t.transaction_date,n.niche_code,c.full_name,t.account_code,a.name account_name,t.amount_cents,t.document_number,t.description,u.display_name recorded_by,EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id) is_reversed FROM account_transactions t JOIN niches n ON n.id=t.niche_id JOIN account_codes a ON a.code=t.account_code JOIN users u ON u.id=t.created_by_user_id LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL LEFT JOIN customers c ON c.id=na.customer_id WHERE t.id=?1",id.ToString()).SingleOrDefault();
        if(x is null)return Task.FromResult<TransactionRegisterItem?>(null);var kind=(TransactionKind)Int(x,"transaction_kind");var reversed=Int(x,"is_reversed")==1;
        return Task.FromResult<TransactionRegisterItem?>(new TransactionRegisterItem(id,DateOnly.Parse(x["transaction_date"]!),kind,x["niche_code"]!,x["full_name"],x["account_code"]!,x["account_name"]!,Cents(x,"amount_cents"),x["document_number"],x["description"],kind==TransactionKind.Reversal?"Reversal":reversed?"Reversed":"Posted",x["recorded_by"]!));
    }
    public Task<IReadOnlyList<SundrySubtotal>> GetReceiptSundriesAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var rows=db.Query("""
            SELECT l.account_code,a.name,SUM(l.credit_cents) amount_cents
            FROM journal_vouchers j JOIN journal_voucher_lines l ON l.journal_voucher_id=j.id JOIN account_codes a ON a.code=l.account_code
            JOIN account_transactions t ON j.source_type='AccountTransaction' AND j.source_id=t.id
            WHERE j.status='Posted' AND j.voucher_date BETWEEN ?1 AND ?2 AND l.credit_cents>0
              AND t.transaction_kind IN (1,2,3,5) AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
            GROUP BY l.account_code,a.name ORDER BY l.account_code
            """,beginningDate.ToString("yyyy-MM-dd"),endingDate.ToString("yyyy-MM-dd"));
        return Task.FromResult<IReadOnlyList<SundrySubtotal>>(rows.Select(x=>new SundrySubtotal(x["account_code"]!,x["name"]!,Cents(x,"amount_cents"))).ToList());
    }

    public Task<Guid> PostAsync(PostAccountTransactionRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Kind is not (TransactionKind.Charge or TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance))
            throw new InvalidOperationException("Unsupported transaction type.");
        var amount = Money.RequirePositive(request.Amount);
        using var db = NativeSqliteDatabase.Open(databasePath);
        var nicheId = db.QueryText("SELECT id FROM niches WHERE niche_code=?1 AND status<>8", request.NicheCode)
            ?? throw new InvalidOperationException("An assignable niche was not found.");
        var codeType = db.QueryText("SELECT CASE WHEN account_class='Revenue' THEN 'Donation' ELSE account_type END FROM account_codes WHERE code=?1 AND is_active=1", request.AccountCode)
            ?? throw new InvalidOperationException("Select an active account code.");
        if (request.Kind == TransactionKind.Donation && codeType != "Donation")
            throw new InvalidOperationException("Donations require a Donation account code.");
        if (request.Kind == TransactionKind.CustomerAdvance && codeType != "CustomerAdvance")
            throw new InvalidOperationException("Customer advances require the Customer Advances liability account.");
        if (request.Kind is TransactionKind.Charge or TransactionKind.Payment && codeType != "Receivable")
            throw new InvalidOperationException("Charges and payments require a Receivable account code.");
        if(request.Kind==TransactionKind.Charge&&request.AccountCode=="1100"&&IsVerificationOnly(request.Description))
            throw new InvalidOperationException("Do not use Niche Acquisition Receivable merely to mark a niche as acquired or for an unverified amount. The donor assignment already records acquisition. Post account 1100 only after the unpaid contract amount has been verified.");
        if(request.AccountCode=="2500"&&CoverageYear(request.Description) is null)
            throw new InvalidOperationException("Include the four-digit coverage year in the description for every Annual Maintenance Trust Fund payment (example: Annual maintenance payment for 2026).");
        if(request.Kind==TransactionKind.Payment)
        {
            var outstanding=OutstandingReceivable(db,nicheId,request.AccountCode);
            if(amount>outstanding)throw new InvalidOperationException($"This receivable has only {outstanding:₱#,##0.00} outstanding. Record no more than that amount. If the excess is an intentional donation, record it separately under a Donation account.");
        }

        string? receipt = null;
        if (request.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance)
        {
            receipt = request.ReceiptNumber?.Trim();
            if (!DocumentNumber.IsValidPhysicalReceipt(receipt))
                throw new InvalidOperationException("Enter the actual five-digit physical receipt number.");
            if (ReceiptNumberInUse(db,receipt!))
                throw new InvalidOperationException($"Receipt {receipt} has already been used.");
        }

        var id = Guid.NewGuid(); var changeId = Guid.NewGuid(); var now = SecureApplicationClock.Now(db).ToString("O");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,document_type,document_number,description,status,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,'Posted',?10,?11,?12,?13)",
                id.ToString(), nicheId, (int)request.Kind, request.TransactionDate.ToString("yyyy-MM-dd"), request.AccountCode,
                ToCents(amount), receipt is null ? null : 0, receipt, EmptyToNull(request.Description), now,
                user.UserId.ToString(), InstallationId().ToString(), changeId.ToString());
            if (receipt is not null)
            {
                var actual = DocumentNumber.ParseSequence(receipt);
                db.Execute("UPDATE document_sequences SET next_value=MAX(next_value,?1),updated_utc=CURRENT_TIMESTAMP,updated_by_user_id=?2 WHERE document_type=0",
                    actual+1, user.UserId.ToString());
            }
            if(request.Kind==TransactionKind.Payment&&request.AccountCode=="1200")
                ApplyAnnualMaintenancePayment(db,nicheId,ToCents(amount));
            if(request.AccountCode=="2500")
                ApplyAnnualMaintenancePayment(db,nicheId,ToCents(amount),CoverageYear(request.Description));
            LogChange(db, user, changeId, id, "AccountTransaction", "Insert",
                new { request.NicheCode, request.Kind, request.AccountCode, amount, receipt });
            EnsureTransactionJournal(db,id,request.Kind,request.TransactionDate,request.AccountCode,ToCents(amount),receipt,request.Description,now,user);
            db.Execute("COMMIT");
            return Task.FromResult(id);
        }
        catch { db.Execute("ROLLBACK"); throw; }
    }

    public Task<Guid> PostTrustFundReceiptAsync(PostTrustFundReceiptRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();var recovery=Money.RequirePositive(request.RecoveryAmount);var trust=Money.RequirePositive(request.TrustAmount);var total=recovery+trust;var receipt=request.ReceiptNumber.Trim();
        if(!DocumentNumber.IsValidPhysicalReceipt(receipt))throw new InvalidOperationException("Enter the actual five-digit physical receipt number.");
        using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.RequireOpen(db,request.TransactionDate,"Recording a cost-recovery receipt");
        var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1 AND status<>8",request.NicheCode)??throw new InvalidOperationException("An assignable niche was not found.");
        if(db.QueryText("SELECT account_type FROM account_codes WHERE code=?1 AND is_active=1",request.RecoveryAccountCode)!="CostRecoverable")throw new InvalidOperationException("Select an active 1xxx cost-recovery account.");
        if(db.QueryText("SELECT account_type FROM account_codes WHERE code=?1 AND is_active=1",request.TrustAccountCode)!="TrustFund")throw new InvalidOperationException("Select an active trust-fund account.");
        if(ReceiptNumberInUse(db,receipt))throw new InvalidOperationException($"Receipt {receipt} has already been used.");
        var id=Guid.NewGuid();var journal=Guid.NewGuid();var now=SecureApplicationClock.Now(db).ToString("O");db.Execute("BEGIN IMMEDIATE");try{
            db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,document_type,document_number,description,status,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,3,?3,?4,?5,0,?6,?7,'Posted',?8,?9,?10,?11)",id.ToString(),nicheId,request.TransactionDate.ToString("yyyy-MM-dd"),request.TrustAccountCode,ToCents(total),receipt,EmptyToNull($"{request.Description}\nCost recovery {request.RecoveryAccountCode}: {recovery:N2}; Trust fund {request.TrustAccountCode}: {trust:N2}"),now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString());
            var actual=DocumentNumber.ParseSequence(receipt);db.Execute("UPDATE document_sequences SET next_value=MAX(next_value,?1),updated_utc=CURRENT_TIMESTAMP,updated_by_user_id=?2 WHERE document_type=0",actual+1,user.UserId.ToString());
            db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,'AccountTransaction',?10)",journal.ToString(),"AT-"+id.ToString("N")[..8],request.TransactionDate.ToString("yyyy-MM-dd"),receipt,request.Description??"Cost recovery and trust fund receipt",now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),id.ToString());
            db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,'1000',?3,0)",Guid.NewGuid().ToString(),journal.ToString(),ToCents(total));
            db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,?3,0,?4)",Guid.NewGuid().ToString(),journal.ToString(),request.RecoveryAccountCode,ToCents(recovery));
            db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,3,?3,0,?4)",Guid.NewGuid().ToString(),journal.ToString(),request.TrustAccountCode,ToCents(trust));
            AuditLog.Record(db,user,"PostTrustFundReceipt","AccountTransaction",id.ToString(),$"{receipt}; recovery {request.RecoveryAccountCode} {recovery:N2}; trust {request.TrustAccountCode} {trust:N2}; total {total:N2}");db.Execute("COMMIT");}
        catch{db.Execute("ROLLBACK");throw;}return Task.FromResult(id);
    }

    public Task<IReadOnlyList<ReceiptBreakdownLine>> GetReceiptBreakdownAsync(Guid transactionId,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureReceiptBreakdownSchema(db);
        var selected=db.Query("SELECT niche_id,document_number,receipt_group_id FROM account_transactions WHERE id=?1 AND transaction_kind IN (1,2,3,5)",transactionId.ToString()).SingleOrDefault();
        if(selected is null)return Task.FromResult<IReadOnlyList<ReceiptBreakdownLine>>([]);
        var rows=db.Query("SELECT t.id,t.account_code,a.name,t.description,t.amount_cents FROM account_transactions t JOIN account_codes a ON a.code=t.account_code WHERE t.niche_id=?1 AND (t.receipt_group_id=?2 OR (?2 IS NULL AND t.id=?3)) AND t.transaction_kind IN (1,2,3,5) ORDER BY t.created_utc,t.id",selected["niche_id"]!,selected["receipt_group_id"],transactionId.ToString());
        return Task.FromResult<IReadOnlyList<ReceiptBreakdownLine>>(rows.Select(x=>new ReceiptBreakdownLine(Guid.Parse(x["id"]!),x["account_code"]!,x["name"]!,x["description"]??"",Cents(x,"amount_cents"))).ToList());
    }

    public Task<IReadOnlyList<Guid>> PostItemizedReceiptAsync(string nicheCode,DateOnly date,string receiptNumber,IReadOnlyList<ReceiptBreakdownLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureReceiptBreakdownSchema(db);AccountingPeriodControl.RequireOpen(db,date,"Recording an itemized receipt");
        var nicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1 AND status<>8",nicheCode)??throw new InvalidOperationException("An assignable niche was not found.");
        var receipt=receiptNumber.Trim();if(!DocumentNumber.IsValidPhysicalReceipt(receipt))throw new InvalidOperationException("Enter the actual five-digit physical receipt number.");
        if(ReceiptNumberInUse(db,receipt))throw new InvalidOperationException($"Receipt {receipt} has already been used.");
        var valid=ValidateReceiptLines(db,lines);var ids=new List<Guid>();var groupId=Guid.NewGuid().ToString();var now=SecureApplicationClock.Now(db).ToString("O");db.Execute("BEGIN IMMEDIATE");try
        {
            var lineNo=0;foreach(var line in valid){var id=Guid.NewGuid();ids.Add(id);var kind=ReceiptKind(db,line.AccountCode);var change=Guid.NewGuid();db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,document_type,document_number,description,status,created_utc,created_by_user_id,origin_installation_id,change_id,receipt_group_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,'Posted',?10,?11,?12,?13,?14)",id.ToString(),nicheId,(int)kind,date.ToString("yyyy-MM-dd"),line.AccountCode,ToCents(line.Amount),lineNo++==0?0:null,receipt,EmptyToNull(line.Description),now,user.UserId.ToString(),InstallationId().ToString(),change.ToString(),groupId);EnsureTransactionJournal(db,id,kind,date,line.AccountCode,ToCents(line.Amount),receipt,line.Description,now,user);if(kind==TransactionKind.Payment&&line.AccountCode=="1200"||line.AccountCode=="2500")ApplyAnnualMaintenancePayment(db,nicheId,ToCents(line.Amount),CoverageYear(line.Description));}
            var actual=DocumentNumber.ParseSequence(receipt);db.Execute("UPDATE document_sequences SET next_value=MAX(next_value,?1),updated_utc=CURRENT_TIMESTAMP,updated_by_user_id=?2 WHERE document_type=0",actual+1,user.UserId.ToString());AuditLog.Record(db,user,"PostItemizedReceipt","AccountTransaction",ids[0].ToString(),$"Receipt {receipt}; {valid.Count} breakdown lines; total {valid.Sum(x=>x.Amount):N2}");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.FromResult<IReadOnlyList<Guid>>(ids);
    }

    public Task<IReadOnlyList<Guid>> UpdateItemizedReceiptAsync(Guid transactionId,DateOnly date,string receiptNumber,IReadOnlyList<ReceiptBreakdownLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may change a receipt's account breakdown.");
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);EnsureReceiptBreakdownSchema(db);AccountingPeriodControl.RequireOpen(db,date,"Editing an itemized receipt");
        var selected=db.Query("SELECT niche_id,document_number,receipt_group_id FROM account_transactions WHERE id=?1 AND transaction_kind IN (1,2,3,5)",transactionId.ToString()).SingleOrDefault()??throw new InvalidOperationException("The receipt transaction was not found.");
        var receipt=receiptNumber.Trim();if(!DocumentNumber.IsValidPhysicalReceipt(receipt))throw new InvalidOperationException("Enter the actual five-digit physical receipt number.");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE document_type=0 AND document_number=?1 AND NOT(niche_id=?2 AND document_number=?3))",receipt,selected["niche_id"]!,selected["document_number"]!)==1)throw new InvalidOperationException($"Receipt {receipt} has already been used.");
        var valid=ValidateReceiptLines(db,lines);var oldIds=db.Query("SELECT id FROM account_transactions WHERE niche_id=?1 AND (receipt_group_id=?2 OR (?2 IS NULL AND id=?3)) AND transaction_kind IN (1,2,3,5)",selected["niche_id"]!,selected["receipt_group_id"],transactionId.ToString()).Select(x=>x["id"]!).ToList();var ids=new List<Guid>();var groupId=selected["receipt_group_id"]??Guid.NewGuid().ToString();var now=SecureApplicationClock.Now(db).ToString("O");
        db.Execute("BEGIN IMMEDIATE");try
        {
            foreach(var old in oldIds){var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",old);if(journal is not null){db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);}db.Execute("DELETE FROM account_transactions WHERE id=?1",old);}
            var lineNo=0;foreach(var line in valid){var id=Guid.NewGuid();ids.Add(id);var kind=ReceiptKind(db,line.AccountCode);db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,document_type,document_number,description,status,created_utc,created_by_user_id,origin_installation_id,change_id,receipt_group_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,'Posted',?10,?11,?12,?13,?14)",id.ToString(),selected["niche_id"]!,(int)kind,date.ToString("yyyy-MM-dd"),line.AccountCode,ToCents(line.Amount),lineNo++==0?0:null,receipt,EmptyToNull(line.Description),now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),groupId);EnsureTransactionJournal(db,id,kind,date,line.AccountCode,ToCents(line.Amount),receipt,line.Description,now,user);}
            AuditLog.Record(db,user,"UpdateItemizedReceipt","AccountTransaction",ids[0].ToString(),$"Receipt {receipt}; replaced {oldIds.Count} line(s) with {valid.Count}; total {valid.Sum(x=>x.Amount):N2}");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.FromResult<IReadOnlyList<Guid>>(ids);
    }

    private static List<ReceiptBreakdownLine> ValidateReceiptLines(NativeSqliteDatabase db,IReadOnlyList<ReceiptBreakdownLine> lines)
    {
        var valid=lines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();if(valid.Count==0)throw new InvalidOperationException("Add at least one receipt breakdown line.");
        foreach(var line in valid){Money.RequirePositive(line.Amount);if(string.IsNullOrWhiteSpace(line.Description))throw new InvalidOperationException("Enter the description for every receipt line.");if(line.AccountCode=="2500"&&CoverageYear(line.Description) is null)throw new InvalidOperationException("Include the four-digit coverage year in the description for every Annual Maintenance Trust Fund payment (example: Annual maintenance payment for 2026).");_ = ReceiptKind(db,line.AccountCode);}return valid;
    }
    private static TransactionKind ReceiptKind(NativeSqliteDatabase db,string accountCode)
    {
        var type=db.QueryText("SELECT CASE WHEN account_class='Revenue' THEN 'Donation' ELSE account_type END FROM account_codes WHERE code=?1 AND is_active=1",accountCode)??throw new InvalidOperationException($"Account {accountCode} is not active.");
        return type switch{"Receivable"=>TransactionKind.Payment,"Donation"=>TransactionKind.Donation,"CustomerAdvance"=>TransactionKind.CustomerAdvance,"CostRecoverable"=>TransactionKind.Donation,"TrustFund"=>TransactionKind.Donation,_ when accountCode.Length==4&&accountCode[0]=='1'=>TransactionKind.Payment,_ when accountCode.Length==4&&accountCode[0]=='2'=>TransactionKind.Donation,_ when accountCode.Length==4&&accountCode[0]=='4'=>TransactionKind.Donation,_=>throw new InvalidOperationException($"Account {accountCode} is not valid for a receipt.")};
    }
    private static void EnsureReceiptBreakdownSchema(NativeSqliteDatabase db){if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_transactions') WHERE name='receipt_group_id'")==0)db.Execute("ALTER TABLE account_transactions ADD COLUMN receipt_group_id TEXT");db.Execute("CREATE INDEX IF NOT EXISTS ix_account_transactions_receipt_group ON account_transactions(receipt_group_id)");}

    public Task<Guid> ReverseAsync(Guid transactionId, string reason, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("A reversal reason is required.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        var original = db.Query("SELECT * FROM account_transactions WHERE id=?1 AND transaction_kind<>4", transactionId.ToString()).SingleOrDefault()
            ?? throw new InvalidOperationException("The posted transaction was not found.");
        RequireTransactionAccess(db,original,user);
        if (db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE reverses_transaction_id=?1)", transactionId.ToString()) == 1)
            throw new InvalidOperationException("This transaction has already been reversed.");
        var id = Guid.NewGuid(); var changeId = Guid.NewGuid(); var trustedNow=SecureApplicationClock.Now(db);var now=trustedNow.ToString("O");var businessDate=BusinessDate(trustedNow);
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT INTO account_transactions(id,niche_id,transaction_kind,transaction_date,account_code,amount_cents,description,status,reverses_transaction_id,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,4,?3,?4,?5,?6,'Posted',?7,?8,?9,?10,?11)",
                id.ToString(), original["niche_id"]!, businessDate.ToString("yyyy-MM-dd"),
                original["account_code"]!, long.Parse(original["amount_cents"]!), reason.Trim(), transactionId.ToString(), now,
                user.UserId.ToString(), InstallationId().ToString(), changeId.ToString());
            LogChange(db, user, changeId, id, "AccountTransaction", "Reverse", new { transactionId, reason });
            EnsureTransactionJournal(db,id,TransactionKind.Reversal,businessDate,original["account_code"]!,long.Parse(original["amount_cents"]!),null,$"Reversal: {reason.Trim()}",now,user,(TransactionKind)Int(original,"transaction_kind"));
            db.Execute("COMMIT");
            return Task.FromResult(id);
        }
        catch { db.Execute("ROLLBACK"); throw; }
    }

    public Task UpdateDonationDateAsync(Guid transactionId,DateOnly newDate,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        var row=db.Query("SELECT transaction_date,transaction_kind,created_utc,created_by_user_id FROM account_transactions WHERE id=?1",transactionId.ToString()).SingleOrDefault()??throw new InvalidOperationException("The transaction was not found.");RequireTransactionAccess(db,row,user);
        if(Int(row,"transaction_kind")!=(int)TransactionKind.Donation)throw new InvalidOperationException("Only a recorded donation date may be corrected here.");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE reverses_transaction_id=?1)",transactionId.ToString())==1)throw new InvalidOperationException("A reversed donation cannot be edited.");
        var oldDate=DateOnly.Parse(row["transaction_date"]!);if(oldDate==newDate)return Task.CompletedTask;var journalSourceReady=db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='source_type'")==1;var changeId=Guid.NewGuid();db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE account_transactions SET transaction_date=?1 WHERE id=?2",newDate.ToString("yyyy-MM-dd"),transactionId.ToString());if(journalSourceReady)db.Execute("UPDATE journal_vouchers SET voucher_date=?1 WHERE source_type='AccountTransaction' AND source_id=?2",newDate.ToString("yyyy-MM-dd"),transactionId.ToString());LogChange(db,user,changeId,transactionId,"AccountTransaction","Update",new{transactionId,field="TransactionDate",oldDate=oldDate.ToString("yyyy-MM-dd"),newDate=newDate.ToString("yyyy-MM-dd"),reason="Donation entry date corrected"});db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task UpdateTransactionAsync(UpdateAccountTransactionRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        using(var accessDb=NativeSqliteDatabase.Open(databasePath)){var accessRow=accessDb.Query("SELECT created_utc,created_by_user_id FROM account_transactions WHERE id=?1",request.Id.ToString()).SingleOrDefault()??throw new InvalidOperationException("The recorded transaction was not found.");RequireTransactionAccess(accessDb,accessRow,user);}
        cancellationToken.ThrowIfCancellationRequested();
        using var db=NativeSqliteDatabase.Open(databasePath);
        var row=db.Query("SELECT transaction_kind,niche_id FROM account_transactions WHERE id=?1 AND transaction_kind<>4",request.Id.ToString()).SingleOrDefault()
            ??throw new InvalidOperationException("The recorded transaction was not found.");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE reverses_transaction_id=?1)",request.Id.ToString())==1)
            throw new InvalidOperationException("A reversed transaction cannot be edited.");
        var originalKind=(TransactionKind)Int(row,"transaction_kind");
        var type=db.QueryText("SELECT CASE WHEN account_class='Revenue' THEN 'Donation' ELSE account_type END FROM account_codes WHERE code=?1 AND is_active=1",request.AccountCode)
            ??throw new InvalidOperationException("Select an active account.");
        TransactionKind kind;
        if(originalKind==TransactionKind.Charge)
        {
            if(type!="Receivable")
                throw new InvalidOperationException("A charge must use a receivable account. To record money received without an unpaid charge, use a receipt transaction instead.");
            kind=TransactionKind.Charge;
        }
        else
        {
            kind=type switch
            {
                "Receivable"=>TransactionKind.Payment,
                "Donation"=>TransactionKind.Donation,
                "CustomerAdvance"=>TransactionKind.CustomerAdvance,
                _=>throw new InvalidOperationException("Select a receivable, income, or customer-advance account for this receipt.")
            };
        }
        var amount=Money.RequirePositive(request.Amount);
        if(kind==TransactionKind.Payment)
        {
            var outstanding=OutstandingReceivable(db,row["niche_id"]!,request.AccountCode,request.Id);
            if(amount>outstanding)
                throw new InvalidOperationException($"This receivable has only {outstanding:₱#,##0.00} outstanding after excluding the payment being edited. Enter no more than that amount.");
        }
        string? receipt=null;
        if(kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance)
        {
            receipt=request.ReceiptNumber?.Trim();
            if(!DocumentNumber.IsValidPhysicalReceipt(receipt))throw new InvalidOperationException("Enter the actual five-digit receipt number.");
            if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions t WHERE t.document_number=?1 AND t.id<>?2 AND t.transaction_kind IN (1,2,3,5) AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id AND r.status='Posted'))",receipt,request.Id.ToString())==1)
                throw new InvalidOperationException($"Receipt {receipt} has already been used.");
        }
        var changeId=Guid.NewGuid();
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("UPDATE account_transactions SET transaction_kind=?1,transaction_date=?2,account_code=?3,amount_cents=?4,document_number=?5,description=?6 WHERE id=?7",
                (int)kind,request.Date.ToString("yyyy-MM-dd"),request.AccountCode,ToCents(amount),receipt,EmptyToNull(request.Description),request.Id.ToString());
            SyncTransactionJournal(db,request.Id,kind,request.Date,request.AccountCode,ToCents(amount),receipt,request.Description);
            LogChange(db,user,changeId,request.Id,"AccountTransaction","Update",
                new{request.Id,request.Date,OriginalKind=originalKind,UpdatedKind=kind,request.AccountCode,amount,receipt,request.Description});
            db.Execute("COMMIT");
        }
        catch{db.Execute("ROLLBACK");throw;}
        return Task.CompletedTask;
    }

    public Task DeleteTransactionAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter the reason for deleting the transaction.");
        using(var db=NativeSqliteDatabase.Open(databasePath))
        {
            var row=db.Query("SELECT transaction_kind,document_number FROM account_transactions WHERE id=?1 AND transaction_kind<>4",transactionId.ToString()).SingleOrDefault()??throw new InvalidOperationException("The posted transaction was not found.");
            if((TransactionKind)Int(row,"transaction_kind") is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance&&row["document_number"] is not null)
                return DeleteReceiptRecordAsync(transactionId,reason,user,false,cancellationToken);
        }
        return ReverseAsync(transactionId,$"Deleted / cancelled: {reason}",user,cancellationToken);
    }
    public Task CancelReceiptAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter the reason for cancelling the receipt.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureReceiptBreakdownSchema(db);
        var selected=db.Query("SELECT id,niche_id,document_number,receipt_group_id,transaction_date,created_utc,created_by_user_id,status FROM account_transactions WHERE id=?1 AND transaction_kind IN (1,2,3,5)",transactionId.ToString()).SingleOrDefault()??throw new InvalidOperationException("Receipt was not found.");RequireTransactionAccess(db,selected,user);if(selected["status"]=="Cancelled")throw new InvalidOperationException("This receipt is already cancelled.");AccountingPeriodControl.RequireOpen(db,DateOnly.Parse(selected["transaction_date"]!),"Cancelling a receipt");
        var originals=db.Query("SELECT id,account_code FROM account_transactions WHERE niche_id=?1 AND (receipt_group_id=?2 OR (?2 IS NULL AND id=?3)) AND transaction_kind IN (1,2,3,5)",selected["niche_id"]!,selected["receipt_group_id"],transactionId.ToString());
        var ids=originals.Select(x=>x["id"]!).ToList();
        if(db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='advance_allocations'")>0&&ids.Any(id=>db.QueryInt64("SELECT COUNT(*) FROM advance_allocations WHERE payment_transaction_id=?1",id)>0))throw new InvalidOperationException("This receipt is allocated to annual maintenance coverage. Correct it through the Annual Maintenance workflow.");
        if(originals.Any(x=>x["account_code"]=="1200")&&db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='annual_assessments'")>0&&db.QueryInt64("SELECT COUNT(*) FROM annual_assessments WHERE niche_id=?1",selected["niche_id"]!)>0)throw new InvalidOperationException("This receipt was applied to an Annual Maintenance assessment. Correct it through the Annual Maintenance workflow.");
        db.Execute("BEGIN IMMEDIATE");try{foreach(var id in ids){db.Execute("UPDATE account_transactions SET status='Cancelled',description='CANCELLED' WHERE id=?1",id);var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id);if(journal is not null){db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);db.Execute("UPDATE journal_vouchers SET status='Cancelled',explanation=?1 WHERE id=?2",$"CANCELLED: {reason.Trim()}",journal);}}AuditLog.Record(db,user,"CancelReceipt","AccountTransaction",transactionId.ToString(),$"Receipt {selected["document_number"]}; {ids.Count} line(s); reason: {reason.Trim()}","Cancel");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task PermanentlyDeleteTrialReceiptAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may permanently delete a confirmed trial receipt.");
        return DeleteReceiptRecordAsync(transactionId,reason,user,true,cancellationToken);
    }

    private Task DeleteReceiptRecordAsync(Guid transactionId,string reason,AuthenticatedUser user,bool trial,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter the reason for deleting the receipt.");
        using var db=NativeSqliteDatabase.Open(databasePath);EnsureReceiptBreakdownSchema(db);
        var selected=db.Query("""
            SELECT id,niche_id,document_number,receipt_group_id,transaction_date,created_utc,created_by_user_id
            FROM account_transactions
            WHERE id=?1 AND transaction_kind IN (1,2,3,5) AND document_number IS NOT NULL
            """,transactionId.ToString()).SingleOrDefault()
            ??throw new InvalidOperationException("The selected entry is not an active receipt.");
        RequireTransactionAccess(db,selected,user);AccountingPeriodControl.RequireOpen(db,DateOnly.Parse(selected["transaction_date"]!),"Deleting a receipt");
        var originals=db.Query("""
            SELECT id,account_code FROM account_transactions
            WHERE niche_id=?1 AND
              (receipt_group_id=?2 OR (?2 IS NULL AND id=?3)) AND transaction_kind IN (1,2,3,5)
            """,selected["niche_id"]!,selected["receipt_group_id"],transactionId.ToString());
        var originalIds=originals.Select(x=>x["id"]!).ToList();
        if(db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='advance_allocations'")>0&&
           originalIds.Any(id=>db.QueryInt64("SELECT COUNT(*) FROM advance_allocations WHERE payment_transaction_id=?1",id)>0))
            throw new InvalidOperationException("This receipt is allocated to annual maintenance coverage. Remove that allocation through the annual-maintenance correction workflow.");
        if(originals.Any(x=>x["account_code"]=="1200")&&db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='annual_assessments'")>0&&db.QueryInt64("SELECT COUNT(*) FROM annual_assessments WHERE niche_id=?1",selected["niche_id"]!)>0)
            throw new InvalidOperationException("This receipt was applied to an Annual Maintenance assessment. Correct that payment through the Annual Maintenance workflow so the assessment balance is restored accurately.");
        var reversalIds=originalIds.SelectMany(id=>db.Query("SELECT id FROM account_transactions WHERE reverses_transaction_id=?1",id).Select(x=>x["id"]!)).ToList();
        var allIds=originalIds.Concat(reversalIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            foreach(var id in allIds)
            {
                var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id);
                if(journal is null)continue;
                db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);
                db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);
            }
            foreach(var id in reversalIds)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
            foreach(var id in originalIds)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
            AuditLog.Record(db,user,trial?"PermanentlyDeleteTrialReceipt":"DeleteReceipt","AccountTransaction",transactionId.ToString(),
                $"Receipt {selected["document_number"]}; removed {originalIds.Count} receipt line(s), {reversalIds.Count} reversal(s), and linked journals; AR number released for reuse; reason: {reason.Trim()}","Cancel");
            db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}
        return Task.CompletedTask;
    }

    public Task<bool> CanModifyTransactionAsync(Guid transactionId,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var row=db.Query("SELECT created_utc,created_by_user_id FROM account_transactions WHERE id=?1 AND transaction_kind<>4",transactionId.ToString()).SingleOrDefault();return Task.FromResult(row is not null&&CanAccessTransaction(db,row,user));}

    private static void RequireTransactionAccess(NativeSqliteDatabase db,IReadOnlyDictionary<string,string?> row,AuthenticatedUser user){if(!CanAccessTransaction(db,row,user))throw new UnauthorizedAccessException("Secretary financial transactions may be edited, deleted, or reprinted only by the secretary who recorded them and only within the same business day. The application clock does not move backward.");}
    private static bool CanAccessTransaction(NativeSqliteDatabase db,IReadOnlyDictionary<string,string?> row,AuthenticatedUser user){if(user.Role==UserRole.Administrator)return true;if(user.Role!=UserRole.Secretary||row["created_by_user_id"]!=user.UserId.ToString()||!DateTimeOffset.TryParse(row["created_utc"],out var created))return false;return BusinessDate(created)==BusinessDate(SecureApplicationClock.Now(db));}
    private static DateOnly BusinessDate(DateTimeOffset value){var zone=TimeZoneInfo.FindSystemTimeZoneById("Singapore Standard Time");return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value,zone).DateTime);}

    private static void EnsureTransactionJournal(NativeSqliteDatabase db,Guid id,TransactionKind kind,DateOnly date,string account,long amount,string? reference,string? description,string now,AuthenticatedUser user,TransactionKind? reversedKind=null)
    {
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='source_type'")==0)return;
        if(kind==TransactionKind.Charge||kind==TransactionKind.Reversal&&reversedKind==TransactionKind.Charge)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id.ToString())>0)return;
        string debit,credit;
        if(kind==TransactionKind.Reversal){debit=CashIncomeAccount(account);credit="1000";}
        else{debit="1000";credit=CashIncomeAccount(account);}
        var journalId=Guid.NewGuid();db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,'AccountTransaction',?10)",journalId.ToString(),(kind==TransactionKind.Reversal?"RV-":"AT-")+id.ToString("N")[..8],date.ToString("yyyy-MM-dd"),reference,EmptyToNull(description)??"Donor account transaction",now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),id.ToString());
        db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,?3,?4,0)",Guid.NewGuid().ToString(),journalId.ToString(),debit,amount);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,?3,0,?4)",Guid.NewGuid().ToString(),journalId.ToString(),credit,amount);
    }
    private static string RevenueAccount(string receivable)=>receivable switch{"1100"=>"4100","1200"=>"2500",_=>"4900"};
    private static string CashIncomeAccount(string account)=>account switch{"1100"=>"4100","1200"=>"2500",_=>account};
    private static string ChargeCreditAccount(string receivable,DateOnly date)=>date==new DateOnly(2026,7,1)?"3000":RevenueAccount(receivable);

    private static void SyncTransactionJournal(NativeSqliteDatabase db,Guid id,TransactionKind kind,DateOnly date,string account,long amount,string? reference,string? description)
    {if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='source_type'")==0)return;var journalId=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id.ToString());if(journalId is null)return;db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journalId);if(kind==TransactionKind.Charge){db.Execute("UPDATE journal_vouchers SET status='Non-Posting',voucher_date=?1,reference=?2,explanation=?3 WHERE id=?4",date.ToString("yyyy-MM-dd"),reference,EmptyToNull(description)??"Operational receivable charge — non-posting under cash basis",journalId);return;}var debit="1000";var credit=CashIncomeAccount(account);db.Execute("UPDATE journal_vouchers SET status='Posted',voucher_date=?1,reference=?2,explanation=?3 WHERE id=?4",date.ToString("yyyy-MM-dd"),reference,EmptyToNull(description)??"Cash-basis donor receipt",journalId);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,?3,?4,0)",Guid.NewGuid().ToString(),journalId,debit,amount);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,?3,0,?4)",Guid.NewGuid().ToString(),journalId,credit,amount);}

    private static int Int(IReadOnlyDictionary<string,string?> row,string key) => int.Parse(row[key] ?? "0",CultureInfo.InvariantCulture);
    private static bool ReceiptNumberInUse(NativeSqliteDatabase db,string receipt)=>db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE document_number=?1 AND transaction_kind IN (1,2,3,5))",receipt)==1;
    private static decimal Cents(IReadOnlyDictionary<string,string?> row,string key) => long.Parse(row[key] ?? "0",CultureInfo.InvariantCulture)/100m;
    private static long ToCents(decimal amount) => decimal.ToInt64(decimal.Round(amount*100m,0,MidpointRounding.AwayFromZero));
    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsVerificationOnly(string? description){if(string.IsNullOrWhiteSpace(description))return true;var text=description.ToLowerInvariant();return text.Contains("follow-up")||text.Contains("filed document")||text.Contains("for verification")||text.Contains("to be checked");}
    private static bool IsLegacyAcquisitionVerification(AccountTransactionItem item)=>item.AccountCode=="1100"&&item.Date<new DateOnly(2026,7,1);
    private static string? LegacyVerificationDescription(IReadOnlyDictionary<string,string?> row){var description=row["description"];return row["account_code"]=="1100"&&DateOnly.Parse(row["transaction_date"]!)<new DateOnly(2026,7,1)?$"{description??"Historical niche acquisition"} [FOR VERIFICATION - NON-POSTING OPENING RECORD]":description;}
    private static decimal OutstandingReceivable(NativeSqliteDatabase db,string nicheId,string accountCode,Guid? excludingTransaction=null)
    {
        var excluded=excludingTransaction?.ToString()??"";
        var rows=db.Query("""
            SELECT t.transaction_kind,t.amount_cents FROM account_transactions t
            WHERE t.niche_id=?1 AND t.account_code=?2 AND t.id<>?3 AND t.transaction_kind IN (0,1,2)
              AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
            ORDER BY t.transaction_date,CASE WHEN t.transaction_kind=0 THEN 0 ELSE 1 END,t.created_utc,t.id
            """,nicheId,accountCode,excluded);
        decimal balance=0;foreach(var row in rows){var amount=Cents(row,"amount_cents");if(Int(row,"transaction_kind")==0)balance+=amount;else balance-=Math.Min(balance,amount);}return Math.Max(0,balance);
    }
    private static ReceivableDueItem BuildCurrentDue(string code,string name,IEnumerable<AccountTransactionItem> entries)
    {decimal charges=0,payments=0,balance=0;var particulars=new List<string>();foreach(var item in entries){if(item.Kind==TransactionKind.Charge){if(balance<=0){charges=0;payments=0;balance=0;particulars.Clear();}charges+=item.Amount;balance+=item.Amount;var detail=string.IsNullOrWhiteSpace(item.Description)?item.AccountName:item.Description.Trim();if(!particulars.Contains(detail,StringComparer.OrdinalIgnoreCase))particulars.Add(detail);}else{var applied=Math.Min(balance,item.Amount);payments+=applied;balance-=applied;}}var detailText=string.Join("; ",particulars);var invoiceName=string.IsNullOrWhiteSpace(detailText)?name:$"{name} — {detailText}";return new(code,invoiceName,charges,payments,Math.Max(0,balance),detailText);}
    private static int? CoverageYear(string? description){if(string.IsNullOrWhiteSpace(description))return null;var match=System.Text.RegularExpressions.Regex.Match(description,@"(?<!\d)(20\d{2})(?!\d)");return match.Success?int.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture):null;}
    private static void ApplyAnnualMaintenancePayment(NativeSqliteDatabase db,string nicheId,long paymentCents,int? coverageYear=null)
    {
        var remaining=paymentCents;var assessments=db.Query("SELECT id,coverage_year,assessed_amount_cents,applied_advance_cents FROM annual_assessments WHERE niche_id=?1 AND status<>'Paid' AND (?2 IS NULL OR coverage_year=?2) ORDER BY coverage_year",nicheId,coverageYear);
        foreach(var row in assessments)
        {
            if(remaining<=0)break;var assessed=long.Parse(row["assessed_amount_cents"]!,CultureInfo.InvariantCulture);var applied=long.Parse(row["applied_advance_cents"]!,CultureInfo.InvariantCulture);var allocation=Math.Min(remaining,Math.Max(0,assessed-applied));var updated=applied+allocation;
            db.Execute("UPDATE annual_assessments SET applied_advance_cents=?1,status=?2 WHERE id=?3",updated,updated>=assessed?"Paid":"Outstanding",row["id"]!);remaining-=allocation;
            if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='invoices')")==1)
            {
                var description=$"Annual Maintenance Fee – {row["coverage_year"]}";var invoiceId=db.QueryText("SELECT i.id FROM invoices i JOIN invoice_lines l ON l.invoice_id=i.id WHERE i.niche_id=?1 AND i.status<>'Deleted' AND l.account_code='1200' AND l.description=?2 ORDER BY i.created_utc DESC LIMIT 1",nicheId,description);
                if(invoiceId is not null){var balance=Math.Max(0,assessed-updated);if(balance>0)db.Execute("UPDATE invoice_lines SET amount_cents=?1 WHERE invoice_id=?2 AND account_code='1200' AND description=?3",balance,invoiceId,description);db.Execute("UPDATE invoices SET status=?1 WHERE id=?2",balance==0?"Paid":"Issued",invoiceId);}
            }
        }
    }
    private static Guid InstallationId() { var bytes=System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName)); return new Guid(bytes.AsSpan(0,16)); }

    private static void LogChange(NativeSqliteDatabase db, AuthenticatedUser user, Guid changeId, Guid entityId,
        string entityType, string operation, object payloadObject)
    {
        var installationId=InstallationId(); var now=DateTimeOffset.UtcNow.ToString("O");
        db.Execute("UPDATE installations SET last_change_sequence=last_change_sequence+1 WHERE id=?1",installationId.ToString());
        var sequence=db.QueryInt64("SELECT last_change_sequence FROM installations WHERE id=?1",installationId.ToString());
        var payload=JsonSerializer.Serialize(payloadObject); var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        db.Execute("INSERT INTO audit_events(id,user_id,installation_id,action,entity_type,entity_id,reason,occurred_utc,change_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9)",
            Guid.NewGuid().ToString(),user.UserId.ToString(),installationId.ToString(),operation,entityType,entityId.ToString(),payload,now,changeId.ToString());
        db.Execute("INSERT INTO change_log(change_id,organization_id,database_lineage_id,origin_installation_id,sequence_number,entity_type,entity_id,operation,payload_json,payload_sha256,occurred_utc) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,?10,?11)",
            changeId.ToString(),OrganizationId.ToString(),LineageId.ToString(),installationId.ToString(),sequence,entityType,entityId.ToString(),operation,payload,hash,now);
    }
}
