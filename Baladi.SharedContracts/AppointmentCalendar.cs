using Baladi.SharedContracts.Messages;

namespace Baladi.SharedContracts;

public sealed record CalendarSlot(DateTimeOffset Start, DateTimeOffset End, int Capacity, int Taken, string Status);

/// <summary>
/// Builds every slot a calendar should show, including times that cannot be booked.
/// Booking validation continues to use <see cref="AppointmentSlots.Build"/>, which omits past and closed times.
/// </summary>
public static class AppointmentCalendar
{
    public const string Available = "Available";
    public const string Booked = "Booked";
    public const string FullyBooked = "FullyBooked";
    public const string Closed = "Closed";
    public const string Blocked = "Blocked";
    public const string Past = "Past";

    public static IReadOnlyList<CalendarSlot> Describe(
        DateOnly date,
        OfficeHourPayload? hours,
        string? closureReason,
        IReadOnlyDictionary<DateTimeOffset, int> activeBookings)
    {
        if (hours is null)
        {
            return [];
        }

        var blocked = closureReason?.Contains("block", StringComparison.OrdinalIgnoreCase) == true;
        if (closureReason is not null || hours.IsClosed || hours.Capacity < 1 || hours.SlotMinutes < 5)
        {
            var start = LebanonTime.ToUtc(date, TimeOnly.MinValue);
            return [new CalendarSlot(start, start.AddDays(1), 0, 0, blocked ? Blocked : Closed)];
        }

        if (!TimeOnly.TryParse(hours.Opens, out var opens) || !TimeOnly.TryParse(hours.Closes, out var closes) || closes <= opens)
        {
            var start = LebanonTime.ToUtc(date, TimeOnly.MinValue);
            return [new CalendarSlot(start, start.AddDays(1), 0, 0, Closed)];
        }

        TimeOnly? breakStart = TimeOnly.TryParse(hours.BreakStarts, out var parsedStart) ? parsedStart : null;
        TimeOnly? breakEnd = TimeOnly.TryParse(hours.BreakEnds, out var parsedEnd) ? parsedEnd : null;
        var slots = new List<CalendarSlot>();
        var now = DateTimeOffset.UtcNow;
        for (var cursor = opens; cursor.AddMinutes(hours.SlotMinutes) <= closes; cursor = cursor.AddMinutes(hours.SlotMinutes))
        {
            var end = cursor.AddMinutes(hours.SlotMinutes);
            var startUtc = LebanonTime.ToUtc(date, cursor);
            var endUtc = LebanonTime.ToUtc(date, end);
            if (breakStart is not null && breakEnd is not null && cursor < breakEnd && end > breakStart)
            {
                slots.Add(new CalendarSlot(startUtc, endUtc, 0, 0, Closed));
                continue;
            }

            if (startUtc <= now)
            {
                slots.Add(new CalendarSlot(startUtc, endUtc, hours.Capacity, 0, Past));
                continue;
            }

            var taken = activeBookings.TryGetValue(startUtc, out var count) ? count : 0;
            var status = taken <= 0 ? Available : taken < hours.Capacity ? Booked : FullyBooked;
            slots.Add(new CalendarSlot(startUtc, endUtc, hours.Capacity, taken, status));
        }

        return slots;
    }
}
