using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.Shared.Dto;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed record CreateRemoteActionInput(
    Guid TenantId, Guid DeviceId, RemoteActionCode ActionCode, string RequestedByAdminId,
    string? ParametersJson, Guid? IncidentId);

/// <summary>
/// 5개 허용된 RemoteActionCode만 다룬다. ActionCode가 enum이라 그 밖의 문자열로는 애초에
/// 요청 자체를 만들 수 없다 — "shell.execute" 같은 임의 명령은 이 서비스의 시야에 존재하지 않는다.
/// </summary>
public interface IRemoteActionService
{
    Task<RemoteActionRequest> CreateAsync(CreateRemoteActionInput input, CancellationToken ct = default);

    Task<List<RemoteActionRequest>> GetPendingForDeviceAsync(Guid tenantId, Guid deviceId, CancellationToken ct = default);

    Task<RemoteActionRequest> ReportStatusAsync(
        Guid tenantId, Guid deviceId, Guid actionId, RemoteActionStatus newStatus,
        string? decidedBy, string? rejectionReason, string? failureCode, CancellationToken ct = default);

    Task<RemoteActionCompleteResponse> CompleteAsync(
        Guid tenantId, Guid deviceId, Guid actionId, RemoteActionCompleteRequest request, CancellationToken ct = default);

    Task<RemoteActionRequest?> CancelAsync(Guid tenantId, Guid actionId, string cancelledBy, CancellationToken ct = default);

    Task<int> ExpireStaleAsync(CancellationToken ct = default);

    Task<List<RemoteActionRequest>> ListAsync(Guid tenantId, Guid? deviceId, CancellationToken ct = default);
    Task<RemoteActionRequest?> GetAsync(Guid tenantId, Guid actionId, CancellationToken ct = default);
}

public sealed class RemoteActionNotFoundException : Exception
{
    public RemoteActionNotFoundException(Guid actionId) : base($"Remote action request {actionId} not found.")
    {
    }
}

public sealed class RemoteActionInvalidStateException : Exception
{
    public RemoteActionInvalidStateException(string message) : base(message)
    {
    }
}
