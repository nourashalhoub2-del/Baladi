using Baladi.MunicipalityDesk.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Baladi.MunicipalityDesk.Services;

public sealed class SqlServerHealthCheck : IHealthCheck
{
    private readonly MunicipalityDbContext _db;

    public SqlServerHealthCheck(MunicipalityDbContext db) => _db = db;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Municipality database is reachable.")
                : HealthCheckResult.Unhealthy("Municipality database is not reachable.");
        }
        catch (Exception)
        {
            return HealthCheckResult.Unhealthy("Municipality database health check failed.");
        }
    }
}