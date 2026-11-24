using System.ComponentModel.DataAnnotations;
namespace Baladi.MunicipalityDesk.Models;
public sealed class Crew
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [Required, StringLength(100)] public string Name { get; set; } = "";
    public Guid DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
}
