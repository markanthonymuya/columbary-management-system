using Columbary.Domain;

namespace Columbary.Application;

public sealed record AccountCodeOption(string Code, string Name, string Category, string AccountType)
{
    public string Display => $"{Code} — {Name}";
}

public sealed record AccountTransactionItem(
    Guid Id, DateOnly Date, TransactionKind Kind, string AccountCode, string AccountName,
    decimal Amount, string? ReceiptNumber, string? Description, Guid? ReversesTransactionId,
    bool IsReversed, string RecordedBy, DateTimeOffset RecordedAt,decimal? RunningBalance=null,bool IsHistorical=false)
{
    public string KindLabel => IsHistorical ? "Historical" : Kind.ToString();
    public string AmountDisplay => Amount.ToString("₱#,##0.00");
    public string Status => IsHistorical ? "Historical — Non-posting" : Kind == TransactionKind.Reversal ? "Reversal" : IsReversed ? "Reversed" : "Posted";
    public string RunningBalanceDisplay => RunningBalance is null ? "—" : RunningBalance.Value.ToString("₱#,##0.00");
}

public sealed record ReceivableDueItem(string AccountCode,string AccountName,decimal Charges,decimal Payments,decimal Balance,string? Particulars=null)
{public string ChargesDisplay=>Charges.ToString("₱#,##0.00");public string PaymentsDisplay=>Payments.ToString("₱#,##0.00");public string BalanceDisplay=>Balance.ToString("₱#,##0.00");public string InvoiceDescription=>string.IsNullOrWhiteSpace(Particulars)?AccountName:$"{AccountName} — {Particulars}";}
public sealed record AccountSnapshot(string NicheCode, string? CustomerName,
    decimal Charges, decimal PaymentsAndCredits, decimal Donations, decimal Balance,
    IReadOnlyList<AccountTransactionItem> Transactions,IReadOnlyList<ReceivableDueItem>? OpenReceivables=null,string? CustomerEmail=null);

public sealed record InvoiceLine(string AccountCode,string Description,decimal Amount)
{public string AmountDisplay=>Amount.ToString("₱#,##0.00");}
public sealed record DonorInvoice(Guid Id,string InvoiceNumber,DateOnly InvoiceDate,DateOnly DueDate,string NicheCode,string? DonorName,
    IReadOnlyList<InvoiceLine> Lines,decimal Total,string PreparedBy)
{public string TotalDisplay=>Total.ToString("₱#,##0.00");}
public sealed record IssuedInvoiceItem(Guid Id,string InvoiceNumber,DateOnly InvoiceDate,DateOnly DueDate,decimal Total,string Status,string? DeletionReason,string PreparedBy)
{public string TotalDisplay=>Total.ToString("₱#,##0.00");}
public sealed record ManagedInvoiceItem(Guid Id,string InvoiceNumber,DateOnly InvoiceDate,DateOnly DueDate,string NicheCode,string DonorName,
    string Description,decimal Total,string Status,string? DeletionReason,string PreparedBy)
{public string TotalDisplay=>Total.ToString("₱#,##0.00");}

public sealed record PostAccountTransactionRequest(string NicheCode, TransactionKind Kind,
    DateOnly TransactionDate, string AccountCode, decimal Amount, string? ReceiptNumber,
    string? Description);
public sealed record PostTrustFundReceiptRequest(string NicheCode,DateOnly TransactionDate,string RecoveryAccountCode,
    decimal RecoveryAmount,string TrustAccountCode,decimal TrustAmount,string ReceiptNumber,string? Description);
public sealed record UpdateAccountTransactionRequest(Guid Id,DateOnly Date,string AccountCode,decimal Amount,
    string? ReceiptNumber,string? Description);
public sealed record ReceiptBreakdownLine(Guid? TransactionId,string AccountCode,string AccountName,string Description,decimal Amount)
{public string AmountDisplay=>$"₱{Amount:N2}";}
public sealed record AcquisitionPaymentVerification(decimal ContractAmount,decimal VerifiedAmountPaid,DateOnly? PaymentDate,string? Reference);

public sealed record TransactionRegisterItem(Guid Id, DateOnly Date, TransactionKind Kind,
    string NicheCode, string? CustomerName, string AccountCode, string AccountName,
    decimal Amount, string? ReceiptNumber, string? Description, string Status, string RecordedBy)
{
    public string AmountDisplay => Amount.ToString("₱#,##0.00");
}

public sealed record TransactionRegister(DateOnly BeginningDate, DateOnly EndingDate,
    decimal Charges, decimal Payments, decimal Donations, IReadOnlyList<TransactionRegisterItem> Items,decimal CustomerAdvances=0)
{public decimal TotalReceipts=>Payments+Donations+CustomerAdvances;}
public sealed record SundrySubtotal(string AccountCode,string AccountName,decimal Amount)
{public string AmountDisplay=>$"₱{Amount:N2}";}

public interface IFinancialService
{
    Task<IReadOnlyList<AccountCodeOption>> GetAccountCodesAsync(TransactionKind kind,
        CancellationToken cancellationToken = default);
    Task<string> SuggestNextReceiptNumberAsync(CancellationToken cancellationToken = default);
    Task<AccountSnapshot> GetAccountAsync(string nicheCode, CancellationToken cancellationToken = default);
    Task<string> SuggestInvoiceNumberAsync(CancellationToken cancellationToken=default);
    Task<DonorInvoice> CreateInvoiceAsync(string nicheCode,DateOnly invoiceDate,DateOnly dueDate,IReadOnlyList<string> accountCodes,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<DonorInvoice> GetOrCreateAnnualMaintenanceInvoiceAsync(string nicheCode,int coverageYear,DateOnly invoiceDate,DateOnly dueDate,decimal balance,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<IssuedInvoiceItem>> GetInvoicesAsync(string nicheCode,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<ManagedInvoiceItem>> SearchInvoicesAsync(DateOnly beginning,DateOnly ending,string? search,bool includeDeleted=true,CancellationToken cancellationToken=default);
    Task<DonorInvoice> GetInvoiceAsync(Guid invoiceId,CancellationToken cancellationToken=default);
    Task UpdateInvoiceAsync(Guid invoiceId,DateOnly invoiceDate,DateOnly dueDate,string status,IReadOnlyList<InvoiceLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeleteInvoiceAsync(Guid invoiceId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<bool> NeedsAcquisitionVerificationAsync(string nicheCode,CancellationToken cancellationToken=default);
    Task VerifyAcquisitionPaymentAsync(string nicheCode,AcquisitionPaymentVerification verification,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<TransactionRegister> GetTransactionsAsync(DateOnly beginningDate, DateOnly endingDate,
        CancellationToken cancellationToken = default);
    Task<TransactionRegisterItem?> GetTransactionAsync(Guid id,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<SundrySubtotal>> GetReceiptSundriesAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task<Guid> PostAsync(PostAccountTransactionRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task<Guid> PostTrustFundReceiptAsync(PostTrustFundReceiptRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<Guid>> PostItemizedReceiptAsync(string nicheCode,DateOnly date,string receiptNumber,IReadOnlyList<ReceiptBreakdownLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<ReceiptBreakdownLine>> GetReceiptBreakdownAsync(Guid transactionId,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<Guid>> UpdateItemizedReceiptAsync(Guid transactionId,DateOnly date,string receiptNumber,IReadOnlyList<ReceiptBreakdownLine> lines,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<Guid> ReverseAsync(Guid transactionId, string reason, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task UpdateDonationDateAsync(Guid transactionId, DateOnly newDate, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task UpdateTransactionAsync(UpdateAccountTransactionRequest request,AuthenticatedUser user,
        CancellationToken cancellationToken=default);
    Task DeleteTransactionAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task CancelReceiptAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task PermanentlyDeleteTrialReceiptAsync(Guid transactionId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<bool> CanModifyTransactionAsync(Guid transactionId,AuthenticatedUser user,CancellationToken cancellationToken=default);
}
