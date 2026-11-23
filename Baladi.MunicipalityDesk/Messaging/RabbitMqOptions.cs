using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.Messaging;

public class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required]
    public string HostName { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; }

    [Required]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Set RabbitMq:Password in local User Secrets or environment variables.")]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string VirtualHost { get; set; } = string.Empty;

    [Required]
    public string ExchangeName { get; set; } = string.Empty;

    [Required]
    public string MunicipalityQueue { get; set; } = string.Empty;

    [Required]
    public string CitizenQueue { get; set; } = string.Empty;

    [Required]
    public string ReportCreatedRoutingKey { get; set; } = string.Empty;

    [Required]
    public string CaseStatusChangedRoutingKey { get; set; } = string.Empty;

    [Required]
    public string ReportDetailsChangedRoutingKey { get; set; } = string.Empty;

    [Required]
    public string ReportCancelledRoutingKey { get; set; } = string.Empty;
}
