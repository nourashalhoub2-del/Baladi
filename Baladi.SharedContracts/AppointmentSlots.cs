using Baladi.SharedContracts.Messages;

namespace Baladi.SharedContracts;

public static class AppointmentSlots
{
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> Build(
        DateOnly date, OfficeHourPayload hours, IEnumerable<DateOnly> closedDates)
    {
        if (hours.IsClosed || hours.Capacity < 1 || hours.SlotMinutes < 5 || closedDates.Contains(date))
        {
            return [];
        }

        if ((int)date.DayOfWeek != hours.DayOfWeek)
        {
            return [];
        }

        if (!TimeOnly.TryParse(hours.Opens, out var opens) || !TimeOnly.TryParse(hours.Closes, out var closes) || closes <= opens)
        {
            return [];
        }

        TimeOnly? breakStart = TimeOnly.TryParse(hours.BreakStarts, out var parsedStart) ? parsedStart : null;
        TimeOnly? breakEnd = TimeOnly.TryParse(hours.BreakEnds, out var parsedEnd) ? parsedEnd : null;
        var slots = new List<(DateTimeOffset Start, DateTimeOffset End)>();
        for (var cursor = opens; cursor.AddMinutes(hours.SlotMinutes) <= closes; cursor = cursor.AddMinutes(hours.SlotMinutes))
        {
            var end = cursor.AddMinutes(hours.SlotMinutes);
            if (breakStart is not null && breakEnd is not null && cursor < breakEnd && end > breakStart)
            {
                continue;
            }

            var startUtc = LebanonTime.ToUtc(date, cursor);
            if (startUtc <= DateTimeOffset.UtcNow)
            {
                continue;
            }

            slots.Add((startUtc, LebanonTime.ToUtc(date, end)));
        }

        return slots;
    }
}