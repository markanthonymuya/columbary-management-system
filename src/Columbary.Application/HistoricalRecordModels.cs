using Columbary.Domain;

namespace Columbary.Application;

public enum HistoricalDocumentType
{
    Receipt,
    CheckVoucher,
    DepositVoucher,
    PettyCashVoucher,
    JournalReference
}

public sealed record HistoricalRecordLine(string AccountCode, string AccountName, string Description, decimal Amount);

public sealed record HistoricalRecordEntry(
    Guid Id, HistoricalDocumentType DocumentType, string DocumentNumber, DateOnly TransactionDate,
    string Party, string Particulars, string? NicheCode, string? PaymentMethod, string? CheckNumber,
    string? BankName, string? SourceReference, string VerificationStatus, string? Notes,
    string EncodedBy, DateTimeOffset CreatedAt, IReadOnlyList<HistoricalRecordLine> Lines)
{
    public decimal Amount => Lines.Sum(x => x.Amount);
    public string AmountDisplay => Amount.ToString("₱#,##0.00");
    public string DateDisplay => TransactionDate.ToString("MM/dd/yyyy");
    public string TypeDisplay => DocumentType switch
    {
        HistoricalDocumentType.CheckVoucher => "Check Voucher",
        HistoricalDocumentType.DepositVoucher => "Deposit Voucher",
        HistoricalDocumentType.PettyCashVoucher => "Petty Cash Voucher",
        HistoricalDocumentType.JournalReference => "Journal Reference",
        _ => "Receipt"
    };
}

public sealed record SaveHistoricalRecordRequest(
    Guid? Id, HistoricalDocumentType DocumentType, string DocumentNumber, DateOnly TransactionDate,
    string Party, string Particulars, string? NicheCode, string? PaymentMethod, string? CheckNumber,
    string? BankName, string? SourceReference, string VerificationStatus, string? Notes,
    IReadOnlyList<HistoricalRecordLine> Lines);

public sealed record HistoricalMonthSummary(
    int Year, int Month, decimal Receipts, decimal Disbursements, decimal Deposits,
    int DraftCount, int ForVerificationCount, int VerifiedCount)
{
    public decimal NetMovement => Receipts - Disbursements;
}

public interface IHistoricalRecordsService
{
    Task<IReadOnlyList<HistoricalRecordEntry>> GetAsync(DateOnly beginning, DateOnly ending, string? search = null, CancellationToken cancellationToken = default);
    Task<Guid> SaveAsync(SaveHistoricalRecordRequest request, AuthenticatedUser user, CancellationToken cancellationToken = default);
    Task SetVerificationStatusAsync(Guid id, string status, AuthenticatedUser user, CancellationToken cancellationToken = default);
    Task<HistoricalMonthSummary> GetMonthSummaryAsync(int year, int month, CancellationToken cancellationToken = default);
}
