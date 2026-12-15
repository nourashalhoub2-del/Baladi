using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Services;

public static class CasePresentationHelper
{
    public static string PriorityLabel(MunicipalCase item) => item.Priority switch
    {
        CasePriority.Urgent or CasePriority.High => "High",
        CasePriority.Low => "Low",
        _ => "Medium"
    };

    public static string PriorityCss(string priority) => priority switch
    {
        "High" => "baladi-priority-high",
        "Medium" => "baladi-priority-medium",
        _ => "baladi-priority-low"
    };

    public static bool IsUrgent(MunicipalCase item) =>
        PriorityLabel(item) == "High";
}