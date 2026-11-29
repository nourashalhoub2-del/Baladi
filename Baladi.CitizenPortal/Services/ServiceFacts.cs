namespace Baladi.CitizenPortal.Services;

public sealed record ServiceFacts(
    bool AppointmentRequired,
    string AppointmentInstruction,
    string? BookingPath,
    string ApplicationPath,
    bool FeePublished,
    string FeeText,
    bool DocumentsPublished,
    string DocumentsText)
{
    public static ServiceFacts Describe(bool requiresAppointment, decimal? feeAmount, string? feeCurrency, Guid serviceId)
    {
        var feePublished = feeAmount is not null && !string.IsNullOrWhiteSpace(feeCurrency);
        return new ServiceFacts(
            requiresAppointment,
            requiresAppointment
                ? "An appointment is required. Explain how to book it from bookingLink. Do not invent available days or times."
                : "An appointment is not required. Do not recommend booking one as a requirement.",
            requiresAppointment ? $"/Appointments/Book?serviceId={serviceId:D}" : null,
            "/Applications",
            feePublished,
            feePublished
                ? $"{feeAmount:0.00} {feeCurrency}"
                : "The municipality has not published a fee yet.",
            false,
            "The municipality has not published the required documents yet.");
    }
}
