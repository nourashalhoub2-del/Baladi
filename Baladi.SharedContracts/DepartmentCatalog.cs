namespace Baladi.SharedContracts;

public static class DepartmentCatalog
{
    public static IReadOnlyList<string> Departments { get; } =
    [
        "Roads and Infrastructure",
        "Sanitation and Waste",
        "Public Lighting",
        "Water and Sewage",
        "General Services"
    ];

    public static string ResolveDepartment(string category) => category switch
    {
        "Pothole" => "Roads and Infrastructure",
        "Noise Complaint" => "General Services",
        "Missed Garbage Collection" => "Sanitation and Waste",
        "Broken Streetlight" => "Public Lighting",
        "Water Leak" => "Water and Sewage",
        _ => "General Services"
    };
}