using System;
using System.Threading;
using System.Threading.Tasks;
using IMS.DAL.Modules.Hostel;
using IMS.Helpers.Constants;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IMS.Services.Modules.Hostel
{
    /// <summary>
    /// Monthly background billing worker that automatically generates monthly rent invoices
    /// and rolls up unbilled student expenses (Mess/Laundry/Electricity/Damage/Fine).
    /// Idempotent per (TenantId, StudentId, YYYY-MM) via UQ_HI_Student_BillingMonth.
    /// </summary>
    public class HostelMonthlyBillingWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<HostelMonthlyBillingWorker> _logger;

        public HostelMonthlyBillingWorker(IServiceScopeFactory scopeFactory, ILogger<HostelMonthlyBillingWorker> logger)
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
                    var now = DateTime.UtcNow;
                    if (now.Day == 1)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var dal = scope.ServiceProvider.GetRequiredService<IHostelDAL>();
                        int generated = await dal.GenerateMonthlyInvoicesAsync(
                            HardcodedMasterData.CurrentTenantId,
                            now.ToString("yyyy-MM"),
                            null,
                            "HostelMonthlyBillingCron");
                        if (generated > 0)
                            _logger.LogInformation("HostelMonthlyBillingWorker generated {Count} monthly invoices for {Month}", generated, now.ToString("yyyy-MM"));
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "HostelMonthlyBillingWorker cycle skipped due to error");
                }

                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
        }
    }
}
