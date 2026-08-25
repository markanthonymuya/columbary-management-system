using System.Reflection;

namespace Columbary.Infrastructure;

public sealed class DatabaseInitializer(string databasePath)
{
    public string DatabasePath => databasePath;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(x => x.EndsWith("schema.sql", StringComparison.Ordinal));
        await using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Embedded database schema was not found.");
        using var reader = new StreamReader(stream);
        var sql = await reader.ReadToEndAsync(cancellationToken);

        using var database = NativeSqliteDatabase.Open(databasePath);
        database.Execute(sql);
        database.Execute("CREATE TABLE IF NOT EXISTS petty_cash_vouchers(id TEXT PRIMARY KEY,document_number TEXT NOT NULL UNIQUE,voucher_date TEXT NOT NULL,payee TEXT NOT NULL,account_code TEXT NOT NULL,particulars TEXT NOT NULL,amount_cents INTEGER NOT NULL,created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL,FOREIGN KEY(account_code) REFERENCES account_codes(code),FOREIGN KEY(created_by_user_id) REFERENCES users(id))");
        EnsureCashCheckVoucherAccountingFields(database);
        EnsureDocumentCancellationFields(database, "deposits", "Posted");
        EnsureDocumentCancellationFields(database, "cash_check_vouchers", "Prepared");
        EnsureDocumentCancellationFields(database, "petty_cash_vouchers", "Posted");
    }

    private static void EnsureCashCheckVoucherAccountingFields(NativeSqliteDatabase database)
    {
        if (database.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='cash_check_vouchers')") == 0) return;

        Add("deduction_account_code", "TEXT");
        Add("deduction_amount_cents", "INTEGER NOT NULL DEFAULT 0");
        Add("sss_deduction_cents", "INTEGER NOT NULL DEFAULT 0");
        Add("philhealth_deduction_cents", "INTEGER NOT NULL DEFAULT 0");
        Add("pagibig_deduction_cents", "INTEGER NOT NULL DEFAULT 0");
        Add("other_payable_deduction_cents", "INTEGER NOT NULL DEFAULT 0");

        void Add(string name, string type)
        {
            if (database.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('cash_check_vouchers') WHERE name='{name}'") == 0)
                database.Execute($"ALTER TABLE cash_check_vouchers ADD COLUMN {name} {type}");
        }
    }

    private static void EnsureDocumentCancellationFields(NativeSqliteDatabase database, string table, string initialStatus)
    {
        if (database.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name=?1)", table) == 0) return;
        Add("status", $"TEXT NOT NULL DEFAULT '{initialStatus}'");
        Add("cancellation_reason", "TEXT");
        Add("cancelled_utc", "TEXT");
        Add("cancelled_by_user_id", "TEXT");

        void Add(string name, string type)
        {
            if (database.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name='{name}'") == 0)
                database.Execute($"ALTER TABLE {table} ADD COLUMN {name} {type}");
        }
    }
}
