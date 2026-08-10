namespace Columbary.Application;

public sealed record ReportRow(string Column1,string Column2,string Column3,string Column4,string Column5,string Column6);
public sealed record BudgetAccountLine(string AccountCode,string AccountName,string AccountClass,decimal BudgetAmount)
{
    public string BudgetDisplay=>$"₱{BudgetAmount:N2}";
}
public sealed record ReportResult(string Title,DateOnly BeginningDate,DateOnly EndingDate,IReadOnlyList<string> Headers,IReadOnlyList<ReportRow> Rows,decimal TotalDebit,decimal TotalCredit)
{
    public string TotalDebitDisplay=>$"₱{TotalDebit:N2}"; public string TotalCreditDisplay=>$"₱{TotalCredit:N2}";
}
public interface IReportService
{
    Task<ReportResult> GenerateAsync(string reportType,DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<BudgetAccountLine>> GetBudgetAsync(DateOnly beginningDate,DateOnly endingDate,CancellationToken cancellationToken=default);
    Task SaveBudgetAsync(DateOnly beginningDate,DateOnly endingDate,IReadOnlyDictionary<string,decimal> amounts,string recordedBy,CancellationToken cancellationToken=default);
}
