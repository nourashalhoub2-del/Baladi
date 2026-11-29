using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts;

namespace Baladi.Tests;

public sealed class AssistantReplyTests
{
    [Fact]
    public void Service_without_appointment_does_not_offer_booking()
    {
        var facts = ServiceFacts.Describe(false, null, null, Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"));
        Assert.False(facts.AppointmentRequired);
        Assert.Null(facts.BookingPath);
        Assert.Contains("not required", facts.AppointmentInstruction, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/Applications", facts.ApplicationPath);
        Assert.False(facts.FeePublished);
        Assert.Contains("has not published", facts.FeeText, StringComparison.OrdinalIgnoreCase);
        Assert.False(facts.DocumentsPublished);
        Assert.Contains("has not published", facts.DocumentsText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Service_that_requires_an_appointment_points_to_booking()
    {
        var id = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
        var facts = ServiceFacts.Describe(true, 12.50m, "USD", id);
        Assert.True(facts.AppointmentRequired);
        Assert.Equal($"/Appointments/Book?serviceId={id:D}", facts.BookingPath);
        Assert.Contains("required", facts.AppointmentInstruction, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Do not invent", facts.AppointmentInstruction, StringComparison.OrdinalIgnoreCase);
        Assert.True(facts.FeePublished);
        Assert.Equal("12.50 USD", facts.FeeText);
        Assert.False(facts.DocumentsPublished);
    }

    [Fact]
    public void Markdown_renders_a_safe_internal_link_and_bold_text()
    {
        var html = AssistantMarkdown.ToHtml("**Civil registry**\n\nApply here: [Open the form](/Applications)\n\n- Bring your question\n- Ask the office");
        Assert.Contains("<strong>Civil registry</strong>", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"/Applications\">Open the form</a>", html, StringComparison.Ordinal);
        Assert.Contains("<ul>", html, StringComparison.Ordinal);
        Assert.Contains("<li>Bring your question</li>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("**", html, StringComparison.Ordinal);
        Assert.DoesNotContain("[Open the form]", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_does_not_link_untrusted_or_script_urls()
    {
        var html = AssistantMarkdown.ToHtml("[External](https://evil.example/phish) and [Script](javascript:alert(1)) <script>alert(1)</script>");
        Assert.DoesNotContain("<a ", html, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript:", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("External", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_allows_a_booking_link_for_a_published_service()
    {
        var id = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
        var path = $"/Appointments/Book?serviceId={id:D}";
        var html = AssistantMarkdown.ToHtml($"[Book]({path})");
        Assert.Contains($"<a href=\"{path}\">Book</a>", html, StringComparison.Ordinal);
        Assert.False(AssistantMarkdown.IsSafeLink("https://evil.example/Appointments/Book"));
        Assert.True(AssistantMarkdown.IsSafeLink("https://localhost/Applications"));
    }
}
