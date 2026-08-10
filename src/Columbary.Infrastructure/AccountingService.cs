using System.Globalization;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class AccountingService(string databasePath):IAccountingService
{
    public Task EnsureReadyAsync(CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.Ensure(db);
        AddColumn(db,"source_type","TEXT");AddColumn(db,"source_id","TEXT");
        if(db.QueryInt64("SELECT COUNT(*) FROM pragma_table_info('account_codes') WHERE name='description'")==0)db.Execute("ALTER TABLE account_codes ADD COLUMN description TEXT");
        db.Execute("CREATE TABLE IF NOT EXISTS application_migrations(migration_key TEXT PRIMARY KEY,applied_utc TEXT NOT NULL)");
        var finalChartReady=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM application_migrations WHERE migration_key='final-chart-v1')")==1;
        db.Execute("CREATE TABLE IF NOT EXISTS inventory_movements(id TEXT PRIMARY KEY,movement_date TEXT NOT NULL,movement_type TEXT NOT NULL CHECK(movement_type IN ('Stock In','Sale')),quantity INTEGER NOT NULL CHECK(quantity>0),unit_cost_cents INTEGER NOT NULL CHECK(unit_cost_cents>=0),reference TEXT,posted_journal_id TEXT REFERENCES journal_vouchers(id),created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id))");
        db.Execute("CREATE TABLE IF NOT EXISTS bank_reconciliations(id TEXT PRIMARY KEY,statement_date TEXT NOT NULL UNIQUE,bank_statement_balance_cents INTEGER NOT NULL,deposits_in_transit_cents INTEGER NOT NULL,outstanding_checks_cents INTEGER NOT NULL,bank_charges_cents INTEGER NOT NULL,interest_income_cents INTEGER NOT NULL,other_bank_adjustment_cents INTEGER NOT NULL,other_book_adjustment_cents INTEGER NOT NULL,notes TEXT,book_balance_cents INTEGER NOT NULL,created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id),updated_utc TEXT NOT NULL,updated_by_user_id TEXT NOT NULL REFERENCES users(id))");
        db.Execute("CREATE TABLE IF NOT EXISTS suppliers_services(id TEXT PRIMARY KEY,name TEXT NOT NULL,goods_or_services TEXT,contact_person TEXT,phone TEXT,email TEXT,address TEXT,tax_reference TEXT,payment_terms TEXT,remarks TEXT,is_active INTEGER NOT NULL DEFAULT 1,created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id),updated_utc TEXT NOT NULL,updated_by_user_id TEXT NOT NULL REFERENCES users(id))");
        db.Execute("CREATE UNIQUE INDEX IF NOT EXISTS ux_journal_source ON journal_vouchers(source_type,source_id) WHERE source_type IS NOT NULL AND source_id IS NOT NULL");
        if(!finalChartReady)
        {
        var accounts=new[]{
            new AccountingAccount("1000","Cash on Hand","Cash","Asset","Debit",true,true),
            new AccountingAccount("1010","Undeposited Collections","Cash","Asset","Debit",true,true),
            new AccountingAccount("1020","Cash in Bank","Bank","Asset","Debit",true,true),
            new AccountingAccount("1600","Merchandise Inventory - Columbary Items","Inventory","Asset","Debit",false,true),
            new AccountingAccount("1610","Interment Service Cost Recoverable","Columbary Cost Recovery","Asset","Debit",false,true),
            new AccountingAccount("1620","Lapida Replacement Cost Recoverable","Columbary Cost Recovery","Asset","Debit",false,true),
            new AccountingAccount("1630","Additional Engraving Cost Recoverable","Columbary Cost Recovery","Asset","Debit",false,true),
            new AccountingAccount("1640","Other Columbary Service Cost Recoverable","Columbary Cost Recovery","Asset","Debit",false,true),
            new AccountingAccount("1700","Machinery and Equipment","Property and Equipment","Asset","Debit",false,true),
            new AccountingAccount("2000","Accounts Payable","Current Liabilities","Liability","Credit",false,true),
            new AccountingAccount("2100","Accrued Expenses","Current Liabilities","Liability","Credit",false,true),
            new AccountingAccount("2200","Columbary Trust Fund Payable","Columbary Trust Fund","Liability","Credit",false,true),
            new AccountingAccount("2300","Customer Advances","Current Liabilities","Liability","Credit",false,true),
            new AccountingAccount("2500","Annual Maintenance Trust Fund","Annual Maintenance Trust Fund","Liability","Credit",false,true),
            new AccountingAccount("3000","Accumulated Fund / Opening Net Assets","Fund Balance","Equity","Credit",false,true),
            new AccountingAccount("3010","Prior-Period Adjustment - Accumulated Fund","Fund Balance","Equity","Credit",false,true),
            new AccountingAccount("3990","Historical Unallocated Balance","Opening Balance Reconciliation","Equity","Credit",false,true),
            new AccountingAccount("4100","Niche Sale Income","Taxable Income","Revenue","Credit",false,true),
            new AccountingAccount("4200","Annual Maintenance Fee Income","Taxable Income","Revenue","Credit",false,true),
            new AccountingAccount("4900","Other Receipts Income","Taxable Income","Revenue","Credit",false,true),
            new AccountingAccount("4300","Interest Income","Non-operating Income","Revenue","Credit",false,true),
            new AccountingAccount("5295","Bank Charges Expense","Banking Expenses","Expense","Debit",false,true),
            new AccountingAccount("5296","30% Income Tax to RCBN","RCBN Remittance","Expense","Debit",false,true),
            new AccountingAccount("5400","Cost of Columbary Items Sold","Cost of Sales","Expense","Debit",false,true)};
        foreach(var a in accounts)db.Execute("INSERT OR IGNORE INTO account_codes(code,name,category,account_type,account_class,normal_balance,is_cash_account,is_active) VALUES(?1,?2,?3,?4,?5,?6,?7,1)",a.Code,a.Name,a.Category,a.AccountClass,a.AccountClass,a.NormalBalance,a.IsCashAccount?1:0);
        ConsolidateAccountCodes(db);
        db.Execute("UPDATE account_codes SET name='Accumulated Fund / Opening Net Assets',category='Fund Balance',account_type='Equity',account_class='Equity',normal_balance='Credit' WHERE code='3000'");
        db.Execute("UPDATE account_codes SET name='Niche Sale Income',category='Taxable Income',account_type='Donation',account_class='Revenue',normal_balance='Credit',is_active=1 WHERE code='4100'");
        db.Execute("UPDATE account_codes SET name='Annual Maintenance Fee Income (Historical)',category='Historical Income',account_type='Donation',account_class='Revenue',normal_balance='Credit',is_active=0 WHERE code='4200'");
        db.Execute("UPDATE account_codes SET name='Other Receipts Income',category='Taxable Income',account_type='Donation',account_class='Revenue',normal_balance='Credit',is_active=1 WHERE code='4900'");
        db.Execute("UPDATE account_codes SET name='Merchandise Inventory - Columbary Items',category='Inventory',account_type='CostRecoverable',account_class='Asset',normal_balance='Debit',is_active=1 WHERE code='1600'");
        foreach(var code in new[]{"1610","1620","1630","1640"})db.Execute("UPDATE account_codes SET account_type='CostRecoverable',account_class='Asset',normal_balance='Debit',is_active=1 WHERE code=?1",code);
        db.Execute("UPDATE account_codes SET name='Columbary Trust Fund Payable',category='Columbary Trust Fund',account_type='TrustFund',account_class='Liability',normal_balance='Credit',is_active=1 WHERE code='2200'");
        db.Execute("UPDATE account_codes SET name='Customer Advances',category='Current Liabilities',account_type='CustomerAdvance',account_class='Liability',normal_balance='Credit',is_active=1 WHERE code='2300'");
        db.Execute("UPDATE account_codes SET name='Annual Maintenance Trust Fund',category='Annual Maintenance Trust Fund',account_type='TrustFund',account_class='Liability',normal_balance='Credit',is_active=1 WHERE code='2500'");
        db.Execute("UPDATE account_codes SET account_type='Donation' WHERE code LIKE '4%' AND account_class='Revenue'");
        db.Execute("UPDATE account_codes SET name='Niche Acquisition Receivable' WHERE code='1100'");
        db.Execute("UPDATE account_codes SET name='Annual Maintenance Fee Receivable' WHERE code='1200'");
        db.Execute("UPDATE account_codes SET name='Lapida Replacement Receivable',category='Lapida Replacement' WHERE code='1210'");
        db.Execute("UPDATE account_codes SET name='Additional Engraving Receivable',category='Additional Engraving' WHERE code='1220'");
        db.Execute("UPDATE account_codes SET name='Interment Fee Receivable' WHERE code='1300'");
        db.Execute("UPDATE account_codes SET name='Candle and Flower Holder Receivable' WHERE code='1400'");
        db.Execute("UPDATE account_codes SET name='Lapida Replacement Income' WHERE code='4230'");
        db.Execute("UPDATE account_codes SET name='Merchandise Inventory - Columbary Items',category='Inventory',account_type='CostRecoverable',account_class='Asset',normal_balance='Debit' WHERE code='1600'");
        db.Execute("UPDATE account_codes SET name='Machinery and Equipment',category='Property and Equipment',account_type='Expense',account_class='Asset',normal_balance='Debit' WHERE code='1700'");
        db.Execute("UPDATE account_codes SET name='Cost of Columbary Items Sold',category='Cost of Sales',account_type='Expense',account_class='Expense',normal_balance='Debit' WHERE code='5400'");
        RestructureFinalChart(db);
        }
        db.Execute("INSERT INTO account_codes(code,name,category,account_type,account_class,normal_balance,is_cash_account,is_active,description) VALUES('2500','Annual Maintenance Trust Fund','Annual Maintenance Trust Fund','TrustFund','Liability','Credit',0,1,'Annual maintenance payments held as a dedicated trust fund; receipt descriptions must include the coverage year.') ON CONFLICT(code) DO UPDATE SET name=excluded.name,category=excluded.category,account_type=excluded.account_type,account_class=excluded.account_class,normal_balance=excluded.normal_balance,is_active=1");
        db.Execute("UPDATE account_codes SET name='Annual Maintenance Fee Income (Historical)',category='Historical Income',is_active=0 WHERE code='4200'");
        BackfillSourceEntries(db);
        NormalizeReceiptCashEntries(db);
        ApplyAccountDescriptions(db);
        RepairPettyCashCodes(db);
        return Task.CompletedTask;
    }

    private static void RestructureFinalChart(NativeSqliteDatabase db)
    {
        var accounts=new[]{
            ("1000","Cash-on-Hand","Cash","Asset","Asset","Debit"),("1010","Petty Cash","Cash","Asset","Asset","Debit"),("1020","Cash-in-Bank","Cash","Asset","Asset","Debit"),
            ("1100","Niche Acquisition Receivable","Receivables","Receivable","Asset","Debit"),("1200","Annual Maintenance Fee Receivable","Receivables","Receivable","Asset","Debit"),
            ("1300","Merchandise Inventory","Cost Recovery","CostRecoverable","Asset","Debit"),("1310","Lapida Cost Recoverable","Cost Recovery","CostRecoverable","Asset","Debit"),("1320","Engraving Cost Recoverable","Cost Recovery","CostRecoverable","Asset","Debit"),("1400","Machinery and Equipment","Property and Equipment","Asset","Asset","Debit"),
            ("2000","Accounts Payable","Liabilities","PayrollPayable","Liability","Credit"),("2100","Customer Advance Payments","Liabilities","CustomerAdvance","Liability","Credit"),("2200","Columbary Trust Fund","Trust Funds","TrustFund","Liability","Credit"),("2400","Inurnment Trust Fund","Trust Funds","TrustFund","Liability","Credit"),("2500","Annual Maintenance Trust Fund","Trust Funds","TrustFund","Liability","Credit"),
            ("3000","Accumulated Fund / Opening Net Assets","Fund Balance","Equity","Equity","Credit"),("3010","Prior-Period Adjustment - Accumulated Fund","Fund Balance","Equity","Equity","Credit"),("3990","Historical Unallocated Balance","Fund Balance","Equity","Equity","Credit"),
            ("4100","Niche Sale Income","Taxable Income","Donation","Revenue","Credit"),("4200","Annual Maintenance Fee Income","Taxable Income","Donation","Revenue","Credit"),("4900","Other Receipts and Donations","Taxable Income","Donation","Revenue","Credit"),
            ("5100","Office and Administrative Expense","Expenses","Expense","Expense","Debit"),("5110","Salaries and Wages","Expenses","Expense","Expense","Debit"),("5120","Employee Benefits","Expenses","Expense","Expense","Debit"),("5200","Columbary Maintenance Expense","Expenses","Expense","Expense","Debit"),("5210","Telephone and Communications Expense","Expenses","Expense","Expense","Debit"),("5220","Office Supplies Expense","Expenses","Expense","Expense","Debit"),("5230","Transportation and Delivery Expense","Expenses","Expense","Expense","Debit"),("5240","Professional Fees","Expenses","Expense","Expense","Debit"),("5250","30% Due to RCBN","Expenses","Expense","Expense","Debit"),("5290","Miscellaneous Expense","Expenses","Expense","Expense","Debit"),("5295","Bank Charges Expense","Expenses","Expense","Expense","Debit")};
        foreach(var a in accounts)db.Execute("INSERT INTO account_codes(code,name,category,account_type,account_class,normal_balance,is_cash_account,is_active) VALUES(?1,?2,?3,?4,?5,?6,?7,1) ON CONFLICT(code) DO NOTHING",a.Item1,a.Item2,a.Item3,a.Item4,a.Item5,a.Item6,a.Item1 is "1000" or "1010" or "1020"?1:0);
        db.Execute("DROP TRIGGER IF EXISTS lock_account_transactions_update");db.Execute("DROP TRIGGER IF EXISTS lock_journal_lines_update");db.Execute("DROP TRIGGER IF EXISTS lock_cash_check_vouchers_update");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            db.Execute("DROP TABLE IF EXISTS temp.coa_map");db.Execute("CREATE TEMP TABLE coa_map(old_code TEXT PRIMARY KEY,new_code TEXT NOT NULL)");
            foreach(var x in new[]{("1210","1310"),("1220","1320"),("1300","2400"),("1400","1300"),("1500","2000"),("1600","1300"),("1610","2400"),("1620","1310"),("1630","1320"),("1640","1300"),("1700","1400"),("2100","2000"),("2110","2000"),("2120","2000"),("2130","2000"),("2190","2000"),("2300","2100"),("4190","4900"),("4210","4200"),("4220","4900"),("4230","4900"),("4240","4900"),("4250","4900"),("4290","4900"),("4300","4900"),("5210","5290"),("5220","5290"),("5230","5210"),("5240","5200"),("5250","5220"),("5260","5230"),("5270","5240"),("5280","5290"),("5296","5250"),("5400","5290")})db.Execute("INSERT OR REPLACE INTO coa_map(old_code,new_code) VALUES(?1,?2)",x.Item1,x.Item2);
            var allowed=accounts.Select(x=>x.Item1).ToHashSet();foreach(var code in allowed)if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM coa_map WHERE old_code=?1)",code)==0)db.Execute("INSERT INTO coa_map(old_code,new_code) VALUES(?1,?1)",code);
            db.Execute("UPDATE account_transactions SET account_code=(SELECT new_code FROM coa_map WHERE old_code=account_code) WHERE account_code IN(SELECT old_code FROM coa_map)");
            db.Execute("UPDATE journal_voucher_lines SET account_code=(SELECT new_code FROM coa_map WHERE old_code=account_code) WHERE account_code IN(SELECT old_code FROM coa_map)");
            if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='invoice_lines')")==1)db.Execute("UPDATE invoice_lines SET account_code=(SELECT new_code FROM coa_map WHERE old_code=account_code) WHERE account_code IN(SELECT old_code FROM coa_map)");
            db.Execute("UPDATE cash_check_vouchers SET account_code=(SELECT new_code FROM coa_map WHERE old_code=account_code) WHERE account_code IN(SELECT old_code FROM coa_map)");
            db.Execute("UPDATE cash_check_vouchers SET deduction_account_code=(SELECT new_code FROM coa_map WHERE old_code=deduction_account_code) WHERE deduction_account_code IN(SELECT old_code FROM coa_map)");
            db.Execute($"DELETE FROM account_codes WHERE code IN(SELECT old_code FROM coa_map WHERE old_code<>new_code) AND code NOT IN ({string.Join(",",allowed.Select((_,i)=>$"?{i+1}"))})",allowed.Cast<object?>().ToArray());
            foreach(var a in accounts)db.Execute("UPDATE account_codes SET name=?2,category=?3,account_type=?4,account_class=?5,normal_balance=?6,is_cash_account=?7,is_active=1 WHERE code=?1",a.Item1,a.Item2,a.Item3,a.Item4,a.Item5,a.Item6,a.Item1 is "1000" or "1010" or "1020"?1:0);
            db.Execute("INSERT OR IGNORE INTO application_migrations(migration_key,applied_utc) VALUES('final-chart-v1',CURRENT_TIMESTAMP)");
            db.Execute("COMMIT");
        }catch{db.Execute("ROLLBACK");throw;}finally{AccountingPeriodControl.Ensure(db);}
    }

    private static void RepairPettyCashCodes(NativeSqliteDatabase db)
    {
        db.Execute("UPDATE journal_voucher_lines SET account_code='1010' WHERE account_code='1000' AND credit_cents>0 AND journal_voucher_id IN (SELECT id FROM journal_vouchers WHERE source_type='PettyCashVoucher')");
        db.Execute("UPDATE journal_voucher_lines SET account_code='1010' WHERE account_code='1000' AND debit_cents>0 AND journal_voucher_id IN (SELECT id FROM journal_vouchers WHERE source_type IS NULL AND (LOWER(explanation) LIKE '%petty cash%' OR LOWER(COALESCE(reference,'')) LIKE '%petty cash%'))");
        db.Execute("UPDATE cash_check_vouchers SET account_code='1010' WHERE account_code='1000' AND LOWER(particulars) LIKE '%replenishment%petty cash%'");
        db.Execute("UPDATE journal_voucher_lines SET account_code='1010' WHERE account_code='1000' AND debit_cents>0 AND journal_voucher_id IN (SELECT j.id FROM journal_vouchers j JOIN cash_check_vouchers v ON v.id=j.source_id WHERE j.source_type='CashCheckVoucher' AND v.account_code='1010')");
    }

    private static void ApplyAccountDescriptions(NativeSqliteDatabase db)
    {
        var descriptions=new Dictionary<string,string>{
            ["1000"]="Collections received but not yet deposited to the bank.",["1010"]="Imprest cash fund used for small authorized expenditures.",["1020"]="Funds deposited in the organization’s bank accounts.",
            ["1100"]="Verified unpaid balances arising from niche acquisition.",["1200"]="Unpaid annual maintenance assessments billed to donors.",["1300"]="Cost of merchandise held for sale or cost recovery.",["1310"]="Recoverable cost of lapida replacement services.",["1320"]="Recoverable cost of engraving services.",["1400"]="Cost of machinery and equipment owned and used by the columbary.",
            ["2000"]="Amounts presently owed to suppliers, employees, or agencies.",["2100"]="Payments received before the related charge or service becomes due.",["2200"]="Amounts collected and held for the Columbary Trust Fund.",["2400"]="Amounts collected and held for inurnment-related trust purposes.",["2500"]="Annual maintenance payments collected and held as a dedicated trust fund; include the coverage year in every receipt description.",
            ["3000"]="Opening accumulated fund or net assets at the start of the accounting books.",["3010"]="Authorized corrections affecting a prior accounting period’s accumulated fund.",["3990"]="Temporary opening-balance clearing account pending proper classification.",
            ["4100"]="Cash-basis income collected from niche sales.",["4200"]="Cash-basis income collected for annual maintenance fees.",["4900"]="Other authorized receipts, donations, and income not classified elsewhere.",
            ["5100"]="General office and administrative operating costs.",["5110"]="Gross salaries, wages, and authorized compensation.",["5120"]="Employee benefits and employer contributions.",["5200"]="Repairs, upkeep, and maintenance costs of the columbary.",["5210"]="Telephone, internet, postage, and communication costs.",["5220"]="Consumable office supplies and stationery.",["5230"]="Transportation, hauling, courier, and delivery costs.",["5240"]="Professional and technical service fees.",["5250"]="Thirty-percent amount remitted to the Roman Catholic Bishop of Novaliches, Inc.",["5290"]="Minor operating expenses not appropriately classified elsewhere.",["5295"]="Bank service charges and related banking costs."};
        foreach(var item in descriptions)db.Execute("UPDATE account_codes SET description=?2 WHERE code=?1 AND (description IS NULL OR TRIM(description)='')",item.Key,item.Value);
    }

    private static void ConsolidateAccountCodes(NativeSqliteDatabase db)
    {
        var has4210=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_codes WHERE code='4210')")==1;
        var oldAdvance=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_codes WHERE code='2200' AND account_type='CustomerAdvance')")==1;
        if(!has4210&&!oldAdvance)return;
        db.Execute("DROP TRIGGER IF EXISTS lock_account_transactions_update");
        db.Execute("DROP TRIGGER IF EXISTS lock_journal_lines_update");
        db.Execute("BEGIN IMMEDIATE");
        try
        {
            void Reassign(string oldCode,string newCode)
            {
                db.Execute("UPDATE account_transactions SET account_code=?1 WHERE account_code=?2",newCode,oldCode);
                db.Execute("UPDATE journal_voucher_lines SET account_code=?1 WHERE account_code=?2",newCode,oldCode);
                if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='invoice_lines')")==1)
                    db.Execute("UPDATE invoice_lines SET account_code=?1 WHERE account_code=?2",newCode,oldCode);
            }
            if(has4210){Reassign("4210","4200");db.Execute("DELETE FROM account_codes WHERE code='4210'");}
            if(oldAdvance)Reassign("2200","2300");
            db.Execute("COMMIT");
        }
        catch{db.Execute("ROLLBACK");throw;}
        finally{AccountingPeriodControl.Ensure(db);}
    }

    private static void BackfillSourceEntries(NativeSqliteDatabase db)
    {
        foreach(var x in db.Query("SELECT t.id,t.transaction_kind,t.transaction_date,t.account_code,t.amount_cents,t.document_number,t.description,t.created_utc,t.created_by_user_id,t.origin_installation_id FROM account_transactions t WHERE t.transaction_kind IN (0,1,3,5) AND NOT EXISTS(SELECT 1 FROM journal_vouchers j WHERE j.source_type='AccountTransaction' AND j.source_id=t.id) ORDER BY t.created_utc"))
        {
            var kind=int.Parse(x["transaction_kind"]!);var account=x["account_code"]!;var amount=long.Parse(x["amount_cents"]!);var debit=kind==0?account:"1000";var credit=kind switch{0=>ChargeCreditAccount(account,x["transaction_date"]!),1=>account,_=>account};
            InsertSource(db,"AccountTransaction",x["id"]!,$"AT-{x["id"]![..8]}",x["transaction_date"]!,x["document_number"],x["description"]??"Donor account transaction",x["created_utc"]!,x["created_by_user_id"]!,x["origin_installation_id"]!,debit,credit,amount);
        }
        foreach(var x in db.Query("SELECT r.id,r.transaction_date,r.amount_cents,r.description,r.created_utc,r.created_by_user_id,r.origin_installation_id,o.transaction_kind original_kind,o.account_code original_account FROM account_transactions r JOIN account_transactions o ON o.id=r.reverses_transaction_id WHERE r.transaction_kind=4 AND NOT EXISTS(SELECT 1 FROM journal_vouchers j WHERE j.source_type='AccountTransaction' AND j.source_id=r.id) ORDER BY r.created_utc"))
        {var kind=int.Parse(x["original_kind"]!);var account=x["original_account"]!;var originalDebit=kind==0?account:"1000";var originalCredit=kind==0?RevenueAccount(account):account;InsertSource(db,"AccountTransaction",x["id"]!,$"RV-{x["id"]![..8]}",x["transaction_date"]!,null,x["description"]??"Administrator reversal",x["created_utc"]!,x["created_by_user_id"]!,x["origin_installation_id"]!,originalCredit,originalDebit,long.Parse(x["amount_cents"]!));}
        foreach(var x in db.Query("SELECT id,document_number,voucher_date,account_code,particulars,bank_account,amount_cents,created_utc,created_by_user_id,origin_installation_id FROM cash_check_vouchers WHERE status<>'Voided' AND NOT EXISTS(SELECT 1 FROM journal_vouchers j WHERE j.source_type='CashCheckVoucher' AND j.source_id=cash_check_vouchers.id)"))
            InsertSource(db,"CashCheckVoucher",x["id"]!,$"CV-{x["id"]![..8]}",x["voucher_date"]!,x["document_number"],x["particulars"]!,x["created_utc"]!,x["created_by_user_id"]!,x["origin_installation_id"]!,x["account_code"]!,"1020",long.Parse(x["amount_cents"]!));
        foreach(var x in db.Query("SELECT id,document_number,deposit_date,destination,amount_cents,remarks,created_utc,created_by_user_id,origin_installation_id FROM deposits WHERE NOT EXISTS(SELECT 1 FROM journal_vouchers j WHERE j.source_type='DepositVoucher' AND j.source_id=deposits.id)"))
            InsertSource(db,"DepositVoucher",x["id"]!,$"DV-{x["id"]![..8]}",x["deposit_date"]!,x["document_number"],x["remarks"]??$"Deposit to {x["destination"]}",x["created_utc"]!,x["created_by_user_id"]!,x["origin_installation_id"]!,"1020","1000",long.Parse(x["amount_cents"]!));
    }

    private static void NormalizeReceiptCashEntries(NativeSqliteDatabase db)
    {
        db.Execute("""
            UPDATE journal_voucher_lines SET account_code='1000'
            WHERE debit_cents>0 AND account_code='1010' AND journal_voucher_id IN
              (SELECT j.id FROM journal_vouchers j JOIN account_transactions t ON j.source_type='AccountTransaction' AND j.source_id=t.id WHERE t.transaction_kind IN (1,3,5))
            """);
        db.Execute("""
            UPDATE journal_voucher_lines SET account_code='1020'
            WHERE credit_cents>0 AND account_code IN ('1000','1010') AND journal_voucher_id IN
              (SELECT id FROM journal_vouchers WHERE source_type='CashCheckVoucher')
            """);
        db.Execute("""
            UPDATE journal_voucher_lines SET account_code='1000'
            WHERE credit_cents>0 AND account_code='1010' AND journal_voucher_id IN
              (SELECT id FROM journal_vouchers WHERE source_type='DepositVoucher')
            """);
        db.Execute("""
            UPDATE journal_voucher_lines SET account_code='1000'
            WHERE credit_cents>0 AND account_code='1010' AND journal_voucher_id IN
              (SELECT j.id FROM journal_vouchers j JOIN account_transactions r ON j.source_type='AccountTransaction' AND j.source_id=r.id JOIN account_transactions o ON o.id=r.reverses_transaction_id WHERE r.transaction_kind=4 AND o.transaction_kind IN (1,3,5))
            """);
    }

    private static void InsertSource(NativeSqliteDatabase db,string sourceType,string sourceId,string number,string date,string? reference,string explanation,string created,string user,string installation,string debit,string credit,long amount)
    {var id=Guid.NewGuid();db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,?10,?11)",id.ToString(),number,date,reference,explanation,created,user,installation,Guid.NewGuid().ToString(),sourceType,sourceId);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,?3,?4,0)",Guid.NewGuid().ToString(),id.ToString(),debit,amount);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,?3,0,?4)",Guid.NewGuid().ToString(),id.ToString(),credit,amount);}
    private static string RevenueAccount(string receivable)=>receivable switch{"1100"=>"4100","1200"=>"2500",_=>"4900"};
    private static string ChargeCreditAccount(string receivable,string date)=>date=="2026-07-01"?"3000":RevenueAccount(receivable);
    private static void AddColumn(NativeSqliteDatabase db,string name,string declaration){if(db.QueryInt64($"SELECT COUNT(*) FROM pragma_table_info('journal_vouchers') WHERE name='{name}'")==0)db.Execute($"ALTER TABLE journal_vouchers ADD COLUMN {name} {declaration}");}

    public Task<InventorySummary> GetInventoryAsync(CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var rows=db.Query("SELECT id,movement_date,movement_type,quantity,unit_cost_cents,reference,posted_journal_id FROM inventory_movements ORDER BY movement_date,id");long quantity=0,value=0;var items=new List<InventoryMovementItem>();foreach(var x in rows){var q=long.Parse(x["quantity"]!);var unit=long.Parse(x["unit_cost_cents"]!);if(x["movement_type"]=="Stock In"){quantity+=q;value+=q*unit;}else{quantity-=q;value-=q*unit;}items.Add(new InventoryMovementItem(Guid.Parse(x["id"]!),DateOnly.Parse(x["movement_date"]!),x["movement_type"]!,checked((int)q),unit/100m,q*unit/100m,x["reference"],x["posted_journal_id"] is not null));}var pending=items.Where(x=>x.MovementType=="Sale"&&!x.Posted).ToList();return Task.FromResult(new InventorySummary(checked((int)Math.Max(0,quantity)),quantity>0?value/100m/quantity:0,Math.Max(0,value)/100m,pending.Sum(x=>x.Quantity),pending.Sum(x=>x.TotalCost),items.OrderByDescending(x=>x.Date).ToList()));}

    public Task RecordInventoryMovementAsync(DateOnly date,string movementType,int quantity,decimal? unitCost,string? reference,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();if(movementType is not ("Stock In" or "Sale"))throw new InvalidOperationException("Select Stock In or Sale.");if(quantity<=0)throw new InvalidOperationException("Quantity must be greater than zero.");using var db=NativeSqliteDatabase.Open(databasePath);long cost;if(movementType=="Stock In"){if(unitCost is null||unitCost<=0)throw new InvalidOperationException("Enter the purchase cost per item.");cost=ToCents(unitCost.Value);}else{var summary=GetInventoryAsync(cancellationToken).Result;if(quantity>summary.QuantityOnHand)throw new InvalidOperationException($"Only {summary.QuantityOnHand:N0} item(s) are currently on hand.");if(summary.QuantityOnHand<=0)throw new InvalidOperationException("There is no inventory available for sale.");cost=ToCents(summary.AverageUnitCost);}var id=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO inventory_movements(id,movement_date,movement_type,quantity,unit_cost_cents,reference,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8)",id.ToString(),date.ToString("yyyy-MM-dd"),movementType,quantity,cost,Empty(reference),now,user.UserId.ToString());AuditLog.Record(db,user,"RecordInventoryMovement","InventoryMovement",id.ToString(),$"{movementType}; quantity {quantity}; unit cost {cost/100m:N2}; {reference}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;}

    public Task UpdateInventoryMovementAsync(Guid id,DateOnly date,string movementType,int quantity,decimal? unitCost,string? reference,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may edit inventory movements.");if(movementType is not ("Stock In" or "Sale"))throw new InvalidOperationException("Select Stock In or Sale.");if(quantity<=0)throw new InvalidOperationException("Quantity must be greater than zero.");using var db=NativeSqliteDatabase.Open(databasePath);var current=db.Query("SELECT movement_type,quantity,unit_cost_cents,posted_journal_id FROM inventory_movements WHERE id=?1",id.ToString()).SingleOrDefault()??throw new InvalidOperationException("Inventory movement was not found.");if(current["posted_journal_id"] is not null)throw new InvalidOperationException("This sale is already included in a posted month-end journal and can no longer be edited.");AccountingPeriodControl.RequireOpen(db,date,"Editing an inventory movement");var others=db.Query("SELECT movement_type,quantity,unit_cost_cents FROM inventory_movements WHERE id<>?1",id.ToString());long available=0,value=0;foreach(var x in others){var q=long.Parse(x["quantity"]!);var c=long.Parse(x["unit_cost_cents"]!);if(x["movement_type"]=="Stock In"){available+=q;value+=q*c;}else{available-=q;value-=q*c;}}long cost;if(movementType=="Stock In"){if(unitCost is null||unitCost<=0)throw new InvalidOperationException("Enter the purchase cost per item.");cost=ToCents(unitCost.Value);}else{if(available<=0||quantity>available)throw new InvalidOperationException($"Only {Math.Max(0,available):N0} item(s) are available after excluding this movement.");cost=current["movement_type"]=="Sale"?long.Parse(current["unit_cost_cents"]!):Math.Max(0,value/available);}var detail=$"{current["movement_type"]} {current["quantity"]} item(s) changed to {movementType} {quantity} item(s); unit cost {cost/100m:N2}; {reference}";db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE inventory_movements SET movement_date=?1,movement_type=?2,quantity=?3,unit_cost_cents=?4,reference=?5 WHERE id=?6",date.ToString("yyyy-MM-dd"),movementType,quantity,cost,Empty(reference),id.ToString());AuditLog.Record(db,user,"UpdateInventoryMovement","InventoryMovement",id.ToString(),detail,"Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task<Guid> PostInventoryCostOfSalesAsync(DateOnly monthEnd,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.RequireOpen(db,monthEnd,"Inventory month-end posting");var start=new DateOnly(monthEnd.Year,monthEnd.Month,1).ToString("yyyy-MM-dd");var end=monthEnd.ToString("yyyy-MM-dd");var rows=db.Query("SELECT id,quantity,unit_cost_cents FROM inventory_movements WHERE movement_type='Sale' AND posted_journal_id IS NULL AND movement_date BETWEEN ?1 AND ?2",start,end);if(rows.Count==0)throw new InvalidOperationException("There are no unposted inventory sales for the selected month.");var total=rows.Sum(x=>long.Parse(x["quantity"]!)*long.Parse(x["unit_cost_cents"]!));if(total<=0)throw new InvalidOperationException("The calculated cost of sales is zero.");var source=$"{monthEnd:yyyy-MM}";if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM journal_vouchers WHERE source_type='InventoryMonthEnd' AND source_id=?1)",source)==1)throw new InvalidOperationException("Cost of sales has already been posted for this month.");var id=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9,'InventoryMonthEnd',?10)",id.ToString(),$"INV-{monthEnd:yyyyMM}",end,$"INVENTORY-{monthEnd:yyyyMM}",$"Month-end cost of columbary items sold for {monthEnd:MMMM yyyy}",now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),source);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,'5400',?3,0)",Guid.NewGuid().ToString(),id.ToString(),total);db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,'1600',0,?3)",Guid.NewGuid().ToString(),id.ToString(),total);foreach(var x in rows)db.Execute("UPDATE inventory_movements SET posted_journal_id=?1 WHERE id=?2",id.ToString(),x["id"]!);AuditLog.Record(db,user,"PostInventoryCostOfSales","JournalVoucher",id.ToString(),$"{source}; cost of sales {total/100m:N2}; {rows.Count} sale movement(s)");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.FromResult(id);}

    public Task<IReadOnlyList<AccountingAccount>> GetAccountsAsync(bool includeInactive=false,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var rows=db.Query("SELECT code,name,category,account_class,normal_balance,is_cash_account,is_active,COALESCE(description,'') description FROM account_codes WHERE ?1=1 OR is_active=1 ORDER BY code",includeInactive?1:0);return Task.FromResult<IReadOnlyList<AccountingAccount>>(rows.Select(x=>new AccountingAccount(x["code"]!,x["name"]!,x["category"]!,x["account_class"]!,x["normal_balance"]!,x["is_cash_account"]=="1",x["is_active"]=="1",x["description"]!)).ToList());}

    public Task<LegacyOpeningReconciliation> PreviewLegacyOpeningReconciliationAsync(DateOnly openingDate,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var date=openingDate.ToString("yyyy-MM-dd");
        var completed=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM journal_vouchers WHERE source_type='LegacyOpeningReconciliation' AND source_id=?1)",date)==1;
        var count=(int)db.QueryInt64("SELECT COUNT(*) FROM journal_vouchers WHERE status='Posted' AND source_type='AccountTransaction' AND voucher_date<?1",date);
        var cash=Cents(db.QueryText("SELECT COALESCE(SUM(l.debit_cents-l.credit_cents),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id WHERE j.status='Posted' AND j.source_type='AccountTransaction' AND j.voucher_date<?1 AND l.account_code IN ('1000','1010')",date)??"0");
        var receivables=0m;
        return Task.FromResult(new LegacyOpeningReconciliation(Math.Max(0,cash),receivables,count,completed));
    }

    public Task ReconcileLegacyOpeningRecordsAsync(DateOnly openingDate,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may reconcile legacy opening records.");using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.RequireOpen(db,openingDate,"Legacy opening reconciliation");var date=openingDate.ToString("yyyy-MM-dd");
        if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM journal_vouchers WHERE source_type='LegacyOpeningReconciliation' AND source_id=?1)",date)==1)throw new InvalidOperationException("Legacy opening records have already been reconciled for this opening date.");
        var backup=db.QueryText("SELECT MAX(created_utc) FROM backup_history WHERE result=1");var change=db.QueryText("SELECT MAX(occurred_utc) FROM audit_events");if(backup is null||change is not null&&string.CompareOrdinal(backup,change)<0)throw new InvalidOperationException("Create a verified backup after the latest recorded change before reconciling legacy opening records.");
        var net=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);foreach(var x in db.Query("SELECT l.account_code,SUM(l.debit_cents-l.credit_cents) net FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id WHERE j.status='Posted' AND j.source_type='AccountTransaction' AND j.voucher_date<?1 GROUP BY l.account_code HAVING net<>0",date))net[x["account_code"]!]=-long.Parse(x["net"]!,CultureInfo.InvariantCulture);
        long openingTotal=0;
        net=net.Where(x=>x.Value!=0).ToDictionary();var debits=net.Values.Where(x=>x>0).Sum();var credits=-net.Values.Where(x=>x<0).Sum();if(debits!=credits)throw new InvalidOperationException("The legacy opening reconciliation is not balanced and was not posted.");
        var id=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id,source_type,source_id) VALUES(?1,'OPEN-AR-20260701',?2,'OPENING RECONCILIATION','Reverse pre-opening assumed collections and carry forward only unpaid donor receivables','Posted',?3,?4,?5,?6,'LegacyOpeningReconciliation',?7)",id.ToString(),date,now,user.UserId.ToString(),InstallationId().ToString(),Guid.NewGuid().ToString(),date);var line=0;foreach(var x in net.OrderBy(x=>x.Key)){line++;db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,?3,?4,?5,?6)",Guid.NewGuid().ToString(),id.ToString(),line,x.Key,Math.Max(0,x.Value),Math.Max(0,-x.Value));}AuditLog.Record(db,user,"ReconcileLegacyOpeningRecords","JournalVoucher",id.ToString(),$"Opening date {date}; unpaid receivables {openingTotal/100m:N2}; pre-opening assumed cash removed");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task SaveAccountAsync(AccountingAccount account,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may define or modify the Chart of Accounts.");
        var code=account.Code.Trim();if(code.Length is <3 or >12||code.Any(x=>!char.IsLetterOrDigit(x)&&x!='-'))throw new InvalidOperationException("Use a 3 to 12 character account code containing letters, numbers, or hyphens.");if(string.IsNullOrWhiteSpace(account.Name))throw new InvalidOperationException("Account name is required.");if(account.NormalBalance is not ("Debit" or "Credit"))throw new InvalidOperationException("Normal balance must be Debit or Credit.");
        var words=$"{account.Name} {account.Category}".ToLowerInvariant();var accountType=account.AccountClass switch{"Revenue"=>"Donation","Expense"=>"Expense","Asset" when account.IsCashAccount=>"Cash","Asset" when words.Contains("receivable")=>"Receivable","Asset" when words.Contains("recoverable")=>"CostRecoverable","Liability" when words.Contains("customer advance")=>"CustomerAdvance","Liability" when words.Contains("trust")=>"TrustFund","Liability" when words.Contains("payable")=>"PayrollPayable",_=>account.AccountClass};
        using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO account_codes(code,name,category,account_type,account_class,normal_balance,is_cash_account,is_active,description) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9) ON CONFLICT(code) DO UPDATE SET name=excluded.name,category=excluded.category,account_type=excluded.account_type,account_class=excluded.account_class,normal_balance=excluded.normal_balance,is_cash_account=excluded.is_cash_account,is_active=excluded.is_active,description=excluded.description",code,account.Name.Trim(),account.Category.Trim(),accountType,account.AccountClass.Trim(),account.NormalBalance,account.IsCashAccount?1:0,account.IsActive?1:0,account.Description.Trim());AuditLog.Record(db,user,"SaveChartOfAccount","AccountCode",code,$"{code} — {account.Name}; type={accountType}; active={account.IsActive}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task<string> SuggestJournalNumberAsync(CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);return Task.FromResult(DocumentNumber.Format(DocumentType.JournalVoucher,db.QueryInt64("SELECT next_value FROM document_sequences WHERE document_type=3")));}

    public Task<Guid> PostJournalVoucherAsync(string documentNumber,DateOnly date,string? reference,string explanation,IReadOnlyList<JournalLineInput> lines,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();documentNumber=documentNumber.Trim();if(!DocumentNumber.IsValidPhysicalReceipt(documentNumber))throw new InvalidOperationException("Enter the actual five-digit journal voucher number.");if(string.IsNullOrWhiteSpace(explanation))throw new InvalidOperationException("Explanation is required.");var clean=lines.Where(x=>x.Debit!=0||x.Credit!=0).ToList();if(clean.Count<2)throw new InvalidOperationException("A journal voucher requires at least two accounting lines.");if(clean.Any(x=>string.IsNullOrWhiteSpace(x.AccountCode)||x.Debit<0||x.Credit<0||(x.Debit>0&&x.Credit>0)))throw new InvalidOperationException("Each line must contain one account and either a debit or a credit.");var debit=clean.Sum(x=>decimal.Round(x.Debit,2,MidpointRounding.AwayFromZero));var credit=clean.Sum(x=>decimal.Round(x.Credit,2,MidpointRounding.AwayFromZero));if(debit<=0||decimal.Round(debit,2)!=decimal.Round(credit,2))throw new InvalidOperationException("Total debits must equal total credits before posting.");
        using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.RequireOpen(db,date,"Posting a Journal Voucher");if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM journal_vouchers WHERE document_number=?1)",documentNumber)==1)throw new InvalidOperationException($"Journal Voucher {documentNumber} has already been used.");foreach(var x in clean)if(db.QueryInt64("SELECT EXISTS(SELECT 1 FROM account_codes WHERE code=?1 AND is_active=1)",x.AccountCode)==0)throw new InvalidOperationException($"Account {x.AccountCode} is inactive or does not exist.");
        var id=Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");var install=InstallationId();db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO journal_vouchers(id,document_number,voucher_date,reference,explanation,status,created_utc,created_by_user_id,origin_installation_id,change_id) VALUES(?1,?2,?3,?4,?5,'Posted',?6,?7,?8,?9)",id.ToString(),documentNumber,date.ToString("yyyy-MM-dd"),Empty(reference),explanation.Trim(),now,user.UserId.ToString(),install.ToString(),Guid.NewGuid().ToString());var n=0;foreach(var x in clean){n++;db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,?3,?4,?5,?6)",Guid.NewGuid().ToString(),id.ToString(),n,x.AccountCode,ToCents(x.Debit),ToCents(x.Credit));}var actual=DocumentNumber.ParseSequence(documentNumber);db.Execute("UPDATE document_sequences SET next_value=MAX(next_value,?1),updated_utc=?2,updated_by_user_id=?3 WHERE document_type=3",actual+1,now,user.UserId.ToString());AuditLog.Record(db,user,"PostJournalVoucher","JournalVoucher",id.ToString(),$"Journal voucher {documentNumber}; {explanation}; {debit:N2}","Insert");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.FromResult(id);
    }
    public Task UpdateJournalVoucherAsync(Guid id,DateOnly date,string? reference,string explanation,IReadOnlyList<JournalLineInput> lines,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {if(user.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may edit a posted Journal Voucher.");if(string.IsNullOrWhiteSpace(explanation))throw new InvalidOperationException("Explanation is required.");var clean=lines.Where(x=>x.Debit!=0||x.Credit!=0).ToList();if(clean.Count<2||clean.Any(x=>string.IsNullOrWhiteSpace(x.AccountCode)||x.Debit<0||x.Credit<0||(x.Debit>0&&x.Credit>0)))throw new InvalidOperationException("Enter at least two valid accounting lines.");var debit=clean.Sum(x=>decimal.Round(x.Debit,2));var credit=clean.Sum(x=>decimal.Round(x.Credit,2));if(debit<=0||debit!=credit)throw new InvalidOperationException("Total debits must equal total credits.");using var db=NativeSqliteDatabase.Open(databasePath);var source=db.QueryText("SELECT source_type FROM journal_vouchers WHERE id=?1",id.ToString());if(source is not null)throw new InvalidOperationException("This journal entry is linked to a source transaction. Edit the original receipt or voucher instead.");db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE journal_vouchers SET voucher_date=?1,reference=?2,explanation=?3 WHERE id=?4",date.ToString("yyyy-MM-dd"),Empty(reference),explanation.Trim(),id.ToString());db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",id.ToString());var n=0;foreach(var x in clean){n++;db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,?3,?4,?5,?6)",Guid.NewGuid().ToString(),id.ToString(),n,x.AccountCode,ToCents(x.Debit),ToCents(x.Credit));}AuditLog.Record(db,user,"UpdateJournalVoucher","JournalVoucher",id.ToString(),$"{date:yyyy-MM-dd}; {explanation}; {debit:N2}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;}

    public Task<IReadOnlyList<JournalEntryItem>> GetJournalAsync(DateOnly begin,DateOnly end,string? search=null,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var term=$"%{(search??"").Trim()}%";var rows=db.Query("SELECT j.id,j.document_number,j.voucher_date,j.reference,j.explanation,j.status,u.display_name,COALESCE(SUM(l.debit_cents),0) debit,COALESCE(SUM(l.credit_cents),0) credit FROM journal_vouchers j JOIN users u ON u.id=j.created_by_user_id JOIN journal_voucher_lines l ON l.journal_voucher_id=j.id WHERE j.voucher_date BETWEEN ?1 AND ?2 AND COALESCE(j.source_type,'')='' AND (j.document_number LIKE ?3 OR COALESCE(j.reference,'') LIKE ?3 OR j.explanation LIKE ?3) GROUP BY j.id ORDER BY j.voucher_date DESC,j.document_number DESC",begin.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd"),term);return Task.FromResult<IReadOnlyList<JournalEntryItem>>(rows.Select(x=>new JournalEntryItem(Guid.Parse(x["id"]!),x["document_number"]!,DateOnly.Parse(x["voucher_date"]!),x["reference"],x["explanation"]!,x["status"]!,x["display_name"]!,Cents(x["debit"]!),Cents(x["credit"]!))).ToList());}

    public Task<IReadOnlyList<JournalTransactionLine>> GetAllJournalTransactionsAsync(DateOnly begin,DateOnly end,string? search=null,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();if(end<begin)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");using var db=NativeSqliteDatabase.Open(databasePath);var term=$"%{(search??"").Trim()}%";var rows=db.Query("SELECT j.id,j.voucher_date,j.document_number,COALESCE(j.source_type,'Manual Journal') source_type,j.source_id,j.reference,j.explanation,l.line_number,l.account_code,a.name account_name,l.debit_cents,l.credit_cents,u.display_name FROM journal_vouchers j JOIN journal_voucher_lines l ON l.journal_voucher_id=j.id JOIN account_codes a ON a.code=l.account_code JOIN users u ON u.id=j.created_by_user_id WHERE j.status='Posted' AND j.voucher_date BETWEEN ?1 AND ?2 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' AND (j.document_number LIKE ?3 OR COALESCE(j.source_type,'Manual Journal') LIKE ?3 OR COALESCE(j.reference,'') LIKE ?3 OR j.explanation LIKE ?3 OR l.account_code LIKE ?3 OR a.name LIKE ?3 OR u.display_name LIKE ?3) ORDER BY j.voucher_date,j.document_number,l.line_number",begin.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd"),term);return Task.FromResult<IReadOnlyList<JournalTransactionLine>>(rows.Select(x=>new JournalTransactionLine(Guid.Parse(x["id"]!),DateOnly.Parse(x["voucher_date"]!),x["document_number"]!,FriendlySource(x["source_type"]!),x["reference"],x["explanation"]!,int.Parse(x["line_number"]!),x["account_code"]!,x["account_name"]!,Cents(x["debit_cents"]!),Cents(x["credit_cents"]!),x["display_name"]!,x["source_type"],x["source_id"])).ToList());}

    private static string FriendlySource(string source)=>source switch{"AccountTransaction"=>"Receipt / Donor Account","CashCheckVoucher"=>"Check Voucher","DepositVoucher"=>"Deposit Voucher","Manual Journal"=>"Journal Voucher",_=>source};

    public Task<JournalEntryDetail> GetJournalEntryAsync(Guid id,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var h=db.Query("SELECT j.id,j.document_number,j.voucher_date,j.reference,j.explanation,j.status,u.display_name,COALESCE(SUM(l.debit_cents),0) debit,COALESCE(SUM(l.credit_cents),0) credit FROM journal_vouchers j JOIN users u ON u.id=j.created_by_user_id JOIN journal_voucher_lines l ON l.journal_voucher_id=j.id WHERE j.id=?1 GROUP BY j.id",id.ToString()).SingleOrDefault()??throw new InvalidOperationException("Journal entry was not found.");var header=new JournalEntryItem(id,h["document_number"]!,DateOnly.Parse(h["voucher_date"]!),h["reference"],h["explanation"]!,h["status"]!,h["display_name"]!,Cents(h["debit"]!),Cents(h["credit"]!));var lines=db.Query("SELECT l.line_number,l.account_code,a.name,l.debit_cents,l.credit_cents FROM journal_voucher_lines l JOIN account_codes a ON a.code=l.account_code WHERE l.journal_voucher_id=?1 ORDER BY l.line_number",id.ToString()).Select(x=>new JournalLineItem(int.Parse(x["line_number"]!),x["account_code"]!,x["name"]!,Cents(x["debit_cents"]!),Cents(x["credit_cents"]!))).ToList();return Task.FromResult(new JournalEntryDetail(header,lines));}

    public Task<IReadOnlyList<LedgerItem>> GetLedgerAsync(string accountCode,DateOnly begin,DateOnly end,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var normal=db.QueryText("SELECT normal_balance FROM account_codes WHERE code=?1",accountCode)??throw new InvalidOperationException("Select a valid account.");var rows=db.Query("SELECT j.voucher_date,j.document_number,j.explanation,l.debit_cents,l.credit_cents FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id WHERE l.account_code=?1 AND j.status='Posted' AND j.voucher_date BETWEEN ?2 AND ?3 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' ORDER BY j.voucher_date,j.document_number,l.line_number",accountCode,begin.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd"));decimal balance=0;var result=new List<LedgerItem>();foreach(var x in rows){var d=Cents(x["debit_cents"]!);var c=Cents(x["credit_cents"]!);balance+=normal=="Debit"?d-c:c-d;result.Add(new(DateOnly.Parse(x["voucher_date"]!),x["document_number"]!,x["explanation"]!,d,c,balance));}return Task.FromResult<IReadOnlyList<LedgerItem>>(result);}
    public Task<IReadOnlyList<BalanceSheetItem>> GetBalanceSheetAsync(DateOnly asOf,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var date=asOf.ToString("yyyy-MM-dd");var rows=db.Query("SELECT a.code,a.name,a.account_class,a.normal_balance,COALESCE(SUM(l.debit_cents-l.credit_cents),0) net FROM account_codes a JOIN journal_voucher_lines l ON l.account_code=a.code JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date<=?1 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' WHERE a.account_class IN ('Asset','Liability','Equity') GROUP BY a.code,a.name,a.account_class,a.normal_balance HAVING net<>0 ORDER BY CASE a.account_class WHEN 'Asset' THEN 1 WHEN 'Liability' THEN 2 ELSE 3 END,a.code",date);var result=rows.Select(x=>{var net=Cents(x["net"]!);var amount=x["normal_balance"]=="Debit"?net:-net;return new BalanceSheetItem(x["code"]!,x["name"]!,x["account_class"]!,amount);}).ToList();var earnings=Cents(db.QueryText("SELECT COALESCE(SUM(CASE WHEN a.account_class='Revenue' THEN l.credit_cents-l.debit_cents WHEN a.account_class='Expense' THEN -(l.debit_cents-l.credit_cents) ELSE 0 END),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id AND j.status='Posted' AND j.voucher_date<=?1 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation' JOIN account_codes a ON a.code=l.account_code",date)??"0");if(earnings!=0)result.Add(new("3999","Current Period Surplus / (Deficit)","Equity",earnings));return Task.FromResult<IReadOnlyList<BalanceSheetItem>>(result);}

    public Task<OwnersEquityStatement> GetOwnersEquityAsync(DateOnly beginning,DateOnly ending,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(ending<beginning)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");using var db=NativeSqliteDatabase.Open(databasePath);
        decimal Equity(string extra,params string[] args)=>Cents(db.QueryText($"SELECT COALESCE(SUM(l.credit_cents-l.debit_cents),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id JOIN account_codes a ON a.code=l.account_code WHERE j.status='Posted' AND a.account_class='Equity' AND {extra} AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation'",args)??"0");
        decimal Earnings(string extra,params string[] args)=>Cents(db.QueryText($"SELECT COALESCE(SUM(CASE WHEN a.account_class='Revenue' THEN l.credit_cents-l.debit_cents WHEN a.account_class='Expense' THEN l.credit_cents-l.debit_cents ELSE 0 END),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id JOIN account_codes a ON a.code=l.account_code WHERE j.status='Posted' AND {extra} AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation'",args)??"0");
        var before=beginning.AddDays(-1).ToString("yyyy-MM-dd");var begin=beginning.ToString("yyyy-MM-dd");var end=ending.ToString("yyyy-MM-dd");
        var opening=Equity("j.voucher_date<=?1",before)+Earnings("j.voucher_date<=?1",before);
        var adjustment=Equity("a.code='3010' AND j.voucher_date BETWEEN ?1 AND ?2",begin,end);
        var other=Equity("a.code<>'3010' AND j.voucher_date BETWEEN ?1 AND ?2",begin,end);
        var surplus=Earnings("a.account_class IN ('Revenue','Expense') AND j.voucher_date BETWEEN ?1 AND ?2",begin,end);
        return Task.FromResult(new OwnersEquityStatement(beginning,ending,opening,adjustment,other,surplus,opening+adjustment+other+surplus));
    }

    public Task<IReadOnlyList<ReceivableAgingItem>> GetReceivableAgingAsync(DateOnly asOf,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var date=asOf.ToString("yyyy-MM-dd");
        var invoiceDue=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name='invoices')")==1
            ?"(SELECT MAX(i.due_date) FROM invoices i JOIN invoice_lines il ON il.invoice_id=i.id WHERE i.niche_id=t.niche_id AND il.account_code=t.account_code AND i.status<>'Deleted' AND i.invoice_date<=?1)"
            :"NULL";
        var rows=db.Query($@"SELECT t.id,t.transaction_kind,t.transaction_date,t.amount_cents,t.reverses_transaction_id,t.niche_id,t.account_code,n.niche_code,COALESCE(c.full_name,'Unassigned donor') donor_name,{invoiceDue} invoice_due
            FROM account_transactions t JOIN account_codes a ON a.code=t.account_code AND a.account_type='Receivable' JOIN niches n ON n.id=t.niche_id
            LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL LEFT JOIN customers c ON c.id=na.customer_id
            WHERE t.transaction_date<=?1 AND t.transaction_date>='2026-07-01' ORDER BY t.niche_id,t.account_code,t.transaction_date,t.created_utc,t.id",date);
        var reversed=rows.Where(x=>int.Parse(x["transaction_kind"]!)==(int)TransactionKind.Reversal).Select(x=>x["reverses_transaction_id"]).Where(x=>x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var totals=new Dictionary<(string Donor,string Niche),(decimal Current,decimal A,decimal B,decimal C,decimal D)>();
        foreach(var group in rows.Where(x=>int.Parse(x["transaction_kind"]!)!=(int)TransactionKind.Reversal&&!reversed.Contains(x["id"]!)).GroupBy(x=>(x["niche_id"]!,x["account_code"]!)))
        {
            var credits=group.Where(x=>int.Parse(x["transaction_kind"]!) is (int)TransactionKind.Payment or (int)TransactionKind.Credit).Sum(x=>Cents(x["amount_cents"]!));
            foreach(var charge in group.Where(x=>int.Parse(x["transaction_kind"]!)==(int)TransactionKind.Charge))
            {
                var amount=Cents(charge["amount_cents"]!);var applied=Math.Min(amount,credits);credits-=applied;var due=amount-applied;if(due<=0)continue;
                var chargeDate=DateOnly.Parse(charge["transaction_date"]!);var dueDate=DateOnly.TryParse(charge["invoice_due"],out var invoiced)?invoiced:chargeDate.AddDays(30);var overdue=asOf.DayNumber-dueDate.DayNumber;
                var key=(charge["donor_name"]!,charge["niche_code"]!);totals.TryGetValue(key,out var t);if(overdue<=0)t.Current+=due;else if(overdue<=30)t.A+=due;else if(overdue<=60)t.B+=due;else if(overdue<=90)t.C+=due;else t.D+=due;totals[key]=t;
            }
        }
        return Task.FromResult<IReadOnlyList<ReceivableAgingItem>>(totals.Select(x=>new ReceivableAgingItem(x.Key.Donor,x.Key.Niche,x.Value.Current,x.Value.A,x.Value.B,x.Value.C,x.Value.D)).OrderBy(x=>x.DonorName).ThenBy(x=>x.NicheCode).ToList());
    }

    public Task<BankReconciliationReport> GetBankReconciliationAsync(DateOnly statementDate,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var date=statementDate.ToString("yyyy-MM-dd");
        var book=Cents(db.QueryText("SELECT COALESCE(SUM(l.debit_cents-l.credit_cents),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id WHERE l.account_code='1020' AND j.status='Posted' AND j.voucher_date<=?1 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation'",date)??"0");
        var x=db.Query("SELECT r.*,u.display_name FROM bank_reconciliations r JOIN users u ON u.id=r.updated_by_user_id WHERE r.statement_date=?1",date).SingleOrDefault();
        if(x is null)return Task.FromResult(new BankReconciliationReport(statementDate,0,book,0,0,0,0,0,0,null,null));
        return Task.FromResult(new BankReconciliationReport(statementDate,Cents(x["bank_statement_balance_cents"]!),book,Cents(x["deposits_in_transit_cents"]!),Cents(x["outstanding_checks_cents"]!),Cents(x["bank_charges_cents"]!),Cents(x["interest_income_cents"]!),Cents(x["other_bank_adjustment_cents"]!),Cents(x["other_book_adjustment_cents"]!),x["notes"],x["display_name"]));
    }

    public Task SaveBankReconciliationAsync(BankReconciliationInput input,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(new[]{input.DepositsInTransit,input.OutstandingChecks,input.BankCharges,input.InterestIncome}.Any(x=>x<0))throw new InvalidOperationException("Deposits in transit, outstanding checks, bank charges, and interest income cannot be negative. Use the signed Other Adjustment fields for additions or deductions.");
        using var db=NativeSqliteDatabase.Open(databasePath);var date=input.StatementDate.ToString("yyyy-MM-dd");var book=Cents(db.QueryText("SELECT COALESCE(SUM(l.debit_cents-l.credit_cents),0) FROM journal_voucher_lines l JOIN journal_vouchers j ON j.id=l.journal_voucher_id WHERE l.account_code='1020' AND j.status='Posted' AND j.voucher_date<=?1 AND NOT (j.source_type='AccountTransaction' AND j.voucher_date<'2026-07-01') AND COALESCE(j.source_type,'')<>'LegacyOpeningReconciliation'",date)??"0");var now=DateTimeOffset.UtcNow.ToString("O");var id=Guid.NewGuid();
        db.Execute("BEGIN IMMEDIATE");try{db.Execute(
            "INSERT INTO bank_reconciliations(id,statement_date,bank_statement_balance_cents,deposits_in_transit_cents,outstanding_checks_cents,bank_charges_cents,interest_income_cents,other_bank_adjustment_cents,other_book_adjustment_cents,notes,book_balance_cents,created_utc,created_by_user_id,updated_utc,updated_by_user_id) " +
            "VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,?10,?11,?12,?13,?12,?13) " +
            "ON CONFLICT(statement_date) DO UPDATE SET bank_statement_balance_cents=excluded.bank_statement_balance_cents,deposits_in_transit_cents=excluded.deposits_in_transit_cents,outstanding_checks_cents=excluded.outstanding_checks_cents,bank_charges_cents=excluded.bank_charges_cents,interest_income_cents=excluded.interest_income_cents,other_bank_adjustment_cents=excluded.other_bank_adjustment_cents,other_book_adjustment_cents=excluded.other_book_adjustment_cents,notes=excluded.notes,book_balance_cents=excluded.book_balance_cents,updated_utc=excluded.updated_utc,updated_by_user_id=excluded.updated_by_user_id",
            id.ToString(),date,ToCents(input.BankStatementBalance),ToCents(input.DepositsInTransit),ToCents(input.OutstandingChecks),ToCents(input.BankCharges),ToCents(input.InterestIncome),ToCents(input.OtherBankAdjustment),ToCents(input.OtherBookAdjustment),Empty(input.Notes),ToCents(book),now,user.UserId.ToString());AuditLog.Record(db,user,"SaveBankReconciliation","BankReconciliation",date,$"Statement date {date}; bank {input.BankStatementBalance:N2}; book {book:N2}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SupplierServiceRecord>> GetSuppliersAsync(string? search=null,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var term=$"%{(search??"").Trim()}%";var rows=db.Query("SELECT id,name,goods_or_services,contact_person,phone,email,address,tax_reference,payment_terms,remarks,is_active FROM suppliers_services WHERE name LIKE ?1 OR COALESCE(goods_or_services,'') LIKE ?1 OR COALESCE(contact_person,'') LIKE ?1 OR COALESCE(phone,'') LIKE ?1 OR COALESCE(email,'') LIKE ?1 OR COALESCE(tax_reference,'') LIKE ?1 ORDER BY is_active DESC,name",term);
        return Task.FromResult<IReadOnlyList<SupplierServiceRecord>>(rows.Select(x=>new SupplierServiceRecord(Guid.Parse(x["id"]!),x["name"]!,x["goods_or_services"],x["contact_person"],x["phone"],x["email"],x["address"],x["tax_reference"],x["payment_terms"],x["remarks"],x["is_active"]=="1")).ToList());
    }
    public Task<Guid> SaveSupplierAsync(SupplierServiceInput input,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(input.Name))throw new InvalidOperationException("Supplier or service-provider name is required.");using var db=NativeSqliteDatabase.Open(databasePath);var id=input.Id??Guid.NewGuid();var now=DateTimeOffset.UtcNow.ToString("O");var exists=db.QueryInt64("SELECT EXISTS(SELECT 1 FROM suppliers_services WHERE id=?1)",id.ToString())==1;db.Execute("BEGIN IMMEDIATE");try{if(exists)db.Execute("UPDATE suppliers_services SET name=?1,goods_or_services=?2,contact_person=?3,phone=?4,email=?5,address=?6,tax_reference=?7,payment_terms=?8,remarks=?9,is_active=?10,updated_utc=?11,updated_by_user_id=?12 WHERE id=?13",input.Name.Trim(),Empty(input.GoodsOrServices),Empty(input.ContactPerson),Empty(input.Phone),Empty(input.Email),Empty(input.Address),Empty(input.TaxReference),Empty(input.PaymentTerms),Empty(input.Remarks),input.IsActive?1:0,now,user.UserId.ToString(),id.ToString());else db.Execute("INSERT INTO suppliers_services(id,name,goods_or_services,contact_person,phone,email,address,tax_reference,payment_terms,remarks,is_active,created_utc,created_by_user_id,updated_utc,updated_by_user_id) VALUES(?1,?2,?3,?4,?5,?6,?7,?8,?9,?10,?11,?12,?13,?12,?13)",id.ToString(),input.Name.Trim(),Empty(input.GoodsOrServices),Empty(input.ContactPerson),Empty(input.Phone),Empty(input.Email),Empty(input.Address),Empty(input.TaxReference),Empty(input.PaymentTerms),Empty(input.Remarks),input.IsActive?1:0,now,user.UserId.ToString());AuditLog.Record(db,user,exists?"UpdateSupplierService":"CreateSupplierService","SupplierService",id.ToString(),$"{input.Name}; {input.GoodsOrServices}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.FromResult(id);
    }

    public Task<AccountingPeriodStatus> GetPeriodStatusAsync(CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.Ensure(db);var x=db.Query("SELECT p.locked_through,p.reason,p.changed_utc,u.display_name FROM accounting_period_lock p LEFT JOIN users u ON u.id=p.changed_by_user_id WHERE p.id=1").SingleOrDefault();return Task.FromResult(x is null?new AccountingPeriodStatus(null,null,null,null):new AccountingPeriodStatus(DateOnly.TryParse(x["locked_through"],out var d)?d:null,x["reason"],x["display_name"],DateTimeOffset.TryParse(x["changed_utc"],out var at)?at:null));}
    public Task LockThroughAsync(DateOnly date,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();AccountingPeriodControl.RequireAdmin(user);if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter the reason for closing the accounting period.");using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.Ensure(db);var current=db.QueryText("SELECT locked_through FROM accounting_period_lock WHERE id=1");if(DateOnly.TryParse(current,out var old)&&date<old)throw new InvalidOperationException("Use Unlock Period before reducing the locked-through date.");var backup=db.QueryText("SELECT MAX(created_utc) FROM backup_history WHERE result=1");var change=db.QueryText("SELECT MAX(occurred_utc) FROM audit_events");if(backup is null||change is not null&&string.CompareOrdinal(backup,change)<0)throw new InvalidOperationException("Create a verified backup after the latest recorded change before locking the period.");var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO accounting_period_lock(id,locked_through,reason,changed_utc,changed_by_user_id) VALUES(1,?1,?2,?3,?4) ON CONFLICT(id) DO UPDATE SET locked_through=excluded.locked_through,reason=excluded.reason,changed_utc=excluded.changed_utc,changed_by_user_id=excluded.changed_by_user_id",date.ToString("yyyy-MM-dd"),reason.Trim(),now,user.UserId.ToString());AuditLog.Record(db,user,"LockAccountingPeriod","AccountingPeriod",date.ToString("yyyy-MM-dd"),$"Locked through {date:yyyy-MM-dd}; {reason.Trim()}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;}
    public Task UnlockPeriodAsync(string reason,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {cancellationToken.ThrowIfCancellationRequested();AccountingPeriodControl.RequireAdmin(user);if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Enter a reason for unlocking the accounting period.");using var db=NativeSqliteDatabase.Open(databasePath);AccountingPeriodControl.Ensure(db);var old=db.QueryText("SELECT locked_through FROM accounting_period_lock WHERE id=1");if(old is null)throw new InvalidOperationException("No accounting period is currently locked.");db.Execute("BEGIN IMMEDIATE");try{db.Execute("UPDATE accounting_period_lock SET locked_through=NULL,reason=?1,changed_utc=?2,changed_by_user_id=?3 WHERE id=1",reason.Trim(),DateTimeOffset.UtcNow.ToString("O"),user.UserId.ToString());AuditLog.Record(db,user,"UnlockAccountingPeriod","AccountingPeriod",old,$"Unlocked period previously closed through {old}; {reason.Trim()}");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;}

    public Task<CashBasisIncomeReport> GetCashBasisIncomeAsync(DateOnly beginning,DateOnly ending,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(ending<beginning)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureRcbnRates(db);
        var rateText=db.QueryText("SELECT rate_basis_points FROM rcbn_income_tax_rates WHERE effective_date<=?1 ORDER BY effective_date DESC LIMIT 1",ending.ToString("yyyy-MM-dd"));var rate=rateText is null?30m:long.Parse(rateText)/100m;
        var rows=db.Query("""
            WITH collected AS (
              SELECT CASE
                WHEN t.account_code LIKE '4%' THEN t.account_code
                WHEN t.account_code='1100' THEN '4100' WHEN t.account_code='1200' THEN '4200'
                ELSE '4900' END revenue_code,t.amount_cents
              FROM account_transactions t JOIN account_codes source ON source.code=t.account_code
              WHERE t.transaction_date BETWEEN ?1 AND ?2 AND t.status='Posted' AND t.transaction_kind IN (1,2,3)
                AND (t.account_code LIKE '4%' OR source.account_type='Receivable')
                AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
            )
            SELECT a.code,a.name,COALESCE(SUM(c.amount_cents),0) amount_cents
            FROM collected c JOIN account_codes a ON a.code=c.revenue_code
            WHERE a.code LIKE '4%' GROUP BY a.code,a.name ORDER BY a.code
            """,beginning.ToString("yyyy-MM-dd"),ending.ToString("yyyy-MM-dd"));
        decimal Due(string code){var cents=db.QueryInt64("SELECT COALESCE(SUM(CASE WHEN t.transaction_kind=0 THEN t.amount_cents WHEN t.transaction_kind IN (1,2) THEN -t.amount_cents ELSE 0 END),0) FROM account_transactions t WHERE t.account_code=?1 AND t.status='Posted' AND t.transaction_date>='2026-07-01' AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)",code);return Math.Max(0,cents/100m);}
        return Task.FromResult(new CashBasisIncomeReport(beginning,ending,rate,rows.Select(x=>new CashBasisIncomeRow(x["code"]!,x["name"]!,Cents(x["amount_cents"]!))).ToList(),Due("1100"),Due("1200")));
    }
    public Task<IReadOnlyList<CashBasisIncomeDetail>> GetCashBasisIncomeDetailsAsync(DateOnly beginning,DateOnly ending,string revenueAccountCode,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(ending<beginning)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");if(revenueAccountCode is not ("4100" or "4200" or "4900"))throw new InvalidOperationException("Select an active cash-basis income account.");
        using var db=NativeSqliteDatabase.Open(databasePath);var rows=db.Query("""
            SELECT t.transaction_date,t.document_number,n.niche_code,COALESCE(c.full_name,'Unassigned donor') donor_name,
                   t.account_code source_code,source.name source_name,COALESCE(t.description,'') description,t.amount_cents,
                   CASE WHEN t.account_code LIKE '4%' THEN t.account_code WHEN t.account_code='1100' THEN '4100'
                        WHEN t.account_code='1200' THEN '4200' ELSE '4900' END revenue_code
            FROM account_transactions t
            JOIN account_codes source ON source.code=t.account_code
            JOIN niches n ON n.id=t.niche_id
            LEFT JOIN niche_assignments na ON na.niche_id=n.id AND na.ended_date IS NULL
            LEFT JOIN customers c ON c.id=na.customer_id
            WHERE t.transaction_date BETWEEN ?1 AND ?2 AND t.status='Posted' AND t.transaction_kind IN (1,2,3)
              AND (t.account_code LIKE '4%' OR source.account_type='Receivable')
              AND NOT EXISTS(SELECT 1 FROM account_transactions r WHERE r.reverses_transaction_id=t.id)
            ORDER BY t.transaction_date,t.document_number,t.created_utc
            """,beginning.ToString("yyyy-MM-dd"),ending.ToString("yyyy-MM-dd"));
        return Task.FromResult<IReadOnlyList<CashBasisIncomeDetail>>(rows.Where(x=>x["revenue_code"]==revenueAccountCode).Select(x=>new CashBasisIncomeDetail(DateOnly.Parse(x["transaction_date"]!),x["document_number"],x["niche_code"]!,x["donor_name"]!,x["source_code"]!,x["source_name"]!,x["description"]!,Cents(x["amount_cents"]!))).ToList());
    }
    public Task SaveRcbnIncomeTaxRateAsync(DateOnly effectiveDate,decimal rate,AuthenticatedUser user,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();AccountingPeriodControl.RequireAdmin(user);if(rate<0||rate>100)throw new InvalidOperationException("Enter a percentage from 0 to 100.");using var db=NativeSqliteDatabase.Open(databasePath);EnsureRcbnRates(db);var basis=checked((long)decimal.Round(rate*100m));var now=DateTimeOffset.UtcNow.ToString("O");db.Execute("BEGIN IMMEDIATE");try{db.Execute("INSERT INTO rcbn_income_tax_rates(effective_date,rate_basis_points,created_utc,created_by_user_id) VALUES(?1,?2,?3,?4) ON CONFLICT(effective_date) DO UPDATE SET rate_basis_points=excluded.rate_basis_points,created_utc=excluded.created_utc,created_by_user_id=excluded.created_by_user_id",effectiveDate.ToString("yyyy-MM-dd"),basis,now,user.UserId.ToString());AuditLog.Record(db,user,"SetRcbnIncomeTaxRate","RcbnIncomeTaxRate",effectiveDate.ToString("yyyy-MM-dd"),$"Effective {effectiveDate:yyyy-MM-dd}; rate {rate:N2}%","Update");db.Execute("COMMIT");}catch{db.Execute("ROLLBACK");throw;}return Task.CompletedTask;
    }
    private static void EnsureRcbnRates(NativeSqliteDatabase db){db.Execute("CREATE TABLE IF NOT EXISTS rcbn_income_tax_rates(effective_date TEXT PRIMARY KEY,rate_basis_points INTEGER NOT NULL CHECK(rate_basis_points BETWEEN 0 AND 10000),created_utc TEXT NOT NULL,created_by_user_id TEXT NOT NULL REFERENCES users(id))");}
    private static string? Empty(string? x)=>string.IsNullOrWhiteSpace(x)?null:x.Trim();private static long ToCents(decimal x)=>checked((long)decimal.Round(x*100m,0,MidpointRounding.AwayFromZero));private static decimal Cents(string x)=>long.Parse(x)/100m;
    private static Guid InstallationId(){var bytes=System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName));return new Guid(bytes.AsSpan(0,16));}
}
