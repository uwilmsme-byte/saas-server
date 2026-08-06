namespace Hubone.ControlPlane.Domain.Support;

/// <summary>
/// 허용목록(ActionCode enum) 기반의 안전한 원격 조치 요청. ActionCode가 enum이므로 애초에
/// "shell.execute" 같은 임의 문자열로는 레코드 자체를 만들 수 없다.
/// </summary>
public class RemoteActionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public Guid? IncidentId { get; set; }

    public RemoteActionCode ActionCode { get; set; }
    public required string RequestedByAdminId { get; set; }

    public RemoteActionStatus Status { get; set; } = RemoteActionStatus.Requested;

    /// <summary>action별 소수의 구조화 파라미터(JSON) — shell 문자열이 아니다. 대부분의 action은 비어있다.</summary>
    public string? ParametersJson { get; set; }
    public string? ResultJson { get; set; }

    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddHours(72);

    public DateTime? ClinicDecisionAtUtc { get; set; }
    public string? ClinicDecisionBy { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? FailureCode { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public static readonly HashSet<RemoteActionStatus> TerminalStatuses = new()
    {
        RemoteActionStatus.Rejected, RemoteActionStatus.Completed,
        RemoteActionStatus.Failed, RemoteActionStatus.Cancelled, RemoteActionStatus.Expired,
    };

    public bool IsTerminal => TerminalStatuses.Contains(Status);
}
