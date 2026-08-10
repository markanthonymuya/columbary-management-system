using Columbary.Domain;

namespace Columbary.Application;

public sealed record AccountingAccount(string Code,string Name,string Category,string AccountClass,
    string NormalBalance,bool IsCashAccount,bool IsActive,string Description="")
{ public string Display=>$"{Code} - {Name}"; }

public sealed record JournalLineInput(string AccountCode,decimal Debit,decimal Credit);
public sealed record JournalLineItem(int LineNumber,string AccountCode,string AccountName,decimal Debit,decimal Credit)
{ public string DebitDisplay=>Debit==0?"-":$"₱{Debit:N2}";public string CreditDisplay=>Credit==0?"-":$"₱{Credit:N2}"; }
public sealed record JournalEntryItem(Guid Id,string DocumentNumber,DateOnly Date,string? Reference,string Explanation,
    string Status,string PreparedBy,decimal TotalDebit,decimal TotalCredit)
{ public string TotalDisplay=>$"₱{TotalDebit:N2}"; }
public sealed record JournalEntryDetail(JournalEntryItem Header,IReadOnlyList<JournalLineItem> Lines);
public sealed record JournalTransactionLine(Guid JournalId,DateOnly Date,string DocumentNumber,string Source,string? Reference,
    string Explanation,int LineNumber,string AccountCode,string AccountName,decimal Debit,decimal Credit,string PreparedBy,
    string? SourceType=null,string? SourceId=null)
{ public string DebitDisplay=>Debit==0?"-":$"₱{Debit:N2}";public string CreditDisplay=>Credit==0?"-":$"₱{Credit:N2}"; }
public sealed record LedgerItem(DateOnly Date,string DocumentNumber,string Explanation,decimal Debit,decimal Credit,decimal Balance)
{ public string DebitDisplay=>Debit==0?"-":$"₱{Debit:N2}";public string CreditDisplay=>Credit==0?"-":$"₱{Credit:N2}";public string BalanceDisplay=>$"₱{Balance:N2}"; }
public sealed record BalanceSheetItem(string AccountCode,string AccountName,string Classification,decimal Amount)
{public string AmountDisplay=>$"₱{Amount:N2}";}
public sealed record OwnersEquityStatement(DateOnly Beginning,DateOnly Ending,decimal BeginningFund,
    decimal PriorPeriodAdjustments,decimal OtherFundMovements,decimal CurrentSurplus,decimal EndingFund)
{
    public string BeginningFundDisplay=>$"₱{BeginningFund:N2}";public string PriorPeriodAdjustmentsDisplay=>$"₱{PriorPeriodAdjustments:N2}";
    public string OtherFundMovementsDisplay=>$"₱{OtherFundMovements:N2}";public string CurrentSurplusDisplay=>$"₱{CurrentSurplus:N2}";
    public string EndingFundDisplay=>$"₱{EndingFund:N2}";
}
public sealed record ReceivableAgingItem(string DonorName,string NicheCode,decimal Current,decimal Days1To30,
    decimal Days31To60,decimal Days61To90,decimal Over90)
{
    public decimal Total=>Current+Days1To30+Days31To60+Days61To90+Over90;public string DonorDisplay=>$"{DonorName} ({NicheCode})";
    public string CurrentDisplay=>$"₱{Current:N2}";public string Days1To30Display=>$"₱{Days1To30:N2}";public string Days31To60Display=>$"₱{Days31To60:N2}";
    public string Days61To90Display=>$"₱{Days61To90:N2}";public string Over90Display=>$"₱{Over90:N2}";public string TotalDisplay=>$"₱{Total:N2}";
}
public sealed record BankReconciliationInput(DateOnly StatementDate,decimal BankStatementBalance,
    decimal DepositsInTransit,decimal OutstandingChecks,decimal BankCharges,decimal InterestIncome,
    decimal OtherBankAdjustment,decimal OtherBookAdjustment,string? Notes);
public sealed record BankReconciliationReport(DateOnly StatementDate,decimal BankStatementBalance,decimal BookBalance,
    decimal DepositsInTransit,decimal OutstandingChecks,decimal BankCharges,decimal InterestIncome,
    decimal OtherBankAdjustment,decimal OtherBookAdjustment,string? Notes,string? PreparedBy)
{
    public decimal AdjustedBankBalance=>BankStatementBalance+DepositsInTransit-OutstandingChecks+OtherBankAdjustment;
    public decimal AdjustedBookBalance=>BookBalance-BankCharges+InterestIncome+OtherBookAdjustment;
    public decimal Difference=>AdjustedBankBalance-AdjustedBookBalance;public bool IsReconciled=>Math.Abs(Difference)<0.005m;
    public string Status=>IsReconciled?"RECONCILED":"UNRECONCILED";
}
public sealed record SupplierServiceRecord(Guid Id,string Name,string? GoodsOrServices,string? ContactPerson,
    string? Phone,string? Email,string? Address,string? TaxReference,string? PaymentTerms,string? Remarks,bool IsActive)
{public string Status=>IsActive?"Active":"Inactive";}
public sealed record SupplierServiceInput(Guid? Id,string Name,string? GoodsOrServices,string? ContactPerson,
    string? Phone,string? Email,string? Address,string? TaxReference,string? PaymentTerms,string? Remarks,bool IsActive);
public sealed record AccountingPeriodStatus(DateOnly? LockedThrough,string? Reason,string? LockedBy,DateTimeOffset? LockedAt)
{public string Display=>LockedThrough is null?"No accounting period is locked.":$"Locked through {LockedThrough:MMMM d, yyyy} by {LockedBy}.";}
public sealed record LegacyOpeningReconciliation(decimal HistoricalCashToRemove,decimal OpeningReceivables,
    int HistoricalJournalCount,bool AlreadyCompleted)
{public string Summary=>AlreadyCompleted?"Legacy opening records have already been reconciled.":$"{HistoricalJournalCount} historical journals; remove assumed cash {HistoricalCashToRemove:₱#,##0.00}; carry forward receivables {OpeningReceivables:₱#,##0.00}.";}

public sealed record InventoryMovementItem(Guid Id,DateOnly Date,string MovementType,int Quantity,decimal UnitCost,
    decimal TotalCost,string? Reference,bool Posted)
{public string UnitCostDisplay=>$"₱{UnitCost:N2}";public string TotalCostDisplay=>$"₱{TotalCost:N2}";public string PostingStatus=>MovementType=="Stock In"?"Recorded":Posted?"Posted":"Pending";}
public sealed record InventorySummary(int QuantityOnHand,decimal AverageUnitCost,decimal InventoryValue,
    int UnpostedUnitsSold,decimal UnpostedCostOfSales,IReadOnlyList<InventoryMovementItem> Movements);
public sealed record CashBasisIncomeRow(string AccountCode,string AccountName,decimal Collected)
{public string CollectedDisplay=>$"₱{Collected:N2}";}
public sealed record CashBasisIncomeDetail(DateOnly Date,string? ReceiptNumber,string NicheCode,string DonorName,
    string SourceAccountCode,string SourceAccountName,string Description,decimal Amount)
{public string AmountDisplay=>$"₱{Amount:N2}";}
public sealed record CashBasisIncomeReport(DateOnly Beginning,DateOnly Ending,decimal Rate,IReadOnlyList<CashBasisIncomeRow> Rows,
    decimal UncollectedNicheAcquisition=0,decimal UncollectedAnnualMaintenance=0)
{
    public decimal TotalCollected=>Rows.Sum(x=>x.Collected);public decimal RcbnIncomeTax=>decimal.Round(TotalCollected*Rate/100m,2);
    public decimal NetAfterRcbn=>TotalCollected-RcbnIncomeTax;
    public decimal TotalUncollected=>UncollectedNicheAcquisition+UncollectedAnnualMaintenance;
}

public interface IAccountingService
{
    Task EnsureReadyAsync(CancellationToken cancellationToken=default);
    Task<IReadOnlyList<AccountingAccount>> GetAccountsAsync(bool includeInactive=false,CancellationToken cancellationToken=default);
    Task SaveAccountAsync(AccountingAccount account,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<string> SuggestJournalNumberAsync(CancellationToken cancellationToken=default);
    Task<Guid> PostJournalVoucherAsync(string documentNumber,DateOnly date,string? reference,string explanation,
        IReadOnlyList<JournalLineInput> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdateJournalVoucherAsync(Guid id,DateOnly date,string? reference,string explanation,IReadOnlyList<JournalLineInput> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<JournalEntryItem>> GetJournalAsync(DateOnly begin,DateOnly end,string? search=null,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<JournalTransactionLine>> GetAllJournalTransactionsAsync(DateOnly begin,DateOnly end,string? search=null,CancellationToken cancellationToken=default);
    Task<JournalEntryDetail> GetJournalEntryAsync(Guid id,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<LedgerItem>> GetLedgerAsync(string accountCode,DateOnly begin,DateOnly end,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<BalanceSheetItem>> GetBalanceSheetAsync(DateOnly asOf,CancellationToken cancellationToken=default);
    Task<OwnersEquityStatement> GetOwnersEquityAsync(DateOnly beginning,DateOnly ending,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<ReceivableAgingItem>> GetReceivableAgingAsync(DateOnly asOf,CancellationToken cancellationToken=default);
    Task<BankReconciliationReport> GetBankReconciliationAsync(DateOnly statementDate,CancellationToken cancellationToken=default);
    Task SaveBankReconciliationAsync(BankReconciliationInput input,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<SupplierServiceRecord>> GetSuppliersAsync(string? search=null,CancellationToken cancellationToken=default);
    Task<Guid> SaveSupplierAsync(SupplierServiceInput input,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<AccountingPeriodStatus> GetPeriodStatusAsync(CancellationToken cancellationToken=default);
    Task LockThroughAsync(DateOnly date,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UnlockPeriodAsync(string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<LegacyOpeningReconciliation> PreviewLegacyOpeningReconciliationAsync(DateOnly openingDate,CancellationToken cancellationToken=default);
    Task ReconcileLegacyOpeningRecordsAsync(DateOnly openingDate,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<InventorySummary> GetInventoryAsync(CancellationToken cancellationToken=default);
    Task RecordInventoryMovementAsync(DateOnly date,string movementType,int quantity,decimal? unitCost,string? reference,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdateInventoryMovementAsync(Guid id,DateOnly date,string movementType,int quantity,decimal? unitCost,string? reference,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<Guid> PostInventoryCostOfSalesAsync(DateOnly monthEnd,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<CashBasisIncomeReport> GetCashBasisIncomeAsync(DateOnly beginning,DateOnly ending,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<CashBasisIncomeDetail>> GetCashBasisIncomeDetailsAsync(DateOnly beginning,DateOnly ending,string revenueAccountCode,CancellationToken cancellationToken=default);
    Task SaveRcbnIncomeTaxRateAsync(DateOnly effectiveDate,decimal rate,AuthenticatedUser user,CancellationToken cancellationToken=default);
}
