using Baladi.MunicipalityDesk.Controllers;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Baladi.Tests;

public sealed class ComplaintListingTests
{
    [Fact]
    public async Task Paging_shows_remaining_records_and_preserves_global_summary_counts()
    {
        await using var db = NewDatabase();
        var controller = CreateController(db);
        var view = Assert.IsType<ViewResult>(await controller.Index(default, page: 2));
        Assert.Equal(2, Assert.IsType<List<MunicipalCase>>(view.Model).Count);
        Assert.Equal(7, (int)controller.ViewBag.TotalComplaints);
        Assert.Equal(6, (int)controller.ViewBag.FirstItem);
        Assert.Equal(7, (int)controller.ViewBag.LastItem);
        Assert.Equal(2, (int)controller.ViewBag.PageCount);
    }

    [Fact]
    public async Task Filters_search_category_and_clamp_page_to_matching_results()
    {
        await using var db = NewDatabase();
        var controller = CreateController(db);
        var view = Assert.IsType<ViewResult>(await controller.Index(default, search: "Pothole", priority: CasePriority.High, page: 99));
        var rows = Assert.IsType<List<MunicipalCase>>(view.Model);
        Assert.Single(rows);
        Assert.Equal(CasePriority.High, rows[0].Priority);
        Assert.Equal(1, (int)controller.ViewBag.Page);
        Assert.Equal("Pothole", (string)controller.ViewBag.Search);
    }

    private static MunicipalityDbContext NewDatabase()
    {
        var db = new MunicipalityDbContext(new DbContextOptionsBuilder<MunicipalityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        for (var i = 0; i < 7; i++)
            db.Cases.Add(new MunicipalCase
            {
                ReportId = Guid.NewGuid(), CaseNumber = $"BAL-TEST-{i}", Category = i == 0 ? "Pothole" : "Other",
                Description = "Sample complaint", Location = "Sample street", Department = "Roads",
                Priority = i == 0 ? CasePriority.High : CasePriority.Normal
            });
        db.SaveChanges();
        return db;
    }

    private static CasesController CreateController(MunicipalityDbContext db)
    {
        var history = new CaseHistoryService(new CaseHistoryRepository(db));
        var options = Options.Create(new RabbitMqOptions());
        var cases = new CaseService(new CaseRepository(db), db, options, history,
            new NoOpStaffRealtimeNotifier(), NullLogger<CaseService>.Instance);
        return new CasesController(cases, new CaseManagementService(db, history, options), null!, null!, null!, NullLogger<CasesController>.Instance);
    }
}
