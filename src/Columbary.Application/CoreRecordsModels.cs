using Columbary.Domain;

namespace Columbary.Application;

public sealed record DashboardSnapshot(
    int TotalAssignable, int Available, int Reserved, int Acquired,
    int Occupied, int Full, int Scheduled, int AvailableUrnSpaces,
    int Customers, DateTimeOffset? LastBackupAt);

public sealed record OrganizationProfile(Guid Id, string Name, string? Address, string? PhoneNumber,
    string? PreparedBy=null,string? CheckedBy=null,string? ApprovedBy=null,string? LogoBase64=null);
public sealed record ColumbaryBlock(string Code,string Name,int DisplayOrder)
{
    public string DisplayName=>$"Block {Code} — {Name}";
}
public sealed record CreateBlockRequest(string Code,string Name);
public sealed record CreateNicheRequest(string BlockCode,int Position,int Level,int Capacity);

public sealed record NicheListItem(
    Guid Id, string NicheCode, string BlockCode, int Level, int Position,
    int Capacity, int InterredCount, NicheStatus Status, string? CustomerName,
    bool HasAccountForVerification,bool HasOutstandingDue)
{
    public int AvailableSpaces => Math.Max(0, Capacity - InterredCount);
    public string StatusLabel => Status switch
    {
        NicheStatus.AcquiredVacant => "Acquired - Vacant",
        NicheStatus.IntermentScheduled => "Interment Scheduled",
        NicheStatus.UnderMaintenance => "Under Maintenance",
        NicheStatus.OnHold => "On Hold",
        NicheStatus.NonAssignable => "Non-Assignable",
        _ => Status.ToString()
    };
}

public sealed record CustomerListItem(Guid Id, string FullName, string? ContactNumber,
    string? Email, string? Address, string? NicheCode, string? NicheStatus,int InterredCount=0,bool HasOutstandingDue=false)
{
    public string NicheStatusDisplay=>NicheCode is null?"No niche":$"{InterredCount} interred • {NicheStatus}";
    public string PaymentStatus=>HasOutstandingDue?"Has Amount Due":"Fully Paid";
}

public sealed record NicheProfile(
    Guid NicheId, string NicheCode,string BlockName,NicheStatus Status, int Capacity, int InterredCount,
    Guid? CustomerId, string? CustomerName, string? ContactNumber, string? Email,
    string? Address, DateOnly? AcquiredDate, string? CustomerRemarks,
    IReadOnlyList<string> InterredNames, IReadOnlyList<ProfileCompletedInterment> CompletedInterments,
    IReadOnlyList<ProfileIntermentSchedule> ScheduledInterments);

public sealed record ProfileCompletedInterment(string InterredName, DateOnly IntermentDate)
{
    public string Display => $"{IntermentDate:MMMM d, yyyy} — {InterredName}";
}

public sealed record ProfileIntermentSchedule(string InterredName, DateOnly ScheduledDate, TimeOnly? ScheduledTime, string? Remarks)
{
    public string Display => $"{ScheduledDate:MMMM d, yyyy}{(ScheduledTime is null?"":$" at {ScheduledTime:h:mm tt}")} — {InterredName}";
}

public sealed record ScheduledIntermentItem(Guid Id, string NicheCode, string InterredName,
    DateOnly ScheduledDate, TimeOnly? ScheduledTime, string? CustomerName, string Status)
{
    public string ScheduledTimeDisplay=>ScheduledTime?.ToString("h:mm tt")??"—";
    public DateTime ScheduledAt=>ScheduledDate.ToDateTime(ScheduledTime??TimeOnly.MinValue);
}
public sealed record IntermentRecordItem(Guid Id,string NicheCode,string InterredName,DateOnly? ScheduledDate,
    TimeOnly? ScheduledTime,DateOnly? IntermentDate,string? Remarks,string? CustomerName)
{public string Status=>IntermentDate is not null?"Interred":ScheduledDate is not null?"Scheduled":"Recorded";}
public sealed record UpdateIntermentRequest(Guid Id,string InterredName,DateOnly? ScheduledDate,TimeOnly? ScheduledTime,DateOnly? IntermentDate,string? Remarks);

public sealed record NewCustomerRequest(string FullName, string? ContactNumber,
    string? Email, string? Address, string NicheCode, DateOnly AcquiredDate, string? Remarks);

public sealed record UpdateCustomerRequest(Guid CustomerId, string FullName, string? ContactNumber,
    string? Email, string? Address, string? Remarks);

public sealed record NewIntermentRequest(string NicheCode, string InterredName,
    DateOnly? ScheduledDate, TimeOnly? ScheduledTime, DateOnly? IntermentDate, string? Remarks);

public interface ICoreRecordsService
{
    Task EnsureFirstRunAsync(AuthenticatedUser user, CancellationToken cancellationToken = default);
    Task<DashboardSnapshot> GetDashboardAsync(CancellationToken cancellationToken = default);
    Task<OrganizationProfile> GetOrganizationAsync(CancellationToken cancellationToken = default);
    Task UpdateOrganizationAsync(string name, string? address, string? phoneNumber, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task UpdateOrganizationSignatoriesAsync(string name,string? address,string? phoneNumber,string? preparedBy,
        string? checkedBy,string? approvedBy,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task UpdateOrganizationLogoAsync(string? logoBase64,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<ColumbaryBlock>> GetBlocksAsync(CancellationToken cancellationToken = default);
    Task CreateBlockAsync(CreateBlockRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task RenameBlockAsync(string blockCode,string newName,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task CreateNicheAsync(CreateNicheRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeleteNicheAsync(string nicheCode,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeleteBlockAsync(string blockCode,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<NicheListItem>> GetNichesAsync(string blockCode, string? search = null,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetAvailableNicheCodesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetAssignedNicheCodesAsync(CancellationToken cancellationToken = default);
    Task<NicheProfile> GetNicheProfileAsync(string nicheCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ScheduledIntermentItem>> GetScheduledIntermentsAsync(
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<IntermentRecordItem>> GetIntermentRecordsAsync(string? search=null,CancellationToken cancellationToken=default);
    Task UpdateIntermentAsync(UpdateIntermentRequest request,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task DeleteIntermentAsync(Guid intermentId,string reason,AuthenticatedUser user,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<CustomerListItem>> SearchCustomersAsync(string? search,
        CancellationToken cancellationToken = default);
    Task<Guid> CreateCustomerAndAssignAsync(NewCustomerRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task UpdateCustomerAsync(UpdateCustomerRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task RemoveNicheAssignmentAsync(string nicheCode, string reason, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task<Guid> RecordIntermentAsync(NewIntermentRequest request, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task SetStructuralAvailabilityAsync(string nicheCode, bool nonAssignable, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
    Task CompleteScheduledIntermentAsync(Guid intermentId, DateOnly actualDate, AuthenticatedUser user,
        CancellationToken cancellationToken = default);
}
