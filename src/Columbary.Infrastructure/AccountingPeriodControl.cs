using Columbary.Application;using Columbary.Domain;
namespace Columbary.Infrastructure;
internal static class AccountingPeriodControl
{
 public static void Ensure(NativeSqliteDatabase db)
 {
  db.Execute("CREATE TABLE IF NOT EXISTS accounting_period_lock(id INTEGER PRIMARY KEY CHECK(id=1),locked_through TEXT,reason TEXT,changed_utc TEXT,changed_by_user_id TEXT REFERENCES users(id))");
  foreach(var x in new[]{("account_transactions","transaction_date"),("deposits","deposit_date"),("cash_check_vouchers","voucher_date"),("journal_vouchers","voucher_date")})
  {
   db.Execute($"CREATE TRIGGER IF NOT EXISTS lock_{x.Item1}_insert BEFORE INSERT ON {x.Item1} WHEN NEW.{x.Item2}<=COALESCE((SELECT locked_through FROM accounting_period_lock WHERE id=1),'0000-00-00') BEGIN SELECT RAISE(ABORT,'Accounting period is locked; post an adjustment in an open period.'); END");
   db.Execute($"CREATE TRIGGER IF NOT EXISTS lock_{x.Item1}_update BEFORE UPDATE ON {x.Item1} WHEN OLD.{x.Item2}<=COALESCE((SELECT locked_through FROM accounting_period_lock WHERE id=1),'0000-00-00') OR NEW.{x.Item2}<=COALESCE((SELECT locked_through FROM accounting_period_lock WHERE id=1),'0000-00-00') BEGIN SELECT RAISE(ABORT,'Accounting period is locked; post an adjustment in an open period.'); END");
   db.Execute($"CREATE TRIGGER IF NOT EXISTS lock_{x.Item1}_delete BEFORE DELETE ON {x.Item1} WHEN OLD.{x.Item2}<=COALESCE((SELECT locked_through FROM accounting_period_lock WHERE id=1),'0000-00-00') BEGIN SELECT RAISE(ABORT,'Accounting period is locked; deletion is prohibited.'); END");
  }
  foreach(var action in new[]{"INSERT","UPDATE","DELETE"}){var oldOrNew=action=="INSERT"?"NEW":"OLD";db.Execute($"CREATE TRIGGER IF NOT EXISTS lock_journal_lines_{action.ToLowerInvariant()} BEFORE {action} ON journal_voucher_lines WHEN (SELECT voucher_date FROM journal_vouchers WHERE id={oldOrNew}.journal_voucher_id)<=COALESCE((SELECT locked_through FROM accounting_period_lock WHERE id=1),'0000-00-00') BEGIN SELECT RAISE(ABORT,'Accounting period is locked; journal lines cannot be changed.'); END");}
 }
 public static void RequireOpen(NativeSqliteDatabase db,DateOnly date,string operation){Ensure(db);var locked=db.QueryText("SELECT locked_through FROM accounting_period_lock WHERE id=1");if(DateOnly.TryParse(locked,out var through)&&date<=through)throw new InvalidOperationException($"{operation} cannot use {date:MMMM d, yyyy}. Accounting records are locked through {through:MMMM d, yyyy}. Post an adjusting journal entry in an open period.");}
 public static void RequireAdmin(AuthenticatedUser user){if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may lock or unlock accounting periods.");}
}
