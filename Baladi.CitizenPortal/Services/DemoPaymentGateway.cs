using System.ComponentModel.DataAnnotations;
using Baladi.CitizenPortal.ViewModels;
namespace Baladi.CitizenPortal.Services;
public interface IDemoPaymentGateway
{
    Task<bool> AuthorizeAsync(SimulationOutcome outcome, CancellationToken token);
}
public sealed class DemoPaymentGateway : IDemoPaymentGateway
{
    public Task<bool> AuthorizeAsync(SimulationOutcome outcome, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(outcome)) throw new ValidationException("Invalid simulation choice.");
        return Task.FromResult(outcome == SimulationOutcome.Approved);
    }
}
