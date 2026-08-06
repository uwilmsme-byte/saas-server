using Hubone.Shared.Dto;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public interface IUsageEventIngestionService
{
    /// <summary>
    /// EventId 기준 idempotent batch ingest. 이미 존재하는 EventId는 다시 반영하지 않고
    /// AlreadyExistedEventIds에만 담는다 — 같은 이벤트가 여러 번 전송돼도 중복 청구되지 않는다.
    /// </summary>
    Task<UsageEventBatchResponse> IngestAsync(Guid tenantId, Guid siteId, Guid deviceId, UsageEventBatchRequest request, CancellationToken ct = default);
}
