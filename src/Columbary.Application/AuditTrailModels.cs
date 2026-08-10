namespace Columbary.Application;

public sealed record AuditTrailItem(Guid Id,DateTimeOffset OccurredAt,string UserName,string UserRole,
    string Action,string EntityType,string? EntityId,string? Details,string? ChangePayload)
{
    public string LocalDateTime=>OccurredAt.ToLocalTime().ToString("yyyy-MM-dd hh:mm:ss tt");
}

public sealed record AuditSearchFilter(DateOnly Beginning,DateOnly Ending,string? User,string? Role,
    string? Action,string? EntityType,string? Identifier,string? Keyword);
public sealed record AuditFilterOptions(IReadOnlyList<string> Users,IReadOnlyList<string> Roles,
    IReadOnlyList<string> Actions,IReadOnlyList<string> EntityTypes);
public sealed record AuditConnectedRecord(string RecordType,string Identifier,string Date,string Description,
    string Amount,string Status);

public interface IAuditTrailService
{
    Task<IReadOnlyList<AuditTrailItem>> SearchAsync(AuditSearchFilter filter,
        AuthenticatedUser actor,CancellationToken cancellationToken=default);
    Task<AuditFilterOptions> GetFilterOptionsAsync(AuthenticatedUser actor,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<AuditConnectedRecord>> GetConnectedRecordsAsync(AuditTrailItem item,
        AuthenticatedUser actor,CancellationToken cancellationToken=default);
}
