namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class DepartmentSummaryViewModel
{
    public required string Name { get; init; }
    public int TotalCases { get; init; }
    public int OpenCases { get; init; }
}