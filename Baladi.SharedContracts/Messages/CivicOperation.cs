namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Operational event between the citizen portal and the municipality desk.
/// ReportId is the subject id so the existing publisher can set the correlation id.
/// </summary>
public sealed class CivicOperation
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string Kind { get; init; }
    public required long Version { get; init; }
    public required string Payload { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}

public static class CivicOperationKinds
{
    public const string Payment = "payment";
    public const string AppointmentRequest = "appointment-request";
    public const string AppointmentDecision = "appointment-decision";
    public const string Application = "application";
    public const string ApplicationUpdate = "application-update";
    public const string Schedule = "schedule";
}