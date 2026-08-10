namespace Columbary.Domain;

public abstract record Entity(Guid Id)
{
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid CreatedByUserId { get; init; }
}

public sealed record AppUser(Guid Id) : Entity(Id)
{
    public required string GoogleSubject { get; init; }
    public required string Email { get; init; }
    public required string DisplayName { get; init; }
    public UserRole Role { get; init; }
    public bool IsActive { get; init; } = true;
}

public sealed record Installation(Guid Id) : Entity(Id)
{
    public required Guid OrganizationId { get; init; }
    public required string ComputerName { get; init; }
    public required Guid DatabaseLineageId { get; init; }
    public InstallationState State { get; init; }
    public long LastChangeSequence { get; init; }
    public DateTimeOffset? LastBackupAt { get; init; }
}

public sealed record Niche(Guid Id) : Entity(Id)
{
    public required string NicheCode { get; init; }
    public required string BlockCode { get; init; }
    public int Level { get; init; }
    public int Position { get; init; }
    public int Capacity { get; init; } = 4;
    public NicheStatus Status { get; init; } = NicheStatus.Available;
}

public sealed record Customer(Guid Id) : Entity(Id)
{
    public required string FullName { get; init; }
    public string? ContactNumber { get; init; }
    public string? Email { get; init; }
    public string? Address { get; init; }
    public string? Remarks { get; init; }
}

public sealed record AnnualRate(Guid Id) : Entity(Id)
{
    public int CoverageYear { get; init; }
    public decimal Amount { get; init; }
    public DateOnly AssessmentDate { get; init; }
    public DateOnly DueDate { get; init; }
}

public sealed record AnnualAssessment(Guid Id) : Entity(Id)
{
    public required Guid NicheId { get; init; }
    public int CoverageYear { get; init; }
    public decimal StandardRate { get; init; }
    public decimal AssessedAmount { get; init; }
    public decimal AppliedAdvance { get; init; }
    public decimal Balance => Math.Max(0m, AssessedAmount - AppliedAdvance);
}

public sealed record AdvanceAllocation(Guid Id) : Entity(Id)
{
    public required Guid PaymentTransactionId { get; init; }
    public required Guid NicheId { get; init; }
    public int CoverageYear { get; init; }
    public decimal Amount { get; init; }
    public decimal AcceptedProtectedRate { get; init; }
    public bool IsFullyProtected { get; init; }
}

public sealed record AccountTransaction(Guid Id) : Entity(Id)
{
    public required Guid NicheId { get; init; }
    public TransactionKind Kind { get; init; }
    public DateOnly TransactionDate { get; init; }
    public required string AccountCode { get; init; }
    public decimal Amount { get; init; }
    public string? DocumentNumber { get; init; }
    public string? Description { get; init; }
    public Guid? ReversesTransactionId { get; init; }
}
