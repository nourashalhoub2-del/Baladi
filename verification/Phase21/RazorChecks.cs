using System.Reflection;
using System.Security.Claims;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

static class RazorChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        await using var municipal = Build(typeof(Baladi.MunicipalityDesk.Controllers.CasesController).Assembly, "Baladi.MunicipalityDesk");
        var html = await Render(municipal, "/Views/Cases/Manage.cshtml", new ManageCaseViewModel
        { ReportId = Guid.NewGuid(), CaseNumber = "BAL-TEST", ExpectedVersion = 1 }, "Cases", "Manage");
        check(html.Contains("name=\"ExpectedVersion\"") && html.Contains("name=\"CrewId\"")
            && html.Contains("name=\"ScheduledForUtc\"") && html.Contains("__RequestVerificationToken"),
            "Manage Razor view renders assignment fields and anti-forgery token");
        html = await Render(municipal, "/Views/Operations/Department.cshtml", new Department { Name = "Roads" }, "Operations", "Department");
        check(html.Contains("DefaultSlaHours") && html.Contains("Roads"), "Department Razor form renders");
        html = await Render(municipal, "/Views/Operations/Crew.cshtml", new EditCrewViewModel(), "Operations", "Crew");
        check(html.Contains("Crew.DepartmentId"), "Crew Razor form renders department selection");
        html = await Render(municipal, "/Views/Operations/Index.cshtml", new OperationsCatalogViewModel
        { Departments = [new Department { Name = "Roads" }] }, "Operations", "Index");
        check(html.Contains("DeleteDepartment") && html.Contains("Roads"), "Operations catalog renders actions");
        var managedCase = new MunicipalCase
        {
            ReportId = Guid.NewGuid(), CaseNumber = "BAL-RENDER", Category = "Pothole", Description = "Problem",
            Location = "Street", DepartmentName = "Roads", CrewName = "Road crew", SlaDueAtUtc = DateTimeOffset.UtcNow.AddHours(-1),
            PhotoContent = [1]
        };
        html = await Render(municipal, "/Views/Cases/Details.cshtml", new CaseDetailsViewModel { Case = managedCase }, "Cases", "Details");
        check(html.Contains("Road crew") && html.Contains("Overdue") && html.Contains("Citizen-submitted photo"),
            "Municipal details renders assignment, SLA and protected photo reference");
        html = await Render(municipal, "/Views/Cases/Index.cshtml", new List<MunicipalCase> { managedCase }, "Cases", "Index");
        check(html.Contains("overdueOnly") && html.Contains("BAL-RENDER"), "Case list renders filtering controls and cases");
        await using var citizen = Build(typeof(Baladi.CitizenPortal.Controllers.ReportsController).Assembly, "Baladi.CitizenPortal");
        html = await Render(citizen, "/Views/Reports/Create.cshtml", new Baladi.CitizenPortal.ViewModels.CreateReportViewModel(), "Reports", "Create");
        check(html.Contains("multipart/form-data") && html.Contains("name=\"Photo\""), "Citizen Razor form supports photo upload");
        html = await Render(citizen, "/Views/Reports/Details.cshtml", new Baladi.CitizenPortal.Models.Report
        { ReportId = Guid.NewGuid(), CaseNumber = "BAL-RENDER", Category = "Pothole", Description = "Problem", Location = "Street",
            DepartmentName = "Roads", CrewName = "Road crew", PhotoContent = [1] }, "Reports", "Details");
        check(html.Contains("Road crew") && html.Contains("Photo attached to your report"), "Citizen details renders follow-up and photo reference");
    }
    private static WebApplication Build(Assembly assembly, string folder)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        { ApplicationName = assembly.GetName().Name, ContentRootPath = Path.GetFullPath(folder), EnvironmentName = "Development" });
        builder.Services.AddControllersWithViews().AddApplicationPart(assembly);
        builder.Services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        return builder.Build();
    }
    private static async Task<string> Render(WebApplication app, string path, object model, string controller, string action)
    {
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "http"; http.Request.Host = new HostString("localhost");
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test admin"),
            new Claim(ClaimTypes.Role, "Admin")], "test"));
        var routes = new RouteData();
        routes.Values["controller"] = controller; routes.Values["action"] = action;
        routes.Routers.Add(new Route(new RouteHandler(_ => Task.CompletedTask), "{controller}/{action}/{id?}",
            scope.ServiceProvider.GetRequiredService<IInlineConstraintResolver>()));
        var context = new ActionContext(http, routes, new ActionDescriptor { RouteValues = new Dictionary<string, string?>
        { ["controller"] = controller, ["action"] = action } });
        var found = scope.ServiceProvider.GetRequiredService<IRazorViewEngine>().GetView(null, path, true);
        if (!found.Success) throw new Exception("View not found: " + path);
        using var output = new StringWriter();
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        if (controller == "Cases" && action == "Index") data["Departments"] = new List<SelectListItem>();
        var temp = new TempDataDictionary(http, scope.ServiceProvider.GetRequiredService<ITempDataProvider>());
        var viewContext = new ViewContext(context, found.View, data, temp, output, new HtmlHelperOptions());
        await found.View.RenderAsync(viewContext);
        return output.ToString();
    }
}
