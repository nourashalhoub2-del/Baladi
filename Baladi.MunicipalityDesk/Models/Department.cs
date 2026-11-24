using System.ComponentModel.DataAnnotations;
namespace Baladi.MunicipalityDesk.Models;
public sealed class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Range(1, 8760)] public int DefaultSlaHours { get; set; } = 72;
    public bool IsActive { get; set; } = true;
}
