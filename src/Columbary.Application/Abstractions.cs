using Columbary.Domain;

namespace Columbary.Application;

public sealed record AuthenticatedUser(Guid UserId, string GoogleSubject, string Email, string DisplayName, UserRole Role,
    bool CanEditTransactions = true);

public interface IAuthenticationService
{
    Task<AuthenticatedUser?> SignInAsync(CancellationToken cancellationToken = default);
    Task SignOutAsync(CancellationToken cancellationToken = default);
}

public interface IDocumentSequenceRepository
{
    Task<long> PeekNextAsync(DocumentType type, CancellationToken cancellationToken = default);
    Task ReserveAsync(DocumentType type, long expectedNext, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(DocumentType type, string number, CancellationToken cancellationToken = default);
}

public interface IAuditWriter
{
    Task WriteAsync(Guid userId, string action, string entityType, Guid? entityId, string? reason,
        CancellationToken cancellationToken = default);
}

public interface IBackupService
{
    Task<BackupReceipt> CreateVerifiedBackupAsync(string destinationDirectory, Guid userId,
        CancellationToken cancellationToken = default);
    Task<RestoreReceipt> RestoreVerifiedBackupAsync(string backupFile,
        CancellationToken cancellationToken = default);
}

public sealed record BackupReceipt(string FilePath, string Sha256, DateTimeOffset CreatedAt, long ChangeSequence);
public sealed record RestoreReceipt(DateTimeOffset BackupCreatedAt, string SourceComputer, long ChangeSequence,
    string SafetyCopyPath);
