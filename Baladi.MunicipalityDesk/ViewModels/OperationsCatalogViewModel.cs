using Baladi.MunicipalityDesk.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class OperationsCatalogViewModel
{
    public IReadOnlyList<Department> Departments { get; init; } = [];
    public IReadOnlyList<Crew> Crews { get; init; } = [];
}
public sealed class EditCrewViewModel
{
    public Crew Crew { get; set; } = new();
    public IReadOnlyList<SelectListItem> Departments { get; set; } = [];
}
