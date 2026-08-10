using System.Globalization;
using System.Text.Json;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class CoreRecordsService(string databasePath) : ICoreRecordsService
{
    private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid LineageId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public async Task EnsureFirstRunAsync(AuthenticatedUser user, CancellationToken cancellationToken = default)
    {
        await new DatabaseInitializer(databasePath).InitializeAsync(cancellationToken);
        using var db = NativeSqliteDatabase.Open(databasePath);
        UpgradeNicheTableForManagedBlocks(db);
        db.Execute("CREATE TABLE IF NOT EXISTS acquisition_payment_verifications(id TEXT PRIMARY KEY,niche_id TEXT NOT NULL UNIQUE REFERENCES niches(id),contract_amount_cents INTEGER NOT NULL,verified_paid_cents INTEGER NOT NULL,payment_date TEXT,reference TEXT,verified_utc TEXT NOT NULL,verified_by_user_id TEXT NOT NULL REFERENCES users(id))");
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('interments') WHERE name='scheduled_time'")==0)
            db.Execute("ALTER TABLE interments ADD COLUMN scheduled_time TEXT");
        if (db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('organizations') WHERE name='address'") == 0)
            db.Execute("ALTER TABLE organizations ADD COLUMN address TEXT");
        if (db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('organizations') WHERE name='phone_number'") == 0)
            db.Execute("ALTER TABLE organizations ADD COLUMN phone_number TEXT");
        foreach(var column in new[]{"prepared_by","checked_by","approved_by"})
            if(db.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('organizations') WHERE name='{column}'")==0)
                db.Execute($"ALTER TABLE organizations ADD COLUMN {column} TEXT");
        var now = DateTimeOffset.UtcNow.ToString("O");
        var installationId = InstallationId();
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT OR IGNORE INTO organizations(id,name,created_utc) VALUES(?1,?2,?3)",
                OrganizationId.ToString(), "Diocesan Shrine and Parish of Our Lady of Fatima", now);
            db.Execute("UPDATE organizations SET name='Diocesan Shrine and Parish of Our Lady of Fatima' WHERE id=?1 AND name='Columbary Office'", OrganizationId.ToString());
            db.Execute("INSERT OR IGNORE INTO users(id,google_subject,email,display_name,role,is_active,created_utc) VALUES(?1,?2,?3,?4,?5,1,?6)",
                user.UserId.ToString(), user.GoogleSubject, user.Email, user.DisplayName, (int)user.Role, now);
            db.Execute("INSERT OR IGNORE INTO installations(id,organization_id,computer_name,database_lineage_id,state,last_change_sequence,created_utc) VALUES(?1,?2,?3,?4,1,0,?5)",
                installationId.ToString(), OrganizationId.ToString(), Environment.MachineName, LineageId.ToString(), now);
            SeedAccountCodes(db);
            MigrateLegacyExtraBlocks(db,user);
            SeedBlocks(db,user,now);
            RenameBlockHToSaintVincentDePaul(db,user);
            RemoveLegacyPettyCashJournalPostings(db,user);
            RemoveTestReceipt06865(db,user);
            RemoveReservedTrialReceipts06878To06882(db,user);
            RemoveLegacyReversedReceipt06885(db,user);
            RemoveEmptyTestNicheP014(db,user);

            var legacyCodes=db.QueryInt64("SELECT COUNT(*) FROM niches WHERE niche_code<>(block_code||printf('%02d',position)||'-'||CAST(level AS TEXT))");
            if(legacyCodes>0)
            {
                var mappings=db.Query("SELECT id,niche_code,block_code,position,level FROM niches")
                    .Select(x=>new{Id=x["id"]!,Old=x["niche_code"]!,New=NicheCode.Format(x["block_code"]!,Int(x,"position"),Int(x,"level"))}).ToList();
                db.Execute("UPDATE niches SET niche_code='#'||id");
                db.Execute("UPDATE niches SET niche_code=block_code||printf('%02d',position)||'-'||CAST(level AS TEXT)");
                foreach(var mapping in mappings)
                    db.Execute("UPDATE customers SET remarks=REPLACE(remarks,?1,?2) WHERE id IN (SELECT customer_id FROM niche_assignments WHERE niche_id=?3)",mapping.Old,mapping.New,mapping.Id);
                Audit(db,user,"MigrateNicheCodes","Niche",null,"Changed niche identities to two-digit row and unpadded floor-level numbering");
            }

            if (db.QueryInt64("SELECT COUNT(*) FROM niches") == 0)
            {
                foreach (var block in new[]{"A","B","C","D","E","F","G","H","P","Q"})
                foreach (var level in Enumerable.Range(1, 7))
                foreach (var position in Enumerable.Range(1, 50))
                {
                    var code = NicheCode.Format(block,position,level);
                    db.Execute("INSERT INTO niches(id,niche_code,block_code,level,position,capacity,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,4,0,?6,?7)",
                        Guid.NewGuid().ToString(), code, block, level, position, now, user.UserId.ToString());
                }
                Audit(db, user, "SeedNiches", "Niche", null, "Generated Blocks A-J with 3,500 positions");
            }
            db.Execute("COMMIT");
        }
        catch
        {
            db.Execute("ROLLBACK");
            throw;
        }
    }

    public Task<DashboardSnapshot> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var total = Count(db, "status <> 8");
        var available = Count(db, "status = 0");
        var reserved = Count(db, "status = 1");
        var acquired = Count(db, "status IN (2,3,4,5)");
        var occupied = Count(db, "status = 4");
        var full = Count(db, "status = 5");
        var scheduled = Count(db, "status = 3");
        var spaces = (int)db.QueryInt64("SELECT COALESCE(SUM(MAX(0,n.capacity-(SELECT COUNT(*) FROM interments i WHERE i.niche_id=n.id AND i.interment_date IS NOT NULL))),0) FROM niches n WHERE n.status<>8");
        var customers = (int)db.QueryInt64("SELECT COUNT(*) FROM customers");
        var backupText = db.QueryText("SELECT MAX(created_utc) FROM backup_history WHERE result=1");
        DateTimeOffset? backup = DateTimeOffset.TryParse(backupText, out var value) ? value : null;
        return Task.FromResult(new DashboardSnapshot(total, available, reserved, acquired, occupied, full,
            scheduled, spaces, customers, backup));
    }

    public Task<OrganizationProfile> GetOrganizationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); using var db=NativeSqliteDatabase.Open(databasePath);
        EnsureOrganizationLogo(db);var row=db.Query("SELECT id,name,address,phone_number,prepared_by,checked_by,approved_by,logo_base64 FROM organizations WHERE id=?1",OrganizationId.ToString()).Single();
        return Task.FromResult(new OrganizationProfile(Guid.Parse(row["id"]!),row["name"]!,row["address"],row["phone_number"],row["prepared_by"],row["checked_by"],row["approved_by"],row["logo_base64"]));
    }

    public Task UpdateOrganizationAsync(string name,string? address,string? phoneNumber,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may edit organization information.");
        if(string.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Organization name is required.");using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("UPDATE organizations SET name=?1,address=?2,phone_number=?3 WHERE id=?4",name.Trim(),EmptyToNull(address),EmptyToNull(phoneNumber),OrganizationId.ToString());Audit(db,user,"UpdateOrganization","Organization",OrganizationId,"Updated printable organization identity");db.Execute("COMMIT");}
        catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task UpdateOrganizationSignatoriesAsync(string name,string? address,string? phoneNumber,string? preparedBy,string? checkedBy,string? approvedBy,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may edit organization information.");
        if(string.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Organization name is required.");using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("UPDATE organizations SET name=?1,address=?2,phone_number=?3,prepared_by=?4,checked_by=?5,approved_by=?6 WHERE id=?7",name.Trim(),EmptyToNull(address),EmptyToNull(phoneNumber),EmptyToNull(preparedBy),EmptyToNull(checkedBy),EmptyToNull(approvedBy),OrganizationId.ToString());Audit(db,user,"UpdateOrganization","Organization",OrganizationId,"Updated printable organization identity and document signatories");db.Execute("COMMIT");}
        catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task UpdateOrganizationLogoAsync(string? logoBase64,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may update the organization logo.");
        if(logoBase64 is{Length:>3_000_000})throw new InvalidOperationException("The organization logo is too large. Select an image smaller than 2 MB.");
        using var db=NativeSqliteDatabase.Open(databasePath);EnsureOrganizationLogo(db);db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("UPDATE organizations SET logo_base64=?1 WHERE id=?2",string.IsNullOrWhiteSpace(logoBase64)?null:logoBase64,OrganizationId.ToString());Audit(db,user,"UpdateOrganizationLogo","Organization",OrganizationId,string.IsNullOrWhiteSpace(logoBase64)?"Removed organization logo":"Uploaded organization logo");db.Execute("COMMIT");}
        catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }
    private static void EnsureOrganizationLogo(NativeSqliteDatabase db){if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('organizations') WHERE name='logo_base64'")==0)db.Execute("ALTER TABLE organizations ADD COLUMN logo_base64 TEXT");}

    public Task<IReadOnlyList<NicheListItem>> GetNichesAsync(string blockCode, string? search = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var term = $"%{(search ?? string.Empty).Trim()}%";
        var rows = db.Query("""
            SELECT n.id,n.niche_code,n.block_code,n.level,n.position,n.capacity,n.status,
                   (SELECT COUNT(*) FROM interments i WHERE i.niche_id=n.id AND i.interment_date IS NOT NULL) interred_count,
                   c.full_name customer_name,
                   EXISTS(SELECT 1 FROM account_transactions t WHERE t.niche_id=n.id
                          AND (t.transaction_date='1900-01-01' OR (t.transaction_date<'2026-07-01' AND EXISTS(SELECT 1 FROM account_codes ac WHERE ac.code=t.account_code AND ac.account_type='Receivable')) OR LOWER(COALESCE(t.description,'')) LIKE '%follow-up%' OR LOWER(COALESCE(t.description,'')) LIKE '%filed document%')
                          AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
                          AND NOT EXISTS(SELECT 1 FROM acquisition_payment_verifications v WHERE v.niche_id=n.id)) account_for_verification,
                   EXISTS(SELECT 1 FROM account_transactions t WHERE t.niche_id=n.id AND t.transaction_kind IN (0,1,2)
                          AND NOT (t.transaction_date<'2026-07-01' AND EXISTS(SELECT 1 FROM account_codes ac WHERE ac.code=t.account_code AND ac.account_type='Receivable'))
                          AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
                          GROUP BY t.account_code HAVING SUM(CASE WHEN t.transaction_kind=0 THEN t.amount_cents ELSE -t.amount_cents END)>0) outstanding_due
            FROM niches n
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL
            LEFT JOIN customers c ON c.id=a.customer_id
            WHERE n.block_code=?1 AND (n.niche_code LIKE ?2 OR COALESCE(c.full_name,'') LIKE ?2)
            ORDER BY n.level,n.position
            """, blockCode, term);
        return Task.FromResult<IReadOnlyList<NicheListItem>>(rows.Select(row=>MapNiche(row,db)).ToList());
    }

    public Task<IReadOnlyList<ColumbaryBlock>> GetBlocksAsync(CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        var rows=db.Query("SELECT code,name,display_order FROM columbary_blocks ORDER BY display_order,code");
        return Task.FromResult<IReadOnlyList<ColumbaryBlock>>(rows.Select(x=>new ColumbaryBlock(x["code"]!,x["name"]!,Int(x,"display_order"))).ToList());
    }

    public Task CreateBlockAsync(CreateBlockRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();RequireAdministrator(user);
        var code=(request.Code??string.Empty).Trim().ToUpperInvariant();var name=(request.Name??string.Empty).Trim();
        if(code.Length is <1 or >3||code.Any(c=>c is <'A' or >'Z'))throw new InvalidOperationException("Block code must contain one to three letters (for example K or AA).");
        if(string.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Block name is required.");
        using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code=?1",code)>0)throw new InvalidOperationException($"Block {code} already exists.");
            var order=db.QueryInt64("SELECT COALESCE(MAX(display_order),0)+1 FROM columbary_blocks");
            db.Execute("INSERT INTO columbary_blocks(code,name,display_order,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5)",code,name,order,DateTimeOffset.UtcNow.ToString("O"),user.UserId.ToString());
            Audit(db,user,"CreateBlock","ColumbaryBlock",null,$"Block {code} — {name}");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task RenameBlockAsync(string blockCode,string newName,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();RequireAdministrator(user);
        var code=(blockCode??string.Empty).Trim().ToUpperInvariant();var name=(newName??string.Empty).Trim();
        if(string.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Enter the new block name.");
        using var db=NativeSqliteDatabase.Open(databasePath);var old=db.QueryText("SELECT name FROM columbary_blocks WHERE code=?1",code)??throw new InvalidOperationException("Block was not found.");
        if(string.Equals(old,name,StringComparison.Ordinal))return Task.CompletedTask;
        db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE columbary_blocks SET name=?1 WHERE code=?2",name,code);Audit(db,user,"RenameBlock","ColumbaryBlock",null,$"Block {code}: {old} → {name}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}
        return Task.CompletedTask;
    }

    public Task CreateNicheAsync(CreateNicheRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();RequireAdministrator(user);var block=request.BlockCode.Trim().ToUpperInvariant();
        if(request.Position is <1 or >50)throw new InvalidOperationException("Position must be between 1 and 50.");
        if(request.Level is <1 or >7)throw new InvalidOperationException("Level must be between 1 and 7.");
        if(request.Capacity is <1 or >20)throw new InvalidOperationException("Capacity must be between 1 and 20.");
        var code=NicheCode.Format(block,request.Position,request.Level);using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code=?1",block)==0)throw new InvalidOperationException("Select an existing block.");
            if(db.QueryInt64("SELECT COUNT(*) FROM niches WHERE niche_code=?1",code)>0)throw new InvalidOperationException($"Niche {code} already exists.");
            var id=Guid.NewGuid();db.Execute("INSERT INTO niches(id,niche_code,block_code,level,position,capacity,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,0,?7,?8)",id.ToString(),code,block,request.Level,request.Position,request.Capacity,DateTimeOffset.UtcNow.ToString("O"),user.UserId.ToString());
            Audit(db,user,"CreateNiche","Niche",id,code);db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task DeleteNicheAsync(string nicheCode,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();RequireAdministrator(user);using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try
        {
            var row=db.Query("SELECT id,status FROM niches WHERE niche_code=?1",nicheCode).SingleOrDefault()??throw new InvalidOperationException("Niche was not found.");
            EnsureNicheHasNoLinkedRecords(db,row["id"]!,nicheCode);
            db.Execute("DELETE FROM niches WHERE id=?1",row["id"]!);Audit(db,user,"DeleteNiche","Niche",Guid.Parse(row["id"]!),nicheCode);db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task DeleteBlockAsync(string blockCode,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();RequireAdministrator(user);var code=blockCode.Trim().ToUpperInvariant();using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try
        {
            if(db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code=?1",code)==0)throw new InvalidOperationException("Block was not found.");
            foreach(var niche in db.Query("SELECT id,niche_code FROM niches WHERE block_code=?1",code))EnsureNicheHasNoLinkedRecords(db,niche["id"]!,niche["niche_code"]!);
            db.Execute("DELETE FROM niches WHERE block_code=?1",code);db.Execute("DELETE FROM columbary_blocks WHERE code=?1",code);
            Audit(db,user,"DeleteBlock","ColumbaryBlock",null,$"Deleted empty Block {code}");db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetAvailableNicheCodesAsync(CancellationToken cancellationToken = default) =>
        GetCodeListAsync("SELECT niche_code FROM niches WHERE status=0 ORDER BY niche_code", cancellationToken);

    public Task<IReadOnlyList<string>> GetAssignedNicheCodesAsync(CancellationToken cancellationToken = default) =>
        GetCodeListAsync("SELECT niche_code FROM niches WHERE status IN (2,3,4) ORDER BY niche_code", cancellationToken);

    public Task<NicheProfile> GetNicheProfileAsync(string nicheCode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var row = db.Query("""
            SELECT n.id,n.niche_code,b.name block_name,n.status,n.capacity,
                   (SELECT COUNT(*) FROM interments i WHERE i.niche_id=n.id AND i.interment_date IS NOT NULL) interred_count,
                   c.id customer_id,c.full_name,c.contact_number,c.email,c.address,c.remarks,a.acquired_date
            FROM niches n
            JOIN columbary_blocks b ON b.code=n.block_code
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL
            LEFT JOIN customers c ON c.id=a.customer_id
            WHERE n.niche_code=?1
            """, nicheCode).SingleOrDefault() ?? throw new InvalidOperationException("Niche was not found.");
        DateOnly? acquired = DateOnly.TryParse(row["acquired_date"], out var parsed) ? parsed : null;
        var completed = db.Query("SELECT interred_name,interment_date FROM interments WHERE niche_id=?1 AND interment_date IS NOT NULL ORDER BY interment_date,id",
            row["id"]!).Select(x => new ProfileCompletedInterment(x["interred_name"]!,
                DateOnly.Parse(x["interment_date"]!))).ToList();
        var names = completed.Select(x => x.InterredName).ToList();
        var schedules = db.Query("SELECT interred_name,scheduled_date,scheduled_time,remarks FROM interments WHERE niche_id=?1 AND scheduled_date IS NOT NULL AND interment_date IS NULL ORDER BY scheduled_date,COALESCE(scheduled_time,'00:00'),id",
            row["id"]!).Select(x => new ProfileIntermentSchedule(x["interred_name"]!,
                DateOnly.Parse(x["scheduled_date"]!),ParseTime(x["scheduled_time"]),x["remarks"])).ToList();
        return Task.FromResult(new NicheProfile(
            Guid.Parse(row["id"]!),row["niche_code"]!,row["block_name"]!,(NicheStatus)Int(row,"status"),Int(row,"capacity"),
            Int(row,"interred_count"), row["customer_id"] is null ? null : Guid.Parse(row["customer_id"]!),
            row["full_name"], row["contact_number"], row["email"], row["address"], acquired, row["remarks"], names, completed, schedules));
    }

    public Task<IReadOnlyList<ScheduledIntermentItem>> GetScheduledIntermentsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var rows = db.Query("""
            SELECT i.id,n.niche_code,i.interred_name,i.scheduled_date,i.scheduled_time,c.full_name
            FROM interments i
            JOIN niches n ON n.id=i.niche_id
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL
            LEFT JOIN customers c ON c.id=a.customer_id
            WHERE i.scheduled_date IS NOT NULL AND i.interment_date IS NULL
            ORDER BY i.scheduled_date,COALESCE(i.scheduled_time,'00:00'),n.niche_code
            """);
        var now=DateTime.Now;
        return Task.FromResult<IReadOnlyList<ScheduledIntermentItem>>(rows.Select(x =>
        {
            var date=DateOnly.Parse(x["scheduled_date"]!);var time=ParseTime(x["scheduled_time"]);
            var overdue=date.ToDateTime(time??TimeOnly.MaxValue)<now;
            return new ScheduledIntermentItem(Guid.Parse(x["id"]!),x["niche_code"]!,x["interred_name"]!,date,time,x["full_name"],overdue?"Overdue":"Scheduled");
        }).ToList());
    }

    public Task<IReadOnlyList<IntermentRecordItem>> GetIntermentRecordsAsync(string? search=null,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var term=$"%{(search??string.Empty).Trim()}%";
        var rows=db.Query("""
            SELECT i.id,n.niche_code,i.interred_name,i.scheduled_date,i.scheduled_time,i.interment_date,i.remarks,c.full_name
            FROM interments i JOIN niches n ON n.id=i.niche_id
            LEFT JOIN niche_assignments a ON a.niche_id=n.id AND a.ended_date IS NULL LEFT JOIN customers c ON c.id=a.customer_id
            WHERE n.niche_code LIKE ?1 OR i.interred_name LIKE ?1 OR COALESCE(c.full_name,'') LIKE ?1 OR COALESCE(i.remarks,'') LIKE ?1
            ORDER BY COALESCE(i.interment_date,i.scheduled_date,'9999-12-31') DESC,i.created_utc DESC
            """,term);
        return Task.FromResult<IReadOnlyList<IntermentRecordItem>>(rows.Select(x=>new IntermentRecordItem(Guid.Parse(x["id"]!),x["niche_code"]!,x["interred_name"]!,ParseDate(x["scheduled_date"]),ParseTime(x["scheduled_time"]),ParseDate(x["interment_date"]),x["remarks"],x["full_name"])).ToList());
    }

    public Task UpdateIntermentAsync(UpdateIntermentRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(request.InterredName))throw new InvalidOperationException("Interred person's name is required.");if(request.ScheduledDate is null&&request.IntermentDate is null)throw new InvalidOperationException("Enter a scheduled date or actual interment date.");
        using var db=NativeSqliteDatabase.Open(databasePath);var row=db.Query("SELECT niche_id FROM interments WHERE id=?1",request.Id.ToString()).SingleOrDefault()??throw new InvalidOperationException("Interment record was not found.");db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("UPDATE interments SET interred_name=?1,scheduled_date=?2,scheduled_time=?3,interment_date=?4,remarks=?5 WHERE id=?6",request.InterredName.Trim(),Date(request.ScheduledDate),Time(request.ScheduledDate is null?null:request.ScheduledTime),Date(request.IntermentDate),EmptyToNull(request.Remarks),request.Id.ToString());RecalculateNicheStatus(db,row["niche_id"]!);Audit(db,user,"UpdateInterment","Interment",request.Id,$"{request.InterredName}; scheduled {Date(request.ScheduledDate)} {Time(request.ScheduledTime)}; interred {Date(request.IntermentDate)}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task DeleteIntermentAsync(Guid intermentId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter a reason for deleting the interment record.");using var db=NativeSqliteDatabase.Open(databasePath);var row=db.Query("SELECT niche_id,interred_name FROM interments WHERE id=?1",intermentId.ToString()).SingleOrDefault()??throw new InvalidOperationException("Interment record was not found.");db.Execute("BEGIN IMMEDIATE");
        try{db.Execute("DELETE FROM interments WHERE id=?1",intermentId.ToString());RecalculateNicheStatus(db,row["niche_id"]!);Audit(db,user,"DeleteInterment","Interment",intermentId,$"{row["interred_name"]}; {reason.Trim()}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    private Task<IReadOnlyList<string>> GetCodeListAsync(string sql, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        return Task.FromResult<IReadOnlyList<string>>(db.Query(sql).Select(x => x["niche_code"]!).ToList());
    }

    public Task<IReadOnlyList<CustomerListItem>> SearchCustomersAsync(string? search,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var term = $"%{(search ?? string.Empty).Trim()}%";
        var rows = db.Query("""
            SELECT c.id,c.full_name,c.contact_number,c.email,c.address,n.id niche_id,n.niche_code,n.status,
                   COALESCE((SELECT COUNT(*) FROM interments i WHERE i.niche_id=n.id AND i.interment_date IS NOT NULL),0) interred_count,
                   EXISTS(SELECT 1 FROM account_transactions t WHERE t.niche_id=n.id AND t.transaction_kind IN (0,1,2)
                          AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
                          GROUP BY t.account_code HAVING SUM(CASE WHEN t.transaction_kind=0 THEN t.amount_cents ELSE -t.amount_cents END)>0) outstanding_due
            FROM customers c
            LEFT JOIN niche_assignments a ON a.customer_id=c.id AND a.ended_date IS NULL
            LEFT JOIN niches n ON n.id=a.niche_id
            WHERE c.full_name LIKE ?1 OR COALESCE(c.email,'') LIKE ?1 OR COALESCE(n.niche_code,'') LIKE ?1
            ORDER BY c.full_name LIMIT 500
            """, term);
        return Task.FromResult<IReadOnlyList<CustomerListItem>>(rows.Select(row => new CustomerListItem(
            Guid.Parse(row["id"]!), row["full_name"]!, row["contact_number"], row["email"], row["address"],
            row["niche_code"], row["status"] is null ? null : ((NicheStatus)Int(row, "status")).ToString(),Int(row,"interred_count"),row["niche_id"] is not null&&HasOutstandingDue(db,row["niche_id"]!))).ToList());
    }

    public Task<Guid> CreateCustomerAndAssignAsync(NewCustomerRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.FullName)) throw new InvalidOperationException("Customer name is required.");
        if (!NicheCode.IsValid(request.NicheCode)) throw new InvalidOperationException("Select a valid niche.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        var niche = db.Query("SELECT id,status FROM niches WHERE niche_code=?1", request.NicheCode).SingleOrDefault()
            ?? throw new InvalidOperationException("The selected niche was not found.");
        if (Int(niche, "status") != (int)NicheStatus.Available)
            throw new InvalidOperationException("The selected niche is no longer available.");

        var customerId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow.ToString("O");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT INTO customers(id,full_name,contact_number,email,address,remarks,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8)",
                customerId.ToString(), request.FullName.Trim(), EmptyToNull(request.ContactNumber), EmptyToNull(request.Email),
                EmptyToNull(request.Address), LocationRemarks(request.NicheCode,request.Remarks), now, user.UserId.ToString());
            db.Execute("INSERT INTO niche_assignments(id,niche_id,customer_id,acquired_date,status,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,'Active',?5,?6)",
                assignmentId.ToString(), niche["id"]!, customerId.ToString(), request.AcquiredDate.ToString("yyyy-MM-dd"), now, user.UserId.ToString());
            db.Execute("UPDATE niches SET status=?1 WHERE id=?2", (int)NicheStatus.AcquiredVacant, niche["id"]!);
            Audit(db, user, "CreateCustomerAndAssign", "Customer", customerId, request.NicheCode);
            db.Execute("COMMIT");
            return Task.FromResult(customerId);
        }
        catch { db.Execute("ROLLBACK"); throw; }
    }

    public Task UpdateCustomerAsync(UpdateCustomerRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new InvalidOperationException("The donor's full name is required.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        var assignedNiche=db.QueryText("SELECT n.niche_code FROM niche_assignments a JOIN niches n ON n.id=a.niche_id WHERE a.customer_id=?1 AND a.ended_date IS NULL",request.CustomerId.ToString());
        if(assignedNiche is null)throw new InvalidOperationException("The donor profile or active niche assignment was not found.");
        var before=db.Query("SELECT full_name,contact_number,email,address,remarks FROM customers WHERE id=?1",request.CustomerId.ToString()).SingleOrDefault()
            ??throw new InvalidOperationException("The donor profile was not found.");
        var newName=request.FullName.Trim();var newContact=EmptyToNull(request.ContactNumber);var newEmail=EmptyToNull(request.Email);
        var newAddress=EmptyToNull(request.Address);var newRemarks=LocationRemarks(assignedNiche,request.Remarks);
        var oldValues=new Dictionary<string,object?>{{"Full Name",before["full_name"]},{"Contact Number",before["contact_number"]},
            {"Email Address",before["email"]},{"Home Address",before["address"]},{"Remarks",before["remarks"]}};
        var newValues=new Dictionary<string,object?>{{"Full Name",newName},{"Contact Number",newContact},
            {"Email Address",newEmail},{"Home Address",newAddress},{"Remarks",newRemarks}};
        var changes=DescribeChanges(oldValues,newValues);
        if(changes.Count==0)return Task.CompletedTask;
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("UPDATE customers SET full_name=?1,contact_number=?2,email=?3,address=?4,remarks=?5 WHERE id=?6",
                newName,newContact,newEmail,newAddress,newRemarks,request.CustomerId.ToString());
            Audit(db,user,"UpdateCustomer","Customer",request.CustomerId,
                $"Updated donor profile {newName}: "+string.Join("; ",changes.Select(x=>$"{x.Key}: {Display(x.Value.Before)} → {Display(x.Value.After)}")),
                changes);
            db.Execute("COMMIT");
        }
        catch { db.Execute("ROLLBACK"); throw; }
        return Task.CompletedTask;
    }

    public Task RemoveNicheAssignmentAsync(string nicheCode, string reason, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (user.Role != UserRole.Administrator)
            throw new UnauthorizedAccessException("Only an administrator may remove a niche assignment.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Enter the reason for removing the niche assignment.");

        using var db = NativeSqliteDatabase.Open(databasePath);
        var assignment = db.Query("""
            SELECT a.id,a.niche_id,a.customer_id,c.full_name
            FROM niche_assignments a
            JOIN niches n ON n.id=a.niche_id
            JOIN customers c ON c.id=a.customer_id
            WHERE n.niche_code=?1 AND a.ended_date IS NULL
            """, nicheCode).SingleOrDefault()
            ?? throw new InvalidOperationException("This niche has no active donor assignment.");

        var linkedRecords = new[]
        {
            ("interments", "inurnment records"),
            ("account_transactions", "accounting transactions"),
            ("contract_installment_schedule", "installment schedules"),
            ("annual_assessments", "annual-maintenance assessments"),
            ("advance_allocations", "advance-payment allocations"),
            ("acquisition_payment_verifications", "acquisition-payment verification"),
            ("invoices", "invoices")
        };
        foreach (var (table, label) in linkedRecords)
        {
            if (db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?1", table) == 0) continue;
            var count=table switch
            {
                "account_transactions"=>db.QueryInt64("""
                    SELECT COUNT(*) FROM account_transactions t
                    WHERE t.niche_id=?1 AND t.status='Posted' AND t.transaction_kind<>4
                      AND NOT EXISTS(
                          SELECT 1 FROM account_transactions r
                          WHERE r.reverses_transaction_id=t.id AND r.status='Posted')
                    """,assignment["niche_id"]!),
                "invoices"=>db.QueryInt64("SELECT COUNT(*) FROM invoices WHERE niche_id=?1 AND status<>'Deleted'",assignment["niche_id"]!),
                _=>db.QueryInt64($"SELECT COUNT(*) FROM {table} WHERE niche_id=?1", assignment["niche_id"]!)
            };
            if (count > 0)
                throw new InvalidOperationException(
                    $"The assignment for {nicheCode} cannot be removed because the niche has {(table=="account_transactions"?"active accounting transactions":label)}. Correct, cancel, or transfer those records first so another donor does not inherit them.");
        }

        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("DELETE FROM niche_assignments WHERE id=?1", assignment["id"]!);
            db.Execute("UPDATE niches SET status=?1 WHERE id=?2",
                (int)NicheStatus.Available, assignment["niche_id"]!);
            Audit(db, user, "DeleteErroneousNicheAssignment", "NicheAssignment",
                Guid.Parse(assignment["id"]!),
                $"{nicheCode}; donor {assignment["full_name"]}; reason: {reason.Trim()}");
            db.Execute("COMMIT");
        }
        catch
        {
            db.Execute("ROLLBACK");
            throw;
        }
        return Task.CompletedTask;
    }

    public Task<Guid> RecordIntermentAsync(NewIntermentRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.InterredName)) throw new InvalidOperationException("Interred person's name is required.");
        if (request.ScheduledDate is null && request.IntermentDate is null)
            throw new InvalidOperationException("Enter a scheduled date or actual interment date.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        var niche = db.Query("SELECT id,capacity,status FROM niches WHERE niche_code=?1", request.NicheCode).SingleOrDefault()
            ?? throw new InvalidOperationException("The selected niche was not found.");
        var current = (NicheStatus)Int(niche, "status");
        if (current is NicheStatus.Available or NicheStatus.NonAssignable or NicheStatus.Full)
            throw new InvalidOperationException("The selected niche cannot accept this interment.");
        var actualCount = (int)db.QueryInt64("SELECT COUNT(*) FROM interments WHERE niche_id=?1 AND interment_date IS NOT NULL", niche["id"]!);
        var capacity = Int(niche, "capacity");
        if (request.IntermentDate is not null && actualCount >= capacity)
            throw new InvalidOperationException("The niche is already at capacity.");

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow.ToString("O");
        var newCount = actualCount + (request.IntermentDate is null ? 0 : 1);
        var newStatus = request.IntermentDate is not null
            ? (newCount >= capacity ? NicheStatus.Full : NicheStatus.Occupied)
            : NicheStatus.IntermentScheduled;
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("INSERT INTO interments(id,niche_id,interred_name,scheduled_date,scheduled_time,interment_date,remarks,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9)",
                id.ToString(), niche["id"]!, request.InterredName.Trim(), Date(request.ScheduledDate),Time(request.ScheduledDate is null?null:request.ScheduledTime),Date(request.IntermentDate),
                EmptyToNull(request.Remarks), now, user.UserId.ToString());
            db.Execute("UPDATE niches SET status=?1 WHERE id=?2", (int)newStatus, niche["id"]!);
            Audit(db, user, "RecordInterment", "Interment", id, request.NicheCode);
            db.Execute("COMMIT");
            return Task.FromResult(id);
        }
        catch { db.Execute("ROLLBACK"); throw; }
    }

    public Task SetStructuralAvailabilityAsync(string nicheCode, bool nonAssignable, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (user.Role != UserRole.Administrator)
            throw new UnauthorizedAccessException("Only an administrator may change structural niche availability.");
        using var db = NativeSqliteDatabase.Open(databasePath);
        var row = db.Query("SELECT id,status FROM niches WHERE niche_code=?1", nicheCode).SingleOrDefault()
            ?? throw new InvalidOperationException("Niche was not found.");
        var current = (NicheStatus)Int(row, "status");
        if (nonAssignable && current != NicheStatus.Available)
            throw new InvalidOperationException("Only an available niche may be marked Non-Assignable.");
        if (!nonAssignable && current != NicheStatus.NonAssignable)
            throw new InvalidOperationException("Only a Non-Assignable position may be restored.");
        var next = nonAssignable ? NicheStatus.NonAssignable : NicheStatus.Available;
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("UPDATE niches SET status=?1,capacity=?2 WHERE id=?3",
                (int)next, nonAssignable ? 0 : 4, row["id"]!);
            Audit(db, user, nonAssignable ? "MarkNonAssignable" : "RestoreAssignable",
                "Niche", Guid.Parse(row["id"]!), nicheCode);
            db.Execute("COMMIT");
        }
        catch { db.Execute("ROLLBACK"); throw; }
        return Task.CompletedTask;
    }

    public Task CompleteScheduledIntermentAsync(Guid intermentId, DateOnly actualDate, AuthenticatedUser user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var db = NativeSqliteDatabase.Open(databasePath);
        var row = db.Query("""
            SELECT i.id,i.niche_id,n.niche_code,n.capacity,
                   (SELECT COUNT(*) FROM interments x WHERE x.niche_id=n.id AND x.interment_date IS NOT NULL) interred_count
            FROM interments i JOIN niches n ON n.id=i.niche_id
            WHERE i.id=?1 AND i.interment_date IS NULL
            """, intermentId.ToString()).SingleOrDefault()
            ?? throw new InvalidOperationException("The scheduled interment was not found or was already completed.");
        var count = Int(row, "interred_count");
        var capacity = Int(row, "capacity");
        if (count >= capacity) throw new InvalidOperationException("The niche is already at capacity.");
        var newStatus = count + 1 >= capacity ? NicheStatus.Full : NicheStatus.Occupied;
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("UPDATE interments SET interment_date=?1 WHERE id=?2",
                actualDate.ToString("yyyy-MM-dd"), intermentId.ToString());
            db.Execute("UPDATE niches SET status=?1 WHERE id=?2", (int)newStatus, row["niche_id"]!);
            Audit(db, user, "CompleteScheduledInterment", "Interment", intermentId,
                $"{row["niche_code"]} completed {actualDate:yyyy-MM-dd}");
            db.Execute("COMMIT");
        }
        catch { db.Execute("ROLLBACK"); throw; }
        return Task.CompletedTask;
    }

    private static int Count(NativeSqliteDatabase db, string predicate) =>
        (int)db.QueryInt64($"SELECT COUNT(*) FROM niches WHERE {predicate}");

    private static void RequireAdministrator(AuthenticatedUser user)
    {if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may manage blocks and niches.");}

    private static void EnsureNicheHasNoLinkedRecords(NativeSqliteDatabase db,string nicheId,string nicheCode)
    {
        var links=new[]{("niche_assignments","donor assignments"),("interments","interments"),("account_transactions","account transactions"),("contract_installment_schedule","installment schedules"),("annual_assessments","annual assessments"),("advance_allocations","advance allocations")};
        foreach(var (table,label) in links)
            if(db.QueryInt64($"SELECT COUNT(*) FROM {table} WHERE niche_id=?1",nicheId)>0)
                throw new InvalidOperationException($"Niche {nicheCode} cannot be deleted because it has {label}. Records must be preserved for audit and accounting history.");
    }

    private static void UpgradeNicheTableForManagedBlocks(NativeSqliteDatabase db)
    {
        var sql=db.QueryText("SELECT sql FROM sqlite_master WHERE type='table' AND name='niches'")??string.Empty;
        if(!sql.Contains("[A-J]",StringComparison.Ordinal))return;
        db.Execute("PRAGMA foreign_keys=OFF");db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("""
                CREATE TABLE niches_new (id TEXT PRIMARY KEY,niche_code TEXT NOT NULL UNIQUE,
                block_code TEXT NOT NULL CHECK(length(block_code) BETWEEN 1 AND 3 AND block_code NOT GLOB '*[^A-Z]*'),
                level INTEGER NOT NULL CHECK(level BETWEEN 1 AND 7),position INTEGER NOT NULL CHECK(position BETWEEN 1 AND 50),
                capacity INTEGER NOT NULL DEFAULT 4 CHECK(capacity >= 0),status INTEGER NOT NULL,remarks TEXT,created_utc TEXT NOT NULL,
                created_by_user_id TEXT NOT NULL REFERENCES users(id),UNIQUE(block_code,level,position));
                INSERT INTO niches_new SELECT * FROM niches;
                DROP TABLE niches;
                ALTER TABLE niches_new RENAME TO niches;
                """);
            db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}finally{db.Execute("PRAGMA foreign_keys=ON");}
    }

    private static void SeedBlocks(NativeSqliteDatabase db,AuthenticatedUser user,string now)
    {
        var blocks=new[]{("A","Sister Lucia"),("B","Saint Francisco"),("C","Saint Jacinta"),("D","Angel of Peace"),("E","Sacred Heart of Jesus"),("F","Immaculate Heart of Mary"),("G","Saint Joseph"),("H","Saint Vincent De Paul"),("P","Padre Pio"),("Q","Extra Block")};
        for(var index=0;index<blocks.Length;index++)db.Execute("INSERT OR IGNORE INTO columbary_blocks(code,name,display_order,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5)",blocks[index].Item1,blocks[index].Item2,index+1,now,user.UserId.ToString());
    }

    private static void RenameBlockHToSaintVincentDePaul(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="rename-block-h-saint-vincent-de-paul-v1";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;
        var oldName=db.QueryText("SELECT name FROM columbary_blocks WHERE code='H'");
        if(string.Equals(oldName,"San Lorenzo Ruiz",StringComparison.OrdinalIgnoreCase))
        {
            db.Execute("UPDATE columbary_blocks SET name='Saint Vincent De Paul' WHERE code='H' AND name=?1",oldName);
            db.Execute("UPDATE customers SET remarks=REPLACE(remarks,'San Lorenzo Ruiz','Saint Vincent De Paul') WHERE remarks LIKE '%San Lorenzo Ruiz%' AND id IN (SELECT customer_id FROM niche_assignments WHERE niche_id IN (SELECT id FROM niches WHERE block_code='H'))");
            Audit(db,user,"RenameBlock","ColumbaryBlock",null,"Block H: San Lorenzo Ruiz → Saint Vincent De Paul; updated linked donor remarks.");
        }
        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",migrationKey,DateTimeOffset.UtcNow.ToString("O"));
    }

    private static void MigrateLegacyExtraBlocks(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        var hasI=db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code='I'")>0;
        var hasJ=db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code='J'")>0;
        if(!hasI&&!hasJ)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM columbary_blocks WHERE code IN ('P','Q')")>0)
            throw new InvalidOperationException("Block I/J cannot be migrated because Block P or Q already exists. Resolve the duplicate block codes first.");

        var mappings=db.Query("SELECT id,niche_code,block_code,position,level FROM niches WHERE block_code IN ('I','J') ORDER BY CASE block_code WHEN 'J' THEN 0 ELSE 1 END")
            .Select(x=>new
            {
                Id=x["id"]!,OldCode=x["niche_code"]!,OldBlock=x["block_code"]!,
                NewBlock=x["block_code"]=="I"?"P":"Q",
                OldName=x["block_code"]=="I"?"San Pedro Calungsod":"Padre Pio",
                NewName=x["block_code"]=="I"?"Padre Pio":"Extra Block",
                NewCode=NicheCode.Format(x["block_code"]=="I"?"P":"Q",Int(x,"position"),Int(x,"level"))
            }).ToList();

        foreach(var mapping in mappings)
        {
            foreach(var donor in db.Query("SELECT DISTINCT c.id,c.remarks FROM customers c JOIN niche_assignments a ON a.customer_id=c.id WHERE a.niche_id=?1",mapping.Id))
            {
                var remarks=donor["remarks"];
                if(string.IsNullOrWhiteSpace(remarks))continue;
                var updated=remarks.Replace(mapping.OldCode,mapping.NewCode,StringComparison.OrdinalIgnoreCase)
                    .Replace(mapping.OldName,mapping.NewName,StringComparison.OrdinalIgnoreCase)
                    .Replace($"Block {mapping.OldBlock}",$"Block {mapping.NewBlock}",StringComparison.OrdinalIgnoreCase);
                db.Execute("UPDATE customers SET remarks=?1 WHERE id=?2",updated,donor["id"]!);
            }
        }
        db.Execute("UPDATE niches SET niche_code='#BLOCK-MIGRATION-'||id WHERE block_code IN ('I','J')");
        foreach(var mapping in mappings)
            db.Execute("UPDATE niches SET block_code=?1,niche_code=?2 WHERE id=?3",mapping.NewBlock,mapping.NewCode,mapping.Id);
        db.Execute("UPDATE columbary_blocks SET code='P',name='Padre Pio',display_order=9 WHERE code='I'");
        db.Execute("UPDATE columbary_blocks SET code='Q',name='Extra Block',display_order=10 WHERE code='J'");
        Audit(db,user,"MigrateBlockCodes","ColumbaryBlock",null,
            "Migrated Block I to Block P — Padre Pio and Block J to Block Q — Extra Block; updated niche codes and donor remarks.");
    }

    private static void RemoveLegacyPettyCashJournalPostings(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='source_type'")==0)return;
        var count=db.QueryInt64("SELECT COUNT(*) FROM journal_vouchers WHERE source_type='PettyCashVoucher'");
        if(count==0)return;
        db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id IN (SELECT id FROM journal_vouchers WHERE source_type='PettyCashVoucher')");
        db.Execute("DELETE FROM journal_vouchers WHERE source_type='PettyCashVoucher'");
        Audit(db,user,"RemoveLegacyPettyCashJournalPostings","JournalVoucher",null,
            $"Removed {count} legacy PCV-generated journal entries. PCVs are memorandum records; expenses post through replenishment Check Vouchers.");
    }

    private static void RemoveTestReceipt06865(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="remove-test-receipt-ar06865-v1";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_transactions') WHERE name='receipt_group_id'")==0)
            db.Execute("ALTER TABLE account_transactions ADD COLUMN receipt_group_id TEXT");

        var initial=db.Query("""
            SELECT id,receipt_group_id
            FROM account_transactions
            WHERE document_type=0
              AND REPLACE(UPPER(COALESCE(document_number,'')),'AR#','')='06865'
            """);
        var ids=initial.Select(x=>x["id"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var group in initial.Select(x=>x["receipt_group_id"]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            foreach(var row in db.Query("SELECT id FROM account_transactions WHERE receipt_group_id=?1",group))
                ids.Add(row["id"]!);

        // Include any reversal rows so no orphan correction remains after removing the test receipt.
        var reversalIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var id in ids.ToList())
            foreach(var reversal in db.Query("SELECT id FROM account_transactions WHERE reverses_transaction_id=?1",id))
            {
                reversalIds.Add(reversal["id"]!);
                ids.Add(reversal["id"]!);
            }

        foreach(var id in ids)
        {
            if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='advance_allocations')")==1)
                db.Execute("DELETE FROM advance_allocations WHERE payment_transaction_id=?1",id);
            var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id);
            if(journal is not null)
            {
                db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);
                db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);
            }
        }
        foreach(var id in reversalIds)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        foreach(var id in ids.Where(x=>!reversalIds.Contains(x)))db.Execute("DELETE FROM account_transactions WHERE id=?1",id);

        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",
            migrationKey,DateTimeOffset.UtcNow.ToString("O"));
        Audit(db,user,"RemoveTestReceipt","AccountTransaction",null,
            ids.Count==0
                ?"One-time cleanup checked for test receipt AR#06865; no matching record was present."
                :$"One-time cleanup permanently removed test receipt AR#06865, {ids.Count} transaction line(s), and their linked journal entries.");
    }

    private static void RemoveEmptyTestNicheP014(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="remove-empty-test-niche-p01-4-v1";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;

        var niche=db.Query("SELECT id FROM niches WHERE niche_code='P01-4'").SingleOrDefault();
        if(niche is null)
        {
            db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",
                migrationKey,DateTimeOffset.UtcNow.ToString("O"));
            return;
        }

        var protectedLinks=new[]{"interments","contract_installment_schedule","annual_assessments",
            "advance_allocations","acquisition_payment_verifications","invoices"};
        var linked=protectedLinks.Where(table=>
                db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?1",table)>0&&
                db.QueryInt64($"SELECT COUNT(*) FROM {table} WHERE niche_id=?1",niche["id"]!)>0)
            .ToList();
        if(linked.Count>0)return;

        var assignment=db.Query("""
            SELECT a.id,a.customer_id,c.full_name
            FROM niche_assignments a JOIN customers c ON c.id=a.customer_id
            WHERE a.niche_id=?1 AND a.ended_date IS NULL
            """,niche["id"]!).SingleOrDefault();
        if(assignment is not null&&assignment["full_name"]!="-")return;

        var transactionIds=db.Query("SELECT id FROM account_transactions WHERE niche_id=?1",niche["id"]!)
            .Select(x=>x["id"]!).ToList();
        foreach(var id in transactionIds)
        {
            var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id);
            if(journal is not null)
            {
                db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);
                db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);
            }
        }
        foreach(var id in transactionIds.Where(id=>
                    db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_transactions WHERE id=?1 AND reverses_transaction_id IS NOT NULL)",id)==1))
            db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        foreach(var id in transactionIds)
            db.Execute("DELETE FROM account_transactions WHERE id=?1",id);

        if(assignment is not null)
        {
            db.Execute("DELETE FROM niche_assignments WHERE id=?1",assignment["id"]!);
            if(db.QueryInt64("SELECT COUNT(*) FROM niche_assignments WHERE customer_id=?1",assignment["customer_id"]!)==0)
                db.Execute("DELETE FROM customers WHERE id=?1",assignment["customer_id"]!);
        }
        db.Execute("UPDATE niches SET status=?1 WHERE id=?2",(int)NicheStatus.Available,niche["id"]!);
        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",
            migrationKey,DateTimeOffset.UtcNow.ToString("O"));
        Audit(db,user,"ReleaseTestNiche","Niche",Guid.Parse(niche["id"]!),
            $"One-time cleanup removed the P01-4 placeholder profile and {transactionIds.Count} trial transaction(s), then restored the niche to Available.");
    }

    private static void RemoveTestReceipt06878(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="remove-test-receipt-ar06878-v1";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_transactions') WHERE name='receipt_group_id'")==0)
            db.Execute("ALTER TABLE account_transactions ADD COLUMN receipt_group_id TEXT");
        var initial=db.Query("SELECT id,niche_id,receipt_group_id FROM account_transactions WHERE document_type=0 AND REPLACE(UPPER(COALESCE(document_number,'')),'AR#','')='06878'");
        var ids=initial.Select(x=>x["id"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var group in initial.Select(x=>x["receipt_group_id"]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            foreach(var row in db.Query("SELECT id FROM account_transactions WHERE receipt_group_id=?1",group))ids.Add(row["id"]!);
        var reversals=ids.SelectMany(id=>db.Query("SELECT id FROM account_transactions WHERE reverses_transaction_id=?1",id).Select(x=>x["id"]!)).ToList();
        foreach(var id in ids.Concat(reversals))
        {
            var journal=db.QueryText("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id);
            if(journal is null)continue;
            db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal);
            db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal);
        }
        foreach(var id in reversals)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        foreach(var id in ids)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",migrationKey,DateTimeOffset.UtcNow.ToString("O"));
        Audit(db,user,"RemoveTestReceipt","AccountTransaction",null,
            ids.Count==0?"One-time cleanup checked for AR#06878; no matching trial receipt was present.":
            $"One-time cleanup permanently removed trial receipt AR#06878, {ids.Count} receipt line(s), {reversals.Count} reversal(s), and linked journals.");
    }

    private static void RemoveReservedTrialReceipts06878To06882(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="release-ar06878-ar06881-ar06882-v2";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_transactions') WHERE name='receipt_group_id'")==0)
            db.Execute("ALTER TABLE account_transactions ADD COLUMN receipt_group_id TEXT");

        var initial=db.Query("""
            SELECT id,receipt_group_id FROM account_transactions
            WHERE REPLACE(UPPER(COALESCE(document_number,'')),'AR#','') IN ('06878','06881','06882')
              AND transaction_kind IN (1,2,3,5)
            """);
        var ids=initial.Select(x=>x["id"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var group in initial.Select(x=>x["receipt_group_id"]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            foreach(var row in db.Query("SELECT id FROM account_transactions WHERE receipt_group_id=?1",group))ids.Add(row["id"]!);

        var pending=ids.ToList();
        while(pending.Count>0)
        {
            var found=pending.SelectMany(id=>db.Query("SELECT id FROM account_transactions WHERE reverses_transaction_id=?1",id).Select(x=>x["id"]!))
                .Where(id=>!ids.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach(var id in found)ids.Add(id);
            pending=found;
        }

        foreach(var id in ids)
        {
            if(db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='advance_allocations'")>0)
                db.Execute("DELETE FROM advance_allocations WHERE payment_transaction_id=?1",id);
            foreach(var journal in db.Query("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id))
            {
                db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal["id"]!);
                db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal["id"]!);
            }
        }
        foreach(var id in ids.Where(id=>db.QueryInt64("SELECT reverses_transaction_id IS NOT NULL FROM account_transactions WHERE id=?1",id)==1))
            db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        foreach(var id in ids)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);

        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",migrationKey,DateTimeOffset.UtcNow.ToString("O"));
        Audit(db,user,"ReleaseReservedReceiptNumbers","AccountTransaction",null,
            $"One-time startup cleanup removed {ids.Count} transaction row(s), allocations, reversals, and linked journals for AR#06878, AR#06881, and AR#06882. The three numbers are released for new entries.");
    }

    private static void RemoveLegacyReversedReceipt06885(NativeSqliteDatabase db,AuthenticatedUser user)
    {
        const string migrationKey="release-legacy-reversed-ar06885-v1";
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key=?1)",migrationKey)==1)return;
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_transactions') WHERE name='receipt_group_id'")==0)
            db.Execute("ALTER TABLE account_transactions ADD COLUMN receipt_group_id TEXT");
        var initial=db.Query("SELECT id,receipt_group_id FROM account_transactions WHERE REPLACE(UPPER(COALESCE(document_number,'')),'AR#','')='06885'");
        var ids=initial.Select(x=>x["id"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var group in initial.Select(x=>x["receipt_group_id"]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct())
            foreach(var row in db.Query("SELECT id FROM account_transactions WHERE receipt_group_id=?1",group))ids.Add(row["id"]!);
        var pending=ids.ToList();
        while(pending.Count>0)
        {
            var found=pending.SelectMany(id=>db.Query("SELECT id FROM account_transactions WHERE reverses_transaction_id=?1",id).Select(x=>x["id"]!)).Where(id=>!ids.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach(var id in found)ids.Add(id);pending=found;
        }
        foreach(var id in ids)
        {
            if(db.QueryInt64("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='advance_allocations'")>0)db.Execute("DELETE FROM advance_allocations WHERE payment_transaction_id=?1",id);
            foreach(var journal in db.Query("SELECT id FROM journal_vouchers WHERE source_type='AccountTransaction' AND source_id=?1",id))
            {db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",journal["id"]!);db.Execute("DELETE FROM journal_vouchers WHERE id=?1",journal["id"]!);}
        }
        foreach(var id in ids.Where(id=>db.QueryInt64("SELECT reverses_transaction_id IS NOT NULL FROM account_transactions WHERE id=?1",id)==1))db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        foreach(var id in ids)db.Execute("DELETE FROM account_transactions WHERE id=?1",id);
        db.Execute("INSERT INTO application_migrations(migration_key,applied_utc) VALUES(?1,?2)",migrationKey,DateTimeOffset.UtcNow.ToString("O"));
        Audit(db,user,"ReleaseLegacyReceiptNumber","AccountTransaction",null,$"One-time startup cleanup removed {ids.Count} original/reversal transaction row(s) and linked journals for AR#06885. The number is released for reuse.");
    }

    private static NicheListItem MapNiche(IReadOnlyDictionary<string, string?> row,NativeSqliteDatabase db) => new(
        Guid.Parse(row["id"]!), row["niche_code"]!, row["block_code"]!, Int(row, "level"), Int(row, "position"),
        Int(row, "capacity"), Int(row, "interred_count"), (NicheStatus)Int(row, "status"), row["customer_name"],
        Int(row,"account_for_verification")==1,HasOutstandingDue(db,row["id"]!));

    private static bool HasOutstandingDue(NativeSqliteDatabase db,string nicheId)
    {var balances=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);foreach(var row in db.Query("SELECT t.account_code,t.transaction_kind,t.amount_cents FROM account_transactions t JOIN account_codes a ON a.code=t.account_code WHERE t.niche_id=?1 AND t.transaction_kind IN (0,1,2) AND NOT (a.account_type='Receivable' AND t.transaction_date<'2026-07-01') AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id) ORDER BY t.transaction_date,CASE WHEN t.transaction_kind=0 THEN 0 ELSE 1 END,t.created_utc,t.id",nicheId)){var code=row["account_code"]!;balances.TryGetValue(code,out var balance);var amount=long.Parse(row["amount_cents"]!,CultureInfo.InvariantCulture);balances[code]=Int(row,"transaction_kind")==0?balance+amount:Math.Max(0,balance-amount);}return balances.Values.Any(x=>x>0);}

    private static int Int(IReadOnlyDictionary<string, string?> row, string key) =>
        int.Parse(row[key] ?? "0", CultureInfo.InvariantCulture);
    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string LocationRemarks(string nicheCode,string? remarks)
    {
        var location=NicheCode.DescribeLocation(nicheCode,true);var text=remarks?.Trim();
        if(string.IsNullOrWhiteSpace(text))return location;
        var contract=text.IndexOf("; Contract amount:",StringComparison.OrdinalIgnoreCase);
        if(contract>=0)return location+text[contract..];
        if(text.StartsWith(location,StringComparison.OrdinalIgnoreCase))return text;
        return $"{location}; {text}";
    }
    private static string? Date(DateOnly? value) => value?.ToString("yyyy-MM-dd");
    private static DateOnly? ParseDate(string? value)=>DateOnly.TryParse(value,out var date)?date:null;
    private static string? Time(TimeOnly? value)=>value?.ToString("HH:mm",CultureInfo.InvariantCulture);
    private static TimeOnly? ParseTime(string? value)=>TimeOnly.TryParse(value,CultureInfo.InvariantCulture,out var time)?time:null;
    private static void RecalculateNicheStatus(NativeSqliteDatabase db,string nicheId)
    {
        var row=db.Query("SELECT capacity,status FROM niches WHERE id=?1",nicheId).Single();if((NicheStatus)Int(row,"status")==NicheStatus.NonAssignable)return;
        var completed=(int)db.QueryInt64("SELECT COUNT(*) FROM interments WHERE niche_id=?1 AND interment_date IS NOT NULL",nicheId);var pending=db.QueryInt64("SELECT COUNT(*) FROM interments WHERE niche_id=?1 AND scheduled_date IS NOT NULL AND interment_date IS NULL",nicheId)>0;var assigned=db.QueryInt64("SELECT COUNT(*) FROM niche_assignments WHERE niche_id=?1 AND ended_date IS NULL",nicheId)>0;
        var status=completed>=Int(row,"capacity")?NicheStatus.Full:pending?NicheStatus.IntermentScheduled:completed>0?NicheStatus.Occupied:assigned?NicheStatus.AcquiredVacant:NicheStatus.Available;db.Execute("UPDATE niches SET status=?1 WHERE id=?2",(int)status,nicheId);
    }
    private static Guid InstallationId()
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName));
        return new Guid(bytes.AsSpan(0, 16));
    }

    private static void SeedAccountCodes(NativeSqliteDatabase db)
    {
        var codes = new[]
        {
            ("1000","Cash-on-Hand","Cash","Asset","Asset","Debit"),("1010","Petty Cash","Cash","Asset","Asset","Debit"),("1020","Cash-in-Bank","Cash","Asset","Asset","Debit"),
            ("1100","Niche Acquisition Receivable","Receivables","Receivable","Asset","Debit"),("1200","Annual Maintenance Fee Receivable","Receivables","Receivable","Asset","Debit"),
            ("1300","Merchandise Inventory","Cost Recovery","CostRecoverable","Asset","Debit"),("1310","Lapida Cost Recoverable","Cost Recovery","CostRecoverable","Asset","Debit"),("1320","Engraving Cost Recoverable","Cost Recovery","CostRecoverable","Asset","Debit"),("1400","Machinery and Equipment","Property and Equipment","Asset","Asset","Debit"),
            ("2000","Accounts Payable","Liabilities","PayrollPayable","Liability","Credit"),("2100","Customer Advance Payments","Liabilities","CustomerAdvance","Liability","Credit"),("2200","Columbary Trust Fund","Trust Funds","TrustFund","Liability","Credit"),("2400","Inurnment Trust Fund","Trust Funds","TrustFund","Liability","Credit"),("2500","Annual Maintenance Trust Fund","Trust Funds","TrustFund","Liability","Credit"),
            ("3000","Accumulated Fund / Opening Net Assets","Fund Balance","Equity","Equity","Credit"),("3010","Prior-Period Adjustment - Accumulated Fund","Fund Balance","Equity","Equity","Credit"),("3990","Historical Unallocated Balance","Fund Balance","Equity","Equity","Credit"),
            ("4100","Niche Sale Income","Taxable Income","Donation","Revenue","Credit"),
            ("4200","Annual Maintenance Fee Income","Taxable Income","Donation","Revenue","Credit"),
            ("4900","Other Receipts and Donations","Taxable Income","Donation","Revenue","Credit"),
            ("5100","Office and Administrative Expense","Expenses","Expense","Expense","Debit"),
            ("5110","Salaries and Wages","Expenses","Expense","Expense","Debit"),("5120","Employee Benefits","Expenses","Expense","Expense","Debit"),("5200","Columbary Maintenance Expense","Expenses","Expense","Expense","Debit"),("5210","Telephone and Communications Expense","Expenses","Expense","Expense","Debit"),("5220","Office Supplies Expense","Expenses","Expense","Expense","Debit"),("5230","Transportation and Delivery Expense","Expenses","Expense","Expense","Debit"),("5240","Professional Fees","Expenses","Expense","Expense","Debit"),("5250","30% Due to RCBN","Expenses","Expense","Expense","Debit"),("5290","Miscellaneous Expense","Expenses","Expense","Expense","Debit"),("5295","Bank Charges Expense","Expenses","Expense","Expense","Debit")
        };
        foreach (var x in codes)
            db.Execute("INSERT OR IGNORE INTO account_codes(code,name,category,account_type,account_class,normal_balance,is_cash_account,is_active) VALUES(?1,?2,?3,?4,?5,?6,0,1)",
                x.Item1,x.Item2,x.Item3,x.Item4,x.Item5,x.Item6);
    }

    private static Dictionary<string,(object? Before,object? After)> DescribeChanges(
        IReadOnlyDictionary<string,object?> before,IReadOnlyDictionary<string,object?> after)
    {
        var result=new Dictionary<string,(object?,object?)>();
        foreach(var field in after.Keys)
        {
            before.TryGetValue(field,out var oldValue);var newValue=after[field];
            if(!string.Equals(oldValue?.ToString()?.Trim(),newValue?.ToString()?.Trim(),StringComparison.Ordinal))
                result[field]=(oldValue,newValue);
        }
        return result;
    }
    private static string Display(object? value)=>string.IsNullOrWhiteSpace(value?.ToString())?"(blank)":value.ToString()!;

    private static void Audit(NativeSqliteDatabase db, AuthenticatedUser user, string action,
        string entityType, Guid? entityId, string reason,
        IReadOnlyDictionary<string,(object? Before,object? After)>? changes=null)
    {
        var changeId = Guid.NewGuid();
        var installationId = InstallationId();
        var now = DateTimeOffset.UtcNow.ToString("O");
        db.Execute("UPDATE installations SET last_change_sequence=last_change_sequence+1 WHERE id=?1", installationId.ToString());
        var sequence = db.QueryInt64("SELECT last_change_sequence FROM installations WHERE id=?1", installationId.ToString());
        var payload = JsonSerializer.Serialize(new { action, entityType, entityId, reason,
            changes=changes?.ToDictionary(x=>x.Key,x=>new{before=x.Value.Before,after=x.Value.After}) });
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)));
        db.Execute("INSERT INTO audit_events(id,user_id,installation_id,action,entity_type,entity_id,reason,occurred_utc,change_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9)",
            Guid.NewGuid().ToString(), user.UserId.ToString(), installationId.ToString(), action, entityType,
            entityId?.ToString(), reason, now, changeId.ToString());
        db.Execute("INSERT INTO change_log(change_id,organization_id,database_lineage_id,origin_installation_id,sequence_number,entity_type,entity_id,operation,payload_json,payload_sha256,occurred_utc) VALUES(?1,?2,?3,?4,?5,?6,?7,'Insert',?8,?9,?10)",
            changeId.ToString(), OrganizationId.ToString(), LineageId.ToString(), installationId.ToString(), sequence,
            entityType, entityId?.ToString() ?? changeId.ToString(), payload, hash, now);
    }
}
