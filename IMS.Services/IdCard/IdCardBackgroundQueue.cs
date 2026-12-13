using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using IMS.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IMS.Services.IdCard
{
    public sealed record IdCardQueueWorkItem(Guid TenantId, Guid BatchId, string VerifyBaseUrl);

    public interface IIdCardBackgroundQueue
    {
        ValueTask EnqueueAsync(IdCardQueueWorkItem item, CancellationToken ct = default);
        ValueTask<IdCardQueueWorkItem> DequeueAsync(CancellationToken ct);
    }

    public class IdCardBackgroundQueue : IIdCardBackgroundQueue
    {
        private readonly Channel<IdCardQueueWorkItem> _channel;

        public IdCardBackgroundQueue()
        {
            _channel = Channel.CreateBounded<IdCardQueueWorkItem>(new BoundedChannelOptions(100)
            {
                FullMode = BoundedChannelFullMode.Wait
            });
        }

        public ValueTask EnqueueAsync(IdCardQueueWorkItem item, CancellationToken ct = default)
            => _channel.Writer.WriteAsync(item, ct);

        public ValueTask<IdCardQueueWorkItem> DequeueAsync(CancellationToken ct)
            => _channel.Reader.ReadAsync(ct);
    }

    public class IdCardBackgroundWorker : BackgroundService
    {
        private readonly IIdCardBackgroundQueue _queue;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<IdCardBackgroundWorker> _logger;

        public IdCardBackgroundWorker(
            IIdCardBackgroundQueue queue,
            IServiceScopeFactory scopeFactory,
            ILogger<IdCardBackgroundWorker> logger)
        {
            _queue = queue;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                IdCardQueueWorkItem? work = null;
                try
                {
                    work = await _queue.DequeueAsync(stoppingToken);
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<IIdCardService>();
                    await service.ProcessQueuedBatchAsync(work.TenantId, work.BatchId, work.VerifyBaseUrl);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error executing queued ID card batch {BatchId}", work?.BatchId);
                }
            }
        }
    }
}
