namespace Baladi.SharedContracts;

public static class ComplaintCategoryCatalog
{
    public static IReadOnlyList<string> Categories { get; } =
    [
        "Pothole",
        "Noise Complaint",
        "Missed Garbage Collection",
        "Broken Streetlight",
        "Water Leak",
        "Other"
    ];
}