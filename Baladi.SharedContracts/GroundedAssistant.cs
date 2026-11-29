namespace Baladi.SharedContracts;

public static class GroundedAssistant
{
    public static string Answer(string question, string facts, string? culture)
    {
        var text = question.Trim();
        var lower = text.ToLowerInvariant();
        var asksDocuments = Contains(lower, "document", "required", "مستند", "أوراق", "pièce", "piece", "document requis");
        var asksFee = Contains(lower, "fee", "pay", "invoice", "cost", "رسم", "دفع", "فاتورة", "frais", "payer", "facture");
        var asksAppointment = Contains(lower, "appointment", "book", "موعد", "حجز", "rendez");
        var asksComplaint = Contains(lower, "complaint", "under review", "status", "شكوى", "بلاغ", "plainte", "statut");
        var asksHours = Contains(lower, "hour", "open", "office", "ساعة", "دوام", "مكتب", "horaire", "bureau");
        var asksAnnouncement = Contains(lower, "announcement", "news", "holiday", "إعلان", "خبر", "annonce");
        var asksService = Contains(lower, "service", "permit", "خدمة", "رخص", "permis");

        var lead = culture switch
        {
            "ar" => "هذه الإجابة مأخوذة من السجلات المنشورة في بلدي فقط.",
            "fr" => "Cette réponse utilise uniquement les données publiées dans Baladi.",
            _ => "This answer uses only information published in Baladi."
        };

        var missing = culture switch
        {
            "ar" => "البلدية لم تنشر هذه المعلومة. راجع مكتب البلدية أو أحد الموظفين.",
            "fr" => "La municipalité n'a pas publié cette information. Adressez-vous au bureau municipal ou à un agent.",
            _ => "The municipality has not published that information. Contact the municipal office or a staff member."
        };

        if (asksDocuments)
        {
            return lead + " " + missing + "\n" + facts;
        }

        if (string.IsNullOrWhiteSpace(facts))
        {
            return lead + " " + missing;
        }

        if (asksFee || asksAppointment || asksComplaint || asksHours || asksAnnouncement || asksService || text.Length > 0)
        {
            return lead + "\n" + facts;
        }

        return lead + " " + missing;
    }

    private static bool Contains(string text, params string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
}