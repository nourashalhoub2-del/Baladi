using System.Reflection;
using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Services;
using CitizenAssistantController = Baladi.CitizenPortal.Controllers.AssistantController;
using StaffAssistantController = Baladi.MunicipalityDesk.Controllers.AssistantController;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.Tests;

public sealed class AssistantSubmissionTests
{
    [Fact]
    public void Opening_the_ask_address_returns_the_conversation_instead_of_method_not_allowed()
    {
        var citizen = new CitizenAssistantController(null!, new StubCitizen());
        var desk = new StaffAssistantController(null!, new StubStaff());
        Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(citizen.Ask()).ActionName);
        Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(desk.Ask()).ActionName);
        AssertPostOnly(typeof(CitizenAssistantController));
        AssertPostOnly(typeof(StaffAssistantController));
    }

    [Fact]
    public async Task Posting_a_question_keeps_the_answer_in_the_conversation()
    {
        await using var db = NewCitizen();
        var controller = new CitizenAssistantController(db, new StubCitizen());
        SignIn(controller, "citizen-1");

        var posted = await controller.Ask("What is the fee?", CancellationToken.None);
        Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(posted).ActionName);

        var view = Assert.IsType<ViewResult>(await controller.Index(CancellationToken.None));
        var turns = Assert.IsAssignableFrom<IReadOnlyList<AssistantTurn>>(view.Model);
        Assert.Equal(new[] { "user", "assistant" }, turns.Select(item => item.Role));
        Assert.Equal("What is the fee?", turns[0].Text);
        Assert.Contains("/Applications", turns[1].Text, StringComparison.Ordinal);

        Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(await controller.Ask("  ", CancellationToken.None)).ActionName);
        Assert.Equal(2, await db.AssistantTurns.CountAsync());
    }

    [Fact]
    public async Task Staff_post_keeps_the_answer_in_the_conversation()
    {
        await using var db = NewDesk();
        var controller = new StaffAssistantController(db, new StubStaff());
        SignIn(controller, "staff-1");
        var posted = await controller.Ask("How many complaints are open?", CancellationToken.None);
        Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(posted).ActionName);
        var view = Assert.IsType<ViewResult>(await controller.Index(CancellationToken.None));
        var turns = Assert.IsAssignableFrom<IReadOnlyList<Baladi.MunicipalityDesk.Models.AssistantTurn>>(view.Model);
        Assert.Equal(2, turns.Count);
        Assert.Equal("assistant", turns[1].Role);
    }

    [Fact]
    public void Assistant_forms_post_to_ask_with_a_submit_button()
    {
        var citizen = File.ReadAllText(Path.Combine(FindRoot(), "Baladi.CitizenPortal", "Views", "Assistant", "Index.cshtml"));
        var desk = File.ReadAllText(Path.Combine(FindRoot(), "Baladi.MunicipalityDesk", "Views", "Assistant", "Index.cshtml"));
        foreach (var view in new[] { citizen, desk })
        {
            Assert.Contains("asp-controller=\"Assistant\"", view, StringComparison.Ordinal);
            Assert.Contains("asp-action=\"Ask\"", view, StringComparison.Ordinal);
            Assert.Contains("method=\"post\"", view, StringComparison.Ordinal);
            Assert.Contains("AntiForgeryToken", view, StringComparison.Ordinal);
            Assert.Contains("type=\"submit\"", view, StringComparison.Ordinal);
            Assert.DoesNotContain("method=\"get\"", view, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void AssertPostOnly(Type controller)
    {
        var post = controller.GetMethod("Ask", new[] { typeof(string), typeof(CancellationToken) });
        Assert.NotNull(post);
        Assert.NotNull(post!.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        var get = controller.GetMethods().Single(method => method.Name == "Ask" && method.GetParameters().Length == 0);
        Assert.NotNull(get.GetCustomAttribute<HttpGetAttribute>());
    }

    private static void SignIn(Controller controller, string userId)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId) }, "test"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
    }

    private static CitizenDbContext NewCitizen()
    {
        var options = new DbContextOptionsBuilder<CitizenDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return new CitizenDbContext(options);
    }

    private static MunicipalityDbContext NewDesk()
    {
        var options = new DbContextOptionsBuilder<MunicipalityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return new MunicipalityDbContext(options);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Baladi.CitizenPortal"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    private sealed class StubCitizen : ICitizenAssistant
    {
        public Task<(string Text, bool UsedExternalAi)> ReplyAsync(string userId, string question, string? culture, CancellationToken cancellationToken) =>
            Task.FromResult(("Apply with [the form](/Applications).", true));
    }

    private sealed class StubStaff : IStaffAssistant
    {
        public Task<(string Text, bool UsedExternalAi)> ReplyAsync(string userId, bool privileged, string question, CancellationToken cancellationToken) =>
            Task.FromResult(("Three complaints are open.", true));
    }
}
