using System.Security.Cryptography;using System.Text;using System.Text.Json;using Columbary.Application;
namespace Columbary.Infrastructure;
internal static class AuditLog
{
 public static void Record(NativeSqliteDatabase db,AuthenticatedUser user,string action,string entityType,string? entityId,string details,string operation="Update",
  IReadOnlyDictionary<string,(object? Before,object? After)>? changes=null)
 {
  var install=db.Query("SELECT id,organization_id,database_lineage_id,last_change_sequence FROM installations WHERE state=1 ORDER BY created_utc LIMIT 1").SingleOrDefault();if(install is null)return;
  var sequence=long.Parse(install["last_change_sequence"]!)+1;var changeId=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");var identity=entityId??changeId.ToString();var payload=JsonSerializer.Serialize(new{action,entityType,entityId,details,changes=changes?.ToDictionary(x=>x.Key,x=>new{before=x.Value.Before,after=x.Value.After})});var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
  db.Execute("UPDATE installations SET last_change_sequence=?1 WHERE id=?2",sequence,install["id"]!);
  db.Execute("INSERT INTO change_log(change_id,organization_id,database_lineage_id,origin_installation_id,sequence_number,entity_type,entity_id,operation,payload_json,payload_sha256,occurred_utc) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,?10,?11)",changeId.ToString(),install["organization_id"]!,install["database_lineage_id"]!,install["id"]!,sequence,entityType,identity,operation,payload,hash,now);
  db.Execute("INSERT INTO audit_events(id,user_id,installation_id,action,entity_type,entity_id,reason,occurred_utc,change_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9)",Guid.NewGuid().ToString(),user.UserId.ToString(),install["id"]!,action,entityType,entityId,details,now,changeId.ToString());
 }

 public static void RecordChanges(NativeSqliteDatabase db,AuthenticatedUser user,string action,string entityType,string? entityId,
  IReadOnlyDictionary<string,object?> before,IReadOnlyDictionary<string,object?> after)
 {
  var changes=new Dictionary<string,(object? Before,object? After)>();
  foreach(var field in after.Keys){before.TryGetValue(field,out var oldValue);var newValue=after[field];if(!string.Equals(oldValue?.ToString()?.Trim(),newValue?.ToString()?.Trim(),StringComparison.Ordinal))changes[field]=(oldValue,newValue);}
  if(changes.Count==0)return;
  static string Show(object? value)=>string.IsNullOrWhiteSpace(value?.ToString())?"(blank)":value.ToString()!;
  var details=string.Join("; ",changes.Select(x=>$"{x.Key}: {Show(x.Value.Before)} → {Show(x.Value.After)}"));
  Record(db,user,action,entityType,entityId,details,"Update",changes);
 }
}
