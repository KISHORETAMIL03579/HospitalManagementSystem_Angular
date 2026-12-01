using HospitalManagement.Application.Common.Security;

namespace HospitalManagement.Api.Middleware;

/// <summary>
/// Periodically purges expired SQL token revocation and session records while preserving active replay-detection windows.
/// </summary>
public sealed class TokenCleanupHostedService : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TokenCleanupHostedService> _logger;

    public TokenCleanupHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<TokenCleanupHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(CleanupInterval, stoppingToken);

                using var scope = _scopeFactory.CreateScope();
                var revocationService = scope.ServiceProvider.GetRequiredService<ITokenRevocationService>();
                var deleted = await revocationService.CleanupExpiredAsync(stoppingToken);
                if (deleted > 0)
                {
                    _logger.LogInformation("Purged {Count} expired token revocation and session records.", deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Periodic token cleanup encountered a non-fatal error.");
            }
        }
    }
}
