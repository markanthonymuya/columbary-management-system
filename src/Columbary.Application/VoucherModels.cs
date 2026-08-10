namespace Columbary.Application;

public sealed record DepositEntry(Guid Id,string DocumentNumber,DateOnly Date,string DepositType,string Destination,string? ProofReference,decimal Amount,string? Remarks,string RecordedBy,string Status="Posted",string? CancellationReason=null){public decimal EffectiveAmount=>Status=="Cancelled"?0:Amount;public string AmountDisplay=>EffectiveAmount.ToString("₱#,##0.00");public string DebitAccount=>"1020 - Cash in Bank";public string CreditAccount=>"1000 - Cash on Hand";}
public sealed record CheckVoucherExpenseLine(string AccountCode,string AccountName,string Description,decimal Amount)
{public string AmountDisplay=>$"₱{Amount:N2}";}
public sealed record CashVoucherEntry(Guid Id,string DocumentNumber,DateOnly Date,string Payee,string AccountCode,string AccountName,string Particulars,string? CheckNumber,string? BankAccount,decimal Amount,string RecordedBy,string? DeductionAccountCode=null,string? DeductionAccountName=null,decimal DeductionAmount=0,decimal SssDeduction=0,decimal PhilHealthDeduction=0,decimal PagIbigDeduction=0,decimal OtherPayableDeduction=0,IReadOnlyList<CheckVoucherExpenseLine>? ExpenseLines=null,string Status="Prepared",string? CancellationReason=null)
{public decimal TotalDeductions=>DeductionAmount+SssDeduction+PhilHealthDeduction+PagIbigDeduction+OtherPayableDeduction;public decimal NetAmount=>Status=="Cancelled"?0:Amount-TotalDeductions;public string AmountDisplay=>(Status=="Cancelled"?0:Amount).ToString("₱#,##0.00");public string DeductionDisplay=>(Status=="Cancelled"?0:DeductionAmount).ToString("₱#,##0.00");public string NetAmountDisplay=>NetAmount.ToString("₱#,##0.00");public string AccountDisplay=>Status=="Cancelled"?"CANCELLED":ExpenseLines is{Count:>1}?"Various Expenses":AccountName;}
public sealed record UpdateDepositRequest(Guid Id,string DocumentNumber,DateOnly Date,string DepositType,string Destination,string? ProofReference,decimal Amount,string? Remarks);
public sealed record UpdateCashVoucherRequest(Guid Id,string DocumentNumber,DateOnly Date,string Payee,string AccountCode,string Particulars,string? CheckNumber,string? BankAccount,decimal Amount,string? DeductionAccountCode=null,decimal DeductionAmount=0,decimal SssDeduction=0,decimal PhilHealthDeduction=0,decimal PagIbigDeduction=0,decimal OtherPayableDeduction=0);
public sealed record PettyCashVoucherEntry(Guid Id,string DocumentNumber,DateOnly Date,string Payee,string AccountCode,string AccountName,string Particulars,decimal Amount,string RecordedBy,string? ReplenishmentCheckVoucher=null,IReadOnlyList<CheckVoucherExpenseLine>? ExpenseLines=null,string Status="Posted",string? CancellationReason=null){public decimal EffectiveAmount=>Status=="Cancelled"?0:Amount;public string AmountDisplay=>$"₱{EffectiveAmount:N2}";public string ReplenishmentStatus=>Status=="Cancelled"?"Cancelled":string.IsNullOrWhiteSpace(ReplenishmentCheckVoucher)?"Unreplenished":$"Replenished — {ReplenishmentCheckVoucher}";public string AccountDisplay=>Status=="Cancelled"?"CANCELLED":ExpenseLines is{Count:>1}?"Various Expenses":AccountName;}
public sealed record PettyCashBalance(decimal OpeningBalance,decimal PeriodDisbursements,decimal EndingBalance){public string OpeningDisplay=>$"₱{OpeningBalance:N2}";public string DisbursementsDisplay=>$"₱{PeriodDisbursements:N2}";public string EndingDisplay=>$"₱{EndingBalance:N2}";}
public sealed record PettyCashImprestMonitor(decimal AuthorizedFund,decimal UnreplenishedAmount,decimal ExpectedCashRemaining,decimal RecommendedReplenishment,IReadOnlyList<PettyCashVoucherEntry> UnreplenishedVouchers,string? LastReplenishmentVoucher,DateOnly? LastReplenishmentDate)
{
 public decimal RemainingPercent=>AuthorizedFund<=0?0:decimal.Round(ExpectedCashRemaining/AuthorizedFund*100,1);
 public string AuthorizedDisplay=>$"₱{AuthorizedFund:N2}";public string UnreplenishedDisplay=>$"₱{UnreplenishedAmount:N2}";public string ExpectedDisplay=>$"₱{ExpectedCashRemaining:N2}";public string RecommendedDisplay=>$"₱{RecommendedReplenishment:N2}";
 public string Action=>UnreplenishedAmount<=0?"FULLY REPLENISHED":RemainingPercent<=25?"REPLENISH NOW":RemainingPercent<=50?"REPLENISHMENT RECOMMENDED":"HEALTHY";
 public string LastReplenishmentDisplay=>LastReplenishmentVoucher is null?"No replenishment recorded":$"Last: {LastReplenishmentVoucher} — {LastReplenishmentDate:MMMM d, yyyy}";
}
public sealed record UpdatePettyCashVoucherRequest(Guid Id,string DocumentNumber,DateOnly Date,string Payee,string AccountCode,string Particulars,decimal Amount);
public interface IVoucherService
{
    Task<IReadOnlyList<DepositEntry>> GetDepositsAsync(DateOnly? beginningDate=null,DateOnly? endingDate=null,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<CashVoucherEntry>> GetCashVouchersAsync(DateOnly? beginningDate=null,DateOnly? endingDate=null,string? search=null,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<SundrySubtotal>> GetDisbursementSundriesAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<AccountCodeOption>> GetVoucherAccountCodesAsync(CancellationToken cancellationToken=default);
    Task<IReadOnlyList<AccountCodeOption>> GetDeductionAccountCodesAsync(CancellationToken cancellationToken=default);
    Task<string> SuggestDocumentNumberAsync(bool cashCheckVoucher,CancellationToken cancellationToken=default);
    Task<string> SaveDepositAsync(string documentNumber,DateOnly date,string type,string destination,string? proof,decimal amount,string? remarks,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<string> SaveCashVoucherAsync(string documentNumber,DateOnly date,string payee,string accountCode,string particulars,string? checkNumber,string? bankAccount,decimal amount,AuthenticatedUser user,string? deductionAccountCode=null,decimal deductionAmount=0,decimal sssDeduction=0,decimal philHealthDeduction=0,decimal pagIbigDeduction=0,decimal otherPayableDeduction=0,CancellationToken cancellationToken=default);
    Task<string> SaveItemizedCashVoucherAsync(string documentNumber,DateOnly date,string payee,string? checkNumber,string? bankAccount,IReadOnlyList<CheckVoucherExpenseLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<CheckVoucherExpenseLine>> GetCashVoucherLinesAsync(Guid voucherId,CancellationToken cancellationToken=default);
    Task UpdateItemizedCashVoucherAsync(Guid voucherId,string documentNumber,DateOnly date,string payee,string? checkNumber,string? bankAccount,IReadOnlyList<CheckVoucherExpenseLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdateDepositAsync(UpdateDepositRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdateCashVoucherAsync(UpdateCashVoucherRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeleteCashVoucherAsync(Guid voucherId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task CancelDepositAsync(Guid voucherId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task CancelCashVoucherAsync(Guid voucherId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<PettyCashVoucherEntry>> GetPettyCashVouchersAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task<PettyCashBalance> GetPettyCashBalanceAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task<PettyCashImprestMonitor> GetPettyCashImprestMonitorAsync(CancellationToken cancellationToken=default);
    Task MarkPettyCashReplenishedAsync(IReadOnlyList<Guid> pettyCashVoucherIds,string checkVoucherNumber,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<string> SuggestPettyCashNumberAsync(CancellationToken cancellationToken=default);
    Task<string> SavePettyCashVoucherAsync(string documentNumber,DateOnly date,string payee,string accountCode,string particulars,decimal amount,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<string> SaveItemizedPettyCashVoucherAsync(string documentNumber,DateOnly date,string payee,IReadOnlyList<CheckVoucherExpenseLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdatePettyCashVoucherAsync(UpdatePettyCashVoucherRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeletePettyCashVoucherAsync(Guid voucherId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task CancelPettyCashVoucherAsync(Guid voucherId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
}
