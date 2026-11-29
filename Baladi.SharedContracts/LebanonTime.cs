namespace Baladi.SharedContracts;

public static class LebanonTime
{
    public static TimeZoneInfo Zone { get; } = Resolve();

    public static DateTime ToLocal(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, Zone).DateTime;

    public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        var offset = Zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static string Format(DateTimeOffset utc, string? culture)
    {
        var local = ToLocal(utc);
        var label = culture switch
        {
            "ar" => "بتوقيت لبنان",
            "fr" => "heure du Liban",
            _ => "Lebanon time"
        };
        return $"{local:yyyy-MM-dd HH:mm} ({label})";
    }

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Asia/Beirut", "Middle East Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.Utc;
    }
}