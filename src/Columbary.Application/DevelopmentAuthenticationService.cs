using Columbary.Domain;

namespace Columbary.Application;

public sealed class DevelopmentAuthenticationService : IAuthenticationService
{
    public Task<AuthenticatedUser?> SignInAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<AuthenticatedUser?>(new(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "development-google-subject",
            "admin@example.local",
            "Development Administrator",
            UserRole.Administrator));

    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
