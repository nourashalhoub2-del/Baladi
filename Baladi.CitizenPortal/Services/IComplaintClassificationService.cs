namespace Baladi.CitizenPortal.Services;

public interface IComplaintClassificationService
{
    Task<ComplaintClassificationResult> ClassifyAsync(string description, string? currentCategory,
        CancellationToken cancellationToken = default);
}