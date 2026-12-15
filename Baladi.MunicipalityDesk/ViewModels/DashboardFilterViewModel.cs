using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class DashboardFilterViewModel
{
    [DataType(DataType.Date)]
    public DateTime? FromUtc { get; set; }

    [DataType(DataType.Date)]
    public DateTime? ToUtc { get; set; }

  public string? Department { get; set; }

    public string? Category { get; set; }
}