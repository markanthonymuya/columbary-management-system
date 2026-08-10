using Columbary.Domain;

namespace Columbary.Application;

public sealed record UserAccountItem(Guid Id, string Username, string DisplayName, string Email,
    UserRole Role, bool IsActive, bool CanEditTransactions, bool MustChangePassword, DateTimeOffset? LastLoginUtc);

public sealed record LocalSignInResult(AuthenticatedUser User, bool MustChangePassword);

public interface IUserAccountService
{
    Task EnsureReadyAsync(CancellationToken cancellationToken = default);
    Task<LocalSignInResult?> SignInAsync(string username, string password, CancellationToken cancellationToken = default);
    Task<LocalSignInResult> SignInWithGoogleAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserAccountItem>> GetUsersAsync(AuthenticatedUser actor, CancellationToken cancellationToken = default);
    Task CreateUserAsync(string username, string displayName, string? email, UserRole role, bool canEditTransactions, string temporaryPassword,
        AuthenticatedUser actor, CancellationToken cancellationToken = default);
    Task UpdateUserAsync(Guid userId, string displayName, string? email, UserRole role, bool isActive, bool canEditTransactions,
        AuthenticatedUser actor, CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(Guid userId, string temporaryPassword, AuthenticatedUser actor,
        CancellationToken cancellationToken = default);
    Task ChangeOwnPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default);
}
