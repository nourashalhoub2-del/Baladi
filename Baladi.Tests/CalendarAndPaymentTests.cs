using System.Net;
using Baladi.CitizenPortal.Services.Payments;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Ai;
using Baladi.SharedContracts.Messages;

namespace Baladi.Tests;

public sealed class CalendarAndPaymentTests
{
    [Fact]
    public void Calendar_marks_available_booked_full_closed_blocked_and_past()
    {
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var hours = new OfficeHourPayload
        {
            DayOfWeek = (int)date.DayOfWeek,
            Opens = "08:00",
            Closes = "09:00",
            SlotMinutes = 30,
            Capacity = 2
        };
        var first = LebanonTime.ToUtc(date, new TimeOnly(8, 0));
        var slots = AppointmentCalendar.Describe(date, hours, null, new Dictionary<DateTimeOffset, int>
        {
            [first] = 1
        });
        Assert.Contains(slots, slot => slot.Start == first && slot.Status == AppointmentCalendar.Booked);
        var second = LebanonTime.ToUtc(date, new TimeOnly(8, 30));
        Assert.Contains(slots, slot => slot.Start == second && slot.Status == AppointmentCalendar.Available);

        var full = AppointmentCalendar.Describe(date, hours, null, new Dictionary<DateTimeOffset, int> { [first] = 2 });
        Assert.Contains(full, slot => slot.Start == first && slot.Status == AppointmentCalendar.FullyBooked);

        var closed = AppointmentCalendar.Describe(date, hours, "Holiday", new Dictionary<DateTimeOffset, int>());
        Assert.Equal(AppointmentCalendar.Closed, Assert.Single(closed).Status);

        var blocked = AppointmentCalendar.Describe(date, hours, "Blocked for maintenance", new Dictionary<DateTimeOffset, int>());
        Assert.Equal(AppointmentCalendar.Blocked, Assert.Single(blocked).Status);

        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        var pastHours = new OfficeHourPayload
        {
            DayOfWeek = (int)yesterday.DayOfWeek,
            Opens = "08:00",
            Closes = "08:30",
            SlotMinutes = 30,
            Capacity = 1
        };
        Assert.Equal(AppointmentCalendar.Past, Assert.Single(AppointmentCalendar.Describe(yesterday, pastHours, null, new Dictionary<DateTimeOffset, int>())).Status);
    }

    [Fact]
    public void Unknown_utility_reference_does_not_invent_a_balance()
    {
        var provider = new CatalogSandboxProvider(PaymentCategories.Tax, "Tax", Array.Empty<SandboxBillEntry>());
        var inquiry = provider.Inquire("123456");
        Assert.False(inquiry.Found);
        Assert.Null(inquiry.Amount);
        Assert.Equal(PaymentProviderModes.Unavailable, inquiry.Mode);
    }

    [Fact]
    public void Configured_sandbox_bill_is_labelled_as_simulation()
    {
        var provider = new CatalogSandboxProvider(PaymentCategories.Water, "Water", new[]
        {
            new SandboxBillEntry { Category = PaymentCategories.Water, Reference = "SANDBOX-1", Amount = 15m, Currency = "USD" }
        });
        var inquiry = provider.Inquire("SANDBOX-1");
        Assert.True(inquiry.Found);
        Assert.Equal(15m, inquiry.Amount);
        Assert.Equal(PaymentProviderModes.Sandbox, inquiry.Mode);
        Assert.Contains("Sandbox", inquiry.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ai_provider_failure_is_not_reported_as_a_successful_answer()
    {
        using var client = new HttpClient(new FailureHandler());
        var outcome = await MunicipalAiChat.CompleteAsync(
            client,
            new AiChatSettings { Endpoint = "https://example.invalid/v1/chat/completions", ApiKey = "test-key", Model = "gpt-4o-mini", TimeoutSeconds = 5 },
            "system",
            Array.Empty<(string Role, string Text)>(),
            "How do I report a water leak?",
            Array.Empty<AiTool>(),
            (_, _, _) => Task.FromResult("{}"),
            CancellationToken.None);
        Assert.False(outcome.UsedExternalAi);
        Assert.Equal("unavailable", outcome.Failure);
        Assert.Equal(503, outcome.StatusCode);
    }

    [Fact]
    public async Task Invalid_model_is_not_reported_as_a_successful_answer()
    {
        using var client = new HttpClient(new StatusHandler(HttpStatusCode.NotFound,
            """{"error":{"code":404,"message":"models/gemini-2.5-flash is no longer available to new users","status":"NOT_FOUND"}}"""));
        var outcome = await Ask(client);
        Assert.False(outcome.UsedExternalAi);
        Assert.Equal("invalid-model", outcome.Failure);
        Assert.Equal(404, outcome.StatusCode);
        Assert.Contains("no longer available", outcome.ProviderMessage);
    }

    [Fact]
    public async Task Authentication_failure_is_not_reported_as_a_successful_answer()
    {
        using var client = new HttpClient(new StatusHandler(HttpStatusCode.Unauthorized,
            """{"error":{"code":401,"message":"API key not valid","status":"UNAUTHENTICATED"}}"""));
        var outcome = await Ask(client);
        Assert.False(outcome.UsedExternalAi);
        Assert.Equal("authentication", outcome.Failure);
        Assert.Equal(401, outcome.StatusCode);
    }

    [Fact]
    public void Provider_error_text_does_not_keep_a_key()
    {
        var (_, message) = AiProviderError.Describe(401, """{"error":{"message":"rejected Bearer AIzaSyTESTKEY1234567890"}}""");
        Assert.DoesNotContain("AIza", message);
        Assert.Contains("[redacted]", message);
    }

    private static Task<AiChatOutcome> Ask(HttpClient client) => MunicipalAiChat.CompleteAsync(
        client,
        new AiChatSettings { Endpoint = "https://example.invalid/v1/chat/completions", ApiKey = "test-key", Model = "gemini-3.5-flash-lite", TimeoutSeconds = 5 },
        "system",
        Array.Empty<(string Role, string Text)>(),
        "How do I report a water leak?",
        Array.Empty<AiTool>(),
        (_, _, _) => Task.FromResult("{}"),
        CancellationToken.None);

    private sealed class FailureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }

    private sealed class StatusHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        public StatusHandler(HttpStatusCode status, string body) { _status = status; _body = body; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
    }

    [Theory]
    [InlineData("Issued", PaymentEventNames.InvoiceCreated)]
    [InlineData("Paid", PaymentEventNames.PaymentSucceeded)]
    [InlineData("Declined", PaymentEventNames.PaymentFailed)]
    [InlineData("Cancelled", PaymentEventNames.PaymentCancelled)]
    [InlineData("Pending", PaymentEventNames.PaymentInitiated)]
    public void Payment_event_names_match_verified_status(string status, string expected) =>
        Assert.Equal(expected, PaymentEvent.NameForStatus(status));
}
