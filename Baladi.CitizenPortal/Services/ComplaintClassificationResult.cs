namespace Baladi.CitizenPortal.Services;

public sealed class ComplaintClassificationResult
{
    public required string SuggestedCategory { get; init; }
    public required string SuggestedDepartment { get; init; }
    public required string Summary { get; init; }
    public required bool UsedAi { get; init; }
    public string? ConfidenceNote { get; init; }
}