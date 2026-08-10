using Columbary.Application;using Columbary.Domain;
namespace Columbary.Infrastructure;

public sealed class AuditTrailService(string databasePath):IAuditTrailService
{
    public Task<IReadOnlyList<AuditTrailItem>> SearchAsync(DateOnly beginning,DateOnly ending,string? keyword,AuthenticatedUser actor,CancellationToken cancellationToken=default)=>
        SearchAsync(new AuditSearchFilter(beginning,ending,null,null,null,null,null,keyword),actor,cancellationToken);

    public Task<IReadOnlyList<AuditTrailItem>> SearchAsync(AuditSearchFilter filter,AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(actor.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may view the audit trail.");
        if(filter.Ending<filter.Beginning)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        using var db=NativeSqliteDatabase.Open(databasePath);var term=$"%{(filter.Keyword??string.Empty).Trim()}%";var id=$"%{(filter.Identifier??string.Empty).Trim()}%";
        var rows=db.Query("""
            SELECT e.id,e.occurred_utc,u.display_name,u.role,e.action,e.entity_type,e.entity_id,e.reason,c.payload_json
            FROM audit_events e JOIN users u ON u.id=e.user_id LEFT JOIN change_log c ON c.change_id=e.change_id
            WHERE e.occurred_utc>=?1 AND e.occurred_utc<?2 AND
              (?3='%%' OR u.display_name LIKE ?3 OR COALESCE(u.username,'') LIKE ?3 OR e.action LIKE ?3 OR
               e.entity_type LIKE ?3 OR COALESCE(e.entity_id,'') LIKE ?3 OR COALESCE(e.reason,'') LIKE ?3 OR COALESCE(c.payload_json,'') LIKE ?3) AND
              (?4='' OR u.display_name=?4) AND (?5='' OR CASE u.role WHEN 1 THEN 'Administrator' ELSE 'Secretary' END=?5) AND
              (?6='' OR e.action=?6) AND (?7='' OR e.entity_type=?7) AND (?8='%%' OR COALESCE(e.entity_id,'') LIKE ?8 OR COALESCE(e.reason,'') LIKE ?8)
            ORDER BY e.occurred_utc DESC LIMIT 5000
            """,filter.Beginning.ToString("yyyy-MM-dd"),filter.Ending.AddDays(1).ToString("yyyy-MM-dd"),term,
            filter.User??"",filter.Role??"",filter.Action??"",filter.EntityType??"",id);
        return Task.FromResult<IReadOnlyList<AuditTrailItem>>(rows.Select(x=>new AuditTrailItem(Guid.Parse(x["id"]!),DateTimeOffset.Parse(x["occurred_utc"]!),x["display_name"]!,x["role"]=="1"?"Administrator":"Secretary",x["action"]!,x["entity_type"]!,x["entity_id"],x["reason"],x["payload_json"])).ToList());
    }

    public Task<AuditFilterOptions> GetFilterOptionsAsync(AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        RequireAdmin(actor);cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        List<string> Values(string sql)=>db.Query(sql).Select(x=>x.Values.FirstOrDefault()).Where(x=>!string.IsNullOrWhiteSpace(x)).Cast<string>().ToList();
        return Task.FromResult(new AuditFilterOptions(Values("SELECT DISTINCT u.display_name value FROM audit_events e JOIN users u ON u.id=e.user_id ORDER BY value"),
            ["Administrator","Secretary"],Values("SELECT DISTINCT action value FROM audit_events ORDER BY value"),
            Values("SELECT DISTINCT entity_type value FROM audit_events ORDER BY value")));
    }

    public Task<IReadOnlyList<AuditConnectedRecord>> GetConnectedRecordsAsync(AuditTrailItem item,AuthenticatedUser actor,CancellationToken cancellationToken=default)
    {
        RequireAdmin(actor);cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);
        var id=item.EntityId??"";var rows=new List<AuditConnectedRecord>();
        void Add(string type,string identifier,string? date,string? description,string? amount,string? status)=>
            rows.Add(new(type,identifier,date??"—",description??"—",amount??"—",status??"—"));
        if(item.EntityType=="AccountTransaction")
        {
            var seed=db.Query("SELECT receipt_number FROM account_transactions WHERE id=?1",id).SingleOrDefault();var receipt=seed?["receipt_number"];
            foreach(var x in db.Query("SELECT t.id,t.transaction_date,t.receipt_number,t.description,t.amount_cents,t.status,a.code,a.name,n.niche_code,c.full_name FROM account_transactions t JOIN account_codes a ON a.code=t.account_code JOIN niches n ON n.id=t.niche_id LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL LEFT JOIN customers c ON c.id=na.customer_id WHERE t.id=?1 OR (?2<>'' AND t.receipt_number=?2) ORDER BY t.transaction_date,t.created_utc",id,receipt??""))
                Add("Receipt / Account Transaction",x["receipt_number"]??x["id"]!,x["transaction_date"],$"{x["full_name"]} • {x["niche_code"]} • {x["code"]} {x["name"]} • {x["description"]}",Money(x["amount_cents"]),x["status"]);
        }
        else if(item.EntityType=="CashCheckVoucher")foreach(var x in db.Query("SELECT document_number,voucher_date,payee,particulars,amount_cents,status FROM cash_check_vouchers WHERE id=?1",id))Add("Check Voucher",x["document_number"]!,x["voucher_date"],$"{x["payee"]} • {x["particulars"]}",Money(x["amount_cents"]),x["status"]);
        else if(item.EntityType=="DepositVoucher")foreach(var x in db.Query("SELECT document_number,deposit_date,destination,remarks,amount_cents FROM deposits WHERE id=?1",id))Add("Deposit Voucher",x["document_number"]!,x["deposit_date"],$"{x["destination"]} • {x["remarks"]}",Money(x["amount_cents"]),"Recorded");
        else if(item.EntityType=="PettyCashVoucher")foreach(var x in db.Query("SELECT document_number,voucher_date,payee,particulars,amount_cents,replenishment_check_voucher FROM petty_cash_vouchers WHERE id=?1",id))Add("Petty Cash Voucher",x["document_number"]!,x["voucher_date"],$"{x["payee"]} • {x["particulars"]}",Money(x["amount_cents"]),x["replenishment_check_voucher"] is null?"Unreplenished":$"Replenished by {x["replenishment_check_voucher"]}");
        else if(item.EntityType=="JournalVoucher")foreach(var x in db.Query("SELECT document_number,voucher_date,reference,explanation,status FROM journal_vouchers WHERE id=?1",id))Add("Journal Voucher",x["document_number"]!,x["voucher_date"],$"{x["reference"]} • {x["explanation"]}","See journal lines",x["status"]);
        else if(item.EntityType=="Invoice")foreach(var x in db.Query("SELECT invoice_number,invoice_date,due_date,status FROM invoices WHERE id=?1",id))Add("Invoice",x["invoice_number"]!,x["invoice_date"],$"Due {x["due_date"]}","See invoice lines",x["status"]);
        else if(item.EntityType=="Customer")foreach(var x in db.Query("SELECT c.id,c.full_name,c.contact_number,c.email,c.address,n.niche_code FROM customers c LEFT JOIN niche_assignments na ON na.customer_id=c.id AND na.ended_date IS NULL LEFT JOIN niches n ON n.id=na.niche_id WHERE c.id=?1",id))Add("Donor Profile",x["niche_code"]??x["id"]!,"—",$"{x["full_name"]} • Contact: {x["contact_number"]??"—"} • Email: {x["email"]??"—"} • Address: {x["address"]??"—"}","—","Active");
        else if(item.EntityType=="Niche")foreach(var x in db.Query("SELECT niche_code,block_code,status FROM niches WHERE id=?1 OR niche_code=?1",id))Add("Niche",x["niche_code"]!,"—",$"Block {x["block_code"]}","—",x["status"]);
        else if(item.EntityType=="InventoryMovement")foreach(var x in db.Query("SELECT id,movement_date,movement_type,quantity,unit_cost_cents,reference FROM inventory_movements WHERE id=?1",id))Add("Inventory Movement",x["id"]!,x["movement_date"],$"{x["movement_type"]} • {x["quantity"]} item(s) • {x["reference"]}",Money(x["unit_cost_cents"]),"Recorded");
        else if(item.EntityType=="SupplierService")foreach(var x in db.Query("SELECT id,name,goods_or_services,is_active FROM suppliers_services WHERE id=?1",id))Add("Supplier / Service",x["id"]!,"—",$"{x["name"]} • {x["goods_or_services"]}","—",x["is_active"]=="1"?"Active":"Inactive");
        return Task.FromResult<IReadOnlyList<AuditConnectedRecord>>(rows);
    }
    private static string Money(string? cents)=>decimal.TryParse(cents,out var value)?$"₱{value/100m:N2}":"—";
    private static void RequireAdmin(AuthenticatedUser actor){if(actor.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may view the audit log.");}
}
