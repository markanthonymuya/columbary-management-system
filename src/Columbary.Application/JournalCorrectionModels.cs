namespace Columbary.Application;

public sealed record JournalCorrectionItem(Guid JournalId,Guid SourceTransactionId,DateOnly Date,string JournalNumber,
    string NicheCode,string SourceDocument,string Description,decimal Amount,string CurrentDebit,string CurrentCredit,
    string ProposedDebit,string ProposedCredit,string CurrentReference,string ProposedReference,string Reason);

public sealed record JournalCorrectionResult(int CorrectedCount,string SafetyCopyPath);

public interface IJournalCorrectionService
{
    Task<IReadOnlyList<JournalCorrectionItem>> PreviewAsync(CancellationToken cancellationToken=default);
    Task<JournalCorrectionResult> ApplyAsync(IReadOnlyList<JournalCorrectionItem> preview,AuthenticatedUser administrator,
        CancellationToken cancellationToken=default);
}
