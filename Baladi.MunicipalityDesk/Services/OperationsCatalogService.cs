using System.ComponentModel.DataAnnotations;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Services;
public sealed class OperationsCatalogService(MunicipalityDbContext db)
{
    public async Task<OperationsCatalogViewModel> ListAsync(CancellationToken token) => new()
    {
        Departments = await db.Departments.AsNoTracking().OrderBy(x => x.Name).ToListAsync(token),
        Crews = await db.Crews.AsNoTracking().OrderBy(x => x.Name).ToListAsync(token)
    };
    public Task<Department?> DepartmentAsync(Guid id, CancellationToken token) => db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
    public Task<Crew?> CrewAsync(Guid id, CancellationToken token) => db.Crews.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
    public async Task SaveDepartmentAsync(Department input, CancellationToken token)
    {
        input.Name = input.Name?.Trim() ?? "";
        Validator.ValidateObject(input, new ValidationContext(input), true);
        if (await db.Departments.AnyAsync(x => x.Id != input.Id && x.Name == input.Name, token))
            throw new ValidationException("A department with this name already exists.");
        var item = await db.Departments.FindAsync([input.Id], token);
        if (item is null) db.Departments.Add(input);
        else { item.Name = input.Name; item.DefaultSlaHours = input.DefaultSlaHours; item.IsActive = input.IsActive; }
        await db.SaveChangesAsync(token);
    }
    public async Task SaveCrewAsync(Crew input, CancellationToken token)
    {
        input.Name = input.Name?.Trim() ?? "";
        Validator.ValidateObject(input, new ValidationContext(input), true);
        if (!await db.Departments.AnyAsync(x => x.Id == input.DepartmentId && x.IsActive, token))
            throw new ValidationException("Select an active department.");
        if (await db.Crews.AnyAsync(x => x.Id != input.Id && x.DepartmentId == input.DepartmentId && x.Name == input.Name, token))
            throw new ValidationException("A crew with this name already exists in this department.");
        var item = await db.Crews.FindAsync([input.Id], token);
        if (item is null) db.Crews.Add(input);
        else
        {
            if (item.DepartmentId != input.DepartmentId && await db.Cases.AnyAsync(x => x.CrewId == item.Id, token))
                throw new ValidationException("This crew has case history. Create a new crew to move work to another department.");
            item.Name = input.Name; item.DepartmentId = input.DepartmentId; item.IsActive = input.IsActive;
        }
        await db.SaveChangesAsync(token);
    }
    public async Task DeleteDepartmentAsync(Guid id, CancellationToken token)
    {
        if (await db.Crews.AnyAsync(x => x.DepartmentId == id, token) || await db.Cases.AnyAsync(x => x.DepartmentId == id, token))
            throw new ValidationException("Department is in use. Deactivate it instead.");
        var item = await db.Departments.FindAsync([id], token) ?? throw new KeyNotFoundException();
        db.Departments.Remove(item); await db.SaveChangesAsync(token);
    }
    public async Task DeleteCrewAsync(Guid id, CancellationToken token)
    {
        if (await db.Cases.AnyAsync(x => x.CrewId == id, token)) throw new ValidationException("Crew is in use. Deactivate it instead.");
        var item = await db.Crews.FindAsync([id], token) ?? throw new KeyNotFoundException();
        db.Crews.Remove(item); await db.SaveChangesAsync(token);
    }
}
