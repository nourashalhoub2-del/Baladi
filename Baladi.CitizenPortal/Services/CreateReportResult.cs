using Baladi.CitizenPortal.Models;

namespace Baladi.CitizenPortal.Services;

// Local data and its pending synchronization event have committed together.
public sealed record CreateReportResult(Report Report, Guid MessageId, bool IsReplay = false);
