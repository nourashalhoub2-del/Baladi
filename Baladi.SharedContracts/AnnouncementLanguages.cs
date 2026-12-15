namespace Baladi.SharedContracts;

public static class AnnouncementLanguages
{
    public static bool IsVisible(bool isPublished, bool english, bool arabic, bool french, string? culture)
    {
        if (!isPublished)
        {
            return false;
        }

        return culture switch
        {
            "ar" => arabic,
            "fr" => french,
            _ => english
        };
    }

    public static IReadOnlyList<string> OtherPublishedLanguages(
        bool english, bool arabic, bool french, string? culture)
    {
        var names = new List<string>();
        if (culture != "en" && english)
        {
            names.Add(culture == "ar" ? "الإنجليزية" : culture == "fr" ? "anglais" : "English");
        }

        if (culture != "ar" && arabic)
        {
            names.Add(culture == "fr" ? "arabe" : "Arabic");
        }

        if (culture != "fr" && french)
        {
            names.Add(culture == "ar" ? "الفرنسية" : "French");
        }

        return names;
    }
}