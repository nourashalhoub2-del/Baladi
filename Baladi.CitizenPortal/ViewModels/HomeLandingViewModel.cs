using Baladi.CitizenPortal.Models;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class HomeLandingViewModel
{
    public int TotalComplaints { get; init; }
    public int ResolvedCount { get; init; }
    public int ActiveCount { get; init; }
    public int RegisteredCitizens { get; init; }
    public IReadOnlyList<CategoryStatItem> TopCategories { get; init; } = [];
    public IReadOnlyList<PublicServiceItem> Services { get; init; } = [];
    public IReadOnlyList<PublicAnnouncementItem> Announcements { get; init; } = [];
    public IReadOnlyList<string> AnnouncementsInOtherLanguages { get; init; } = [];
}

public sealed class CategoryStatItem
{
    public string Name { get; init; } = string.Empty;
    public int Count { get; init; }
}