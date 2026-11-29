namespace Baladi.SharedContracts;

/// <summary>
/// Starting names for services a municipality may offer.
/// Fees, laws, and required documents are left blank for staff to manage.
/// </summary>
public static class MunicipalServiceCatalog
{
    public sealed record Entry(
        Guid ServiceId,
        string NameEn,
        string NameAr,
        string NameFr,
        string SummaryEn,
        string SummaryAr,
        string SummaryFr,
        int SortOrder);

    private const string SummaryEn =
        "Your municipality sets the steps for this service. Baladi does not list fees or required documents until staff publish them.";

    private const string SummaryAr =
        "تحدد بلديتكم خطوات هذه الخدمة. لا تعرض بلدي الرسوم أو المستندات المطلوبة إلا بعد أن تنشرها الإدارة.";

    private const string SummaryFr =
        "Votre municipalité fixe les étapes de ce service. Baladi n'affiche ni frais ni pièces exigées tant que le personnel ne les publie pas.";

    public static IReadOnlyList<Entry> Entries { get; } =
    [
        Row(1, "Building and renovation permits", "رخص البناء والترميم", "Permis de construction et de rénovation"),
        Row(2, "Occupancy certificates", "شهادات الإشغال", "Certificats d'occupation"),
        Row(3, "Municipal clearance requests", "طلبات براءة الذمة البلدية", "Demandes de quitus municipal"),
        Row(4, "Business permits", "رخص المهن", "Permis d'exploitation"),
        Row(5, "Advertising and signage permits", "رخص الإعلان واللوحات", "Permis d'enseigne et de publicité"),
        Row(6, "Road maintenance", "صيانة الطرق", "Entretien des routes"),
        Row(7, "Waste collection", "جمع النفايات", "Collecte des déchets"),
        Row(8, "Public lighting", "الإنارة العامة", "Éclairage public"),
        Row(9, "Water leakage reports", "الإبلاغ عن تسرب المياه", "Signalement de fuites d'eau"),
        Row(10, "Public parks and spaces", "الحدائق والمساحات العامة", "Parcs et espaces publics"),
        Row(11, "Tree maintenance", "العناية بالأشجار", "Entretien des arbres"),
        Row(12, "Public event permits", "رخص النشاطات العامة", "Permis d'événements publics")
    ];

    private static Entry Row(int order, string english, string arabic, string french) =>
        new(Guid.Parse($"b1a00000-0000-4000-8000-{order:000000000000}"), english, arabic, french, SummaryEn, SummaryAr, SummaryFr, order);
}