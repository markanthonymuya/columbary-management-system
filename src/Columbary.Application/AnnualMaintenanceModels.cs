namespace Columbary.Application;

public sealed record AnnualMaintenanceRow(Guid AssessmentId,string NicheCode,string CustomerName,string? Email,
    int CoverageYear,decimal StandardRate,decimal AssessedAmount,decimal AppliedAdvance,decimal Balance,string Status,bool HasCompletedInurnment)
{
    public string StandardRateDisplay=>StandardRate.ToString("₱#,##0.00");
    public string AssessedDisplay=>AssessedAmount.ToString("₱#,##0.00");
    public string AdvanceDisplay=>AppliedAdvance.ToString("₱#,##0.00");
    public string BalanceDisplay=>Balance.ToString("₱#,##0.00");
    public bool HasBalance=>Balance>0;
    public string NoticeAction=>!HasCompletedInurnment?"No notice — reservation only":string.IsNullOrWhiteSpace(Email)?"Thank in person / update email":HasBalance?"Email reminder available":"Thank-you email available";
}
public sealed record AnnualMaintenanceOverview(int Year,decimal? Rate,DateOnly? DueDate,
    decimal TotalOutstanding,IReadOnlyList<AnnualMaintenanceRow> Rows,IReadOnlyList<AnnualMaintenanceRow>? AllRows=null);
public interface IAnnualMaintenanceRecordsService
{
    Task<AnnualMaintenanceOverview> GetOverviewAsync(int year,CancellationToken cancellationToken=default);
    Task SetRateAndAssessAsync(int year,decimal rate,DateOnly dueDate,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task RecordAdvancePaymentAsync(string nicheCode,int coverageYear,decimal amount,string receiptNumber,AuthenticatedUser user,CancellationToken cancellationToken=default);
}
