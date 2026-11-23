namespace Baladi.MunicipalityDesk.Models;

public static class CaseHistoryEventTypes
{
    public const string CaseReceived = "CaseReceived";
    public const string StatusChanged = "StatusChanged";
    public const string DetailsChangedByCitizen = "DetailsChangedByCitizen";
    public const string CancelledByCitizen = "CancelledByCitizen";
    public const string NoteAdded = "NoteAdded";
}