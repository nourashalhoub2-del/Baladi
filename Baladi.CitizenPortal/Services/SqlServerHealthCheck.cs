using Baladi.CitizenPortal.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Baladi.CitizenPortal.Services;

public sealed class SqlServerHealthCheck : IHealthCheck
{
    private readonly CitizenDbContext _db;

    public SqlServerHealthCheck(CitizenDbContext db) => _db = db;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Citizen database is reachable.")
                : HealthCheckResult.Unhealthy("Citizen database is not reachable.");
        }
        catch (Exception)
        {
            return HealthCheckResult.Unhealthy("Citizen database health check failed.");
        }
    }
}