namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>
/// 운영자가 낸 즉시 명령(check-now/install-now). 중앙은 이 레코드를 저장만 하고,
/// device가 다음 polling에서 가져가 처리한다 — 장비가 offline이어도 실패가 아니라 Pending으로 남는다.
/// </summary>
public class DeviceUpdateCommand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeviceId { get; set; }
    public DeviceUpdateCommandType CommandType { get; set; }
    public DeviceUpdateCommandStatus Status { get; set; } = DeviceUpdateCommandStatus.Pending;

    public required string RequestedBy { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public string? ResultSafe { get; set; }
}
