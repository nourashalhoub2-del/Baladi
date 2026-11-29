namespace Baladi.SharedContracts;

public static class PublicContentKinds
{
    public const string Service = "service";
    public const string Announcement = "announcement";
}

public static class AnnouncementKinds
{
    public static readonly string[] All =
    [
        "News",
        "Holiday",
        "RoadClosure",
        "Emergency",
        "PublicWorks",
        "CommunityEvent",
        "ServiceInterruption"
    ];
}