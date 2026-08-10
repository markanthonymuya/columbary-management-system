using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class SqliteDocumentSequenceRepository(string databasePath) : IDocumentSequenceRepository
{
    public Task<long> PeekNextAsync(DocumentType type, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var database = NativeSqliteDatabase.Open(databasePath);
        return Task.FromResult(database.QueryInt64(
            "SELECT next_value FROM document_sequences WHERE document_type = ?1", (int)type));
    }

    public Task ReserveAsync(DocumentType type, long expectedNext, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var database = NativeSqliteDatabase.Open(databasePath);
        database.Execute(
            "UPDATE document_sequences SET next_value = ?1, updated_utc = CURRENT_TIMESTAMP WHERE document_type = ?2 AND next_value < ?1",
            expectedNext, (int)type);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(DocumentType type, string number, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var database = NativeSqliteDatabase.Open(databasePath);
        var exists = database.QueryInt64(
            "SELECT EXISTS(SELECT 1 FROM account_transactions WHERE document_type = ?1 AND document_number = ?2)",
            (int)type, number);
        return Task.FromResult(exists == 1);
    }
}
