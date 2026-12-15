using Baladi.MunicipalityDesk.Models;

namespace Baladi.MunicipalityDesk.Services;

// Local status and its pending synchronization event have committed together.
public sealed record UpdateCaseStatusResult(MunicipalCase Case, Guid MessageId);
