using Columbary.Application;

namespace Columbary.Infrastructure;

public sealed class HistoricalRecordsService(string databasePath) : IHistoricalRecordsService
{
    private static readonly string[] AllowedStatuses = ["Draft", "For Verification", "Verified", "Excluded"];

    public Task<IReadOnlyList<HistoricalRecordEntry>> GetAsync(DateOnly beginning, DateOnly ending, string? search = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        EnsureSchema(db);
        var term = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";
        var rows = db.Query("""
            SELECT h.*,u.display_name,n.niche_code linked_niche_code
              FROM historical_records h JOIN users u ON u.id=h.created_by_user_id
              LEFT JOIN niches n ON n.id=h.linked_niche_id
             WHERE h.transaction_date BETWEEN ?1 AND ?2
               AND (?3 IS NULL OR h.document_number LIKE ?3 OR h.party LIKE ?3
                    OR h.particulars LIKE ?3 OR COALESCE(h.niche_code,'') LIKE ?3)
             ORDER BY h.transaction_date DESC,h.document_type,h.document_number
            """, beginning.ToString("yyyy-MM-dd"), ending.ToString("yyyy-MM-dd"), term);
        var result = rows.Select(x =>
        {
            var lines = db.Query("""
                SELECT l.account_code,a.name,l.description,l.amount_cents
                  FROM historical_record_lines l JOIN account_codes a ON a.code=l.account_code
                 WHERE l.historical_record_id=?1 ORDER BY l.line_number
                """, x["id"]!).Select(l => new HistoricalRecordLine(l["account_code"]!, l["name"]!, l["description"]!, Cents(l["amount_cents"]!))).ToList();
            return new HistoricalRecordEntry(Guid.Parse(x["id"]!), (HistoricalDocumentType)int.Parse(x["document_type"]!),
                x["document_number"]!, DateOnly.Parse(x["transaction_date"]!), x["party"]!, x["particulars"]!,
                x["linked_niche_code"]??x["niche_code"], x["payment_method"], x["check_number"], x["bank_name"], x["source_reference"],
                x["verification_status"]!, x["notes"], x["display_name"]!, DateTimeOffset.Parse(x["created_utc"]!), lines);
        }).ToList();
        return Task.FromResult<IReadOnlyList<HistoricalRecordEntry>>(result);
    }

    public Task<Guid> SaveAsync(SaveHistoricalRecordRequest request, AuthenticatedUser user, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Validate(request);
        if (user.Role != Columbary.Domain.UserRole.Administrator && request.VerificationStatus is "Verified" or "Excluded")
            throw new UnauthorizedAccessException("Only an administrator may verify or exclude a historical record.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        EnsureSchema(db);
        foreach (var line in request.Lines.Where(x => x.Amount > 0))
            if (db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_codes WHERE code=?1 AND is_active=1)", line.AccountCode) == 0)
                throw new InvalidOperationException($"Account {line.AccountCode} is inactive or does not exist.");
        var id = request.Id ?? Guid.NewGuid();
        var overallParticulars=string.IsNullOrWhiteSpace(request.Particulars)
            ?string.Join("; ",request.Lines.Where(x=>x.Amount>0).Select(x=>x.Description.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            :request.Particulars.Trim();
        string? linkedNicheId=null;
        if(!string.IsNullOrWhiteSpace(request.NicheCode))
            linkedNicheId=db.QueryText("SELECT id FROM niches WHERE niche_code=?1",request.NicheCode.Trim())
                ?? throw new InvalidOperationException("Select an assigned donor/niche from the list, or leave the optional link blank.");
        if (db.QueryInt64("SELECT EXISTS(SELECT 1 FROM historical_records WHERE document_type=?1 AND document_number=?2 AND id<>?3)",
                (int)request.DocumentType, request.DocumentNumber.Trim(), id.ToString()) == 1)
            throw new InvalidOperationException($"Historical {request.DocumentType} {request.DocumentNumber.Trim()} has already been encoded.");
        var now = SecureApplicationClock.Now(db).ToString("O");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            if (request.Id is null)
                db.Execute("""
                    INSERT INTO historical_records(id,document_type,document_number,transaction_date,party,particulars,niche_code,
                    payment_method,check_number,bank_name,source_reference,verification_status,notes,created_utc,created_by_user_id,
                    linked_niche_id,
                    updated_utc,updated_by_user_id)
                    VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,?10,?11,?12,?13,?14,?15,?16,?14,?15)
                    """, id.ToString(), (int)request.DocumentType, request.DocumentNumber.Trim(), request.TransactionDate.ToString("yyyy-MM-dd"),
                    request.Party.Trim(), overallParticulars, Empty(request.NicheCode), Empty(request.PaymentMethod),
                    Empty(request.CheckNumber), Empty(request.BankName), Empty(request.SourceReference), request.VerificationStatus,
                    Empty(request.Notes), now, user.UserId.ToString(),linkedNicheId);
            else
            {
                var old = db.Query("SELECT * FROM historical_records WHERE id=?1", id.ToString()).SingleOrDefault()
                    ?? throw new InvalidOperationException("Historical record was not found.");
                if (old["verification_status"] == "Verified" && user.Role != Columbary.Domain.UserRole.Administrator)
                    throw new UnauthorizedAccessException("Only an administrator may edit a verified historical record.");
                db.Execute("""
                    UPDATE historical_records SET document_type=?2,document_number=?3,transaction_date=?4,party=?5,particulars=?6,
                    niche_code=?7,payment_method=?8,check_number=?9,bank_name=?10,source_reference=?11,verification_status=?12,
                    notes=?13,updated_utc=?14,updated_by_user_id=?15,linked_niche_id=?16 WHERE id=?1
                    """, id.ToString(), (int)request.DocumentType, request.DocumentNumber.Trim(), request.TransactionDate.ToString("yyyy-MM-dd"),
                    request.Party.Trim(), overallParticulars, Empty(request.NicheCode), Empty(request.PaymentMethod),
                    Empty(request.CheckNumber), Empty(request.BankName), Empty(request.SourceReference), request.VerificationStatus,
                    Empty(request.Notes), now, user.UserId.ToString(),linkedNicheId);
                db.Execute("DELETE FROM historical_record_lines WHERE historical_record_id=?1", id.ToString());
            }
            var lineNo = 0;
            foreach (var line in request.Lines.Where(x => x.Amount > 0))
                db.Execute("""
                    INSERT INTO historical_record_lines(id,historical_record_id,line_number,account_code,description,amount_cents)
                    VALUES(?1,?2,?3,?4,?5,?6)
                    """, Guid.NewGuid().ToString(), id.ToString(), ++lineNo, line.AccountCode, line.Description.Trim(), ToCents(line.Amount));
            AuditLog.Record(db, user, request.Id is null ? "CreateHistoricalRecord" : "UpdateHistoricalRecord",
                "HistoricalRecord", id.ToString(),
                $"{request.DocumentType} {request.DocumentNumber}; {request.TransactionDate:yyyy-MM-dd}; NON-POSTING; {request.Lines.Sum(x => x.Amount):N2}",
                request.Id is null ? "Insert" : "Update");
            db.Execute("COMMIT");
        }
        catch { db.Execute("ROLLBACK"); throw; }
        return Task.FromResult(id);
    }

    public Task SetVerificationStatusAsync(Guid id, string status, AuthenticatedUser user, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (user.Role != Columbary.Domain.UserRole.Administrator) throw new UnauthorizedAccessException("Only an administrator may verify or exclude historical records.");
        if (!AllowedStatuses.Contains(status)) throw new InvalidOperationException("Invalid historical verification status.");
        using var db = NativeSqliteDatabase.Open(databasePath); EnsureSchema(db);
        if (db.QueryInt64("SELECT EXISTS(SELECT 1 FROM historical_records WHERE id=?1)", id.ToString()) == 0)
            throw new InvalidOperationException("Historical record was not found.");
        db.Execute("UPDATE historical_records SET verification_status=?1,updated_utc=?2,updated_by_user_id=?3 WHERE id=?4",
            status, SecureApplicationClock.Now(db).ToString("O"), user.UserId.ToString(), id.ToString());
        AuditLog.Record(db, user, "ChangeHistoricalVerificationStatus", "HistoricalRecord", id.ToString(), $"Status changed to {status}", "Update");
        return Task.CompletedTask;
    }

    public Task<HistoricalMonthSummary> GetMonthSummaryAsync(int year, int month, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var begin = new DateOnly(year, month, 1); var end = begin.AddMonths(1).AddDays(-1);
        using var db = NativeSqliteDatabase.Open(databasePath); EnsureSchema(db);
        var rows = db.Query("""
            SELECT h.document_type,h.verification_status,COALESCE(SUM(l.amount_cents),0) amount_cents
              FROM historical_records h LEFT JOIN historical_record_lines l ON l.historical_record_id=h.id
             WHERE h.transaction_date BETWEEN ?1 AND ?2 AND h.verification_status<>'Excluded'
             GROUP BY h.id,h.document_type,h.verification_status
            """, begin.ToString("yyyy-MM-dd"), end.ToString("yyyy-MM-dd"));
        decimal receipts = 0, disbursements = 0, deposits = 0; int draft = 0, verify = 0, verified = 0;
        foreach (var x in rows)
        {
            var amount = Cents(x["amount_cents"]!); var type = (HistoricalDocumentType)int.Parse(x["document_type"]!);
            if (type == HistoricalDocumentType.Receipt) receipts += amount;
            else if (type is HistoricalDocumentType.CheckVoucher or HistoricalDocumentType.PettyCashVoucher) disbursements += amount;
            else if (type == HistoricalDocumentType.DepositVoucher) deposits += amount;
            if (x["verification_status"] == "Draft") draft++; else if (x["verification_status"] == "For Verification") verify++; else if (x["verification_status"] == "Verified") verified++;
        }
        return Task.FromResult(new HistoricalMonthSummary(year, month, receipts, disbursements, deposits, draft, verify, verified));
    }

    private static void Validate(SaveHistoricalRecordRequest x)
    {
        if (x.TransactionDate >= new DateOnly(2026, 7, 1)) throw new InvalidOperationException("Historical non-posting records must be dated before July 1, 2026.");
        if (x.TransactionDate < new DateOnly(2026, 1, 1)) throw new InvalidOperationException("This historical register is limited to January through June 2026.");
        if (string.IsNullOrWhiteSpace(x.DocumentNumber)) throw new InvalidOperationException("Enter the original document number.");
        if (string.IsNullOrWhiteSpace(x.Party)) throw new InvalidOperationException("Enter the donor, payer, or payee.");
        if (!AllowedStatuses.Contains(x.VerificationStatus)) throw new InvalidOperationException("Select a valid verification status.");
        var lines = x.Lines.Where(l => l.Amount > 0).ToList();
        if (lines.Count == 0) throw new InvalidOperationException("Enter at least one account breakdown line.");
        if (lines.Any(l => string.IsNullOrWhiteSpace(l.AccountCode) || string.IsNullOrWhiteSpace(l.Description)))
            throw new InvalidOperationException("Every amount requires an account and description.");
    }

    private static void EnsureSchema(NativeSqliteDatabase db)
    {
        db.Execute("""
            CREATE TABLE IF NOT EXISTS historical_records(
              id TEXT PRIMARY KEY,document_type INTEGER NOT NULL,document_number TEXT NOT NULL,transaction_date TEXT NOT NULL,
              party TEXT NOT NULL,particulars TEXT NOT NULL,niche_code TEXT,payment_method TEXT,check_number TEXT,bank_name TEXT,
              source_reference TEXT,verification_status TEXT NOT NULL CHECK(verification_status IN('Draft','For Verification','Verified','Excluded')),
              notes TEXT,created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id),
              updated_utc TEXT NOT NULL,updated_by_user_id TEXT NOT NULL REFERENCES users(id),
              UNIQUE(document_type,document_number));
            """);
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('historical_records') WHERE name='linked_niche_id'")==0)
            db.Execute("ALTER TABLE historical_records ADD COLUMN linked_niche_id TEXT REFERENCES niches(id)");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS historical_record_lines(
              id TEXT PRIMARY KEY,historical_record_id TEXT NOT NULL REFERENCES historical_records(id) ON DELETE CASCADE,
              line_number INTEGER NOT NULL,account_code TEXT NOT NULL REFERENCES account_codes(code),description TEXT NOT NULL,
              amount_cents INTEGER NOT NULL CHECK(amount_cents>0),UNIQUE(historical_record_id,line_number));
            """);
        db.Execute("CREATE INDEX IF NOT EXISTS ix_historical_records_date ON historical_records(transaction_date)");
    }
    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static long ToCents(decimal value) => checked((long)decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero));
    private static decimal Cents(string value) => long.Parse(value) / 100m;
}
