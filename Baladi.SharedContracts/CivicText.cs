namespace Baladi.SharedContracts;

public static class CivicText
{
    public static string Choose(string? english, string? arabic, string? french, string? culture)
    {
        if (culture == "ar" && !string.IsNullOrWhiteSpace(arabic))
        {
            return arabic;
        }

        if (culture == "fr" && !string.IsNullOrWhiteSpace(french))
        {
            return french;
        }

        if (!string.IsNullOrWhiteSpace(english))
        {
            return english;
        }

        return arabic ?? french ?? string.Empty;
    }
}