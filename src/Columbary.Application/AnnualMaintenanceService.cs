using Columbary.Domain;

namespace Columbary.Application;

public sealed class AnnualMaintenanceService
{
    public AnnualAssessment Calculate(Guid nicheId, AnnualRate rate, AdvanceAllocation? allocation, Guid userId)
    {
        var standard = Money.RequirePositive(rate.Amount);
        var assessed = allocation is { IsFullyProtected: true }
            ? allocation.AcceptedProtectedRate
            : standard;
        var applied = Math.Min(allocation?.Amount ?? 0m, assessed);

        return new AnnualAssessment(Guid.NewGuid())
        {
            NicheId = nicheId,
            CoverageYear = rate.CoverageYear,
            StandardRate = standard,
            AssessedAmount = assessed,
            AppliedAdvance = applied,
            CreatedByUserId = userId
        };
    }
}
