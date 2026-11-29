namespace Baladi.SharedContracts;

/// <summary>
/// Official Lebanese governorates and districts. Towns are not listed here;
/// a town or neighborhood is shown only when a geocoder returns it.
/// </summary>
public static class LebanonGeography
{
    public sealed record PlaceName(string English, string Arabic, string French);

    public sealed record District(PlaceName Name);

    public sealed record Governorate(PlaceName Name, IReadOnlyList<District> Districts);

    public static IReadOnlyList<Governorate> Governorates { get; } =
    [
        Gov("Beirut", "بيروت", "Beyrouth", Dist("Beirut", "بيروت", "Beyrouth")),
        Gov("Mount Lebanon", "جبل لبنان", "Mont-Liban",
            Dist("Baabda", "بعبدا", "Baabda"),
            Dist("Aley", "عاليه", "Aley"),
            Dist("Matn", "المتن", "Metn"),
            Dist("Chouf", "الشوف", "Chouf")),
        Gov("Keserwan-Jbeil", "كسروان جبيل", "Kesrouan-Jbeil",
            Dist("Keserwan", "كسروان", "Kesrouan"),
            Dist("Jbeil", "جبيل", "Jbeil")),
        Gov("North Lebanon", "شمال لبنان", "Liban-Nord",
            Dist("Tripoli", "طرابلس", "Tripoli"),
            Dist("Zgharta", "زغرتا", "Zghorta"),
            Dist("Bsharri", "بشري", "Bcharré"),
            Dist("Batroun", "البترون", "Batroun"),
            Dist("Koura", "الكورة", "Koura"),
            Dist("Minieh-Danniyeh", "المنية الضنية", "Minié-Danniyé")),
        Gov("Akkar", "عكار", "Akkar", Dist("Akkar", "عكار", "Akkar")),
        Gov("Beqaa", "البقاع", "Béqaa",
            Dist("Zahle", "زحلة", "Zahlé"),
            Dist("West Beqaa", "البقاع الغربي", "Béqaa-Ouest"),
            Dist("Rashaya", "راشيا", "Rachaya")),
        Gov("Baalbek-Hermel", "بعلبك الهرمل", "Baalbek-Hermel",
            Dist("Baalbek", "بعلبك", "Baalbek"),
            Dist("Hermel", "الهرمل", "Hermel")),
        Gov("South Lebanon", "جنوب لبنان", "Liban-Sud",
            Dist("Sidon", "صيدا", "Saïda"),
            Dist("Jezzine", "جزين", "Jezzine"),
            Dist("Tyre", "صور", "Tyr")),
        Gov("Nabatieh", "النبطية", "Nabatieh",
            Dist("Nabatieh", "النبطية", "Nabatieh"),
            Dist("Marjayoun", "مرجعيون", "Marjayoun"),
            Dist("Hasbaya", "حاصبيا", "Hasbaya"),
            Dist("Bint Jbeil", "بنت جبيل", "Bint Jbeil"))
    ];

    public static (Governorate Governorate, District? District)? Match(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return null;
        }

        Governorate? governorate = null;
        District? district = null;
        foreach (var candidate in Governorates)
        {
            if (ContainsName(location, candidate.Name))
            {
                governorate = candidate;
            }

            foreach (var area in candidate.Districts)
            {
                if (ContainsName(location, area.Name))
                {
                    district = area;
                    governorate ??= candidate;
                }
            }
        }

        return governorate is null ? null : (governorate, district);
    }

    public static string Label(PlaceName name, string? culture)
    {
        return culture switch
        {
            "ar" => name.Arabic,
            "fr" => name.French,
            _ => name.English
        };
    }

    private static bool ContainsName(string location, PlaceName name) =>
        location.Contains(name.English, StringComparison.OrdinalIgnoreCase)
        || location.Contains(name.Arabic, StringComparison.Ordinal)
        || location.Contains(name.French, StringComparison.OrdinalIgnoreCase);

    private static Governorate Gov(string english, string arabic, string french, params District[] districts) =>
        new(new PlaceName(english, arabic, french), districts);

    private static District Dist(string english, string arabic, string french) =>
        new(new PlaceName(english, arabic, french));
}