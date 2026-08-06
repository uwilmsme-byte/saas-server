namespace Hubone.Shared.Entitlements;

/// <summary>
/// 중앙 Control Plane이 서명해 장비에 발급하는 entitlement payload.
/// Api와 LocalAgent가 동일한 타입/직렬화 규약을 공유해야 서명 검증이 성립하므로 Shared에 둔다.
/// </summary>
public sealed class EntitlementPayload
{
    public string Issuer { get; set; } = "hubone-control-plane";
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }
    public Guid DeviceId { get; set; }
    public DateTime IssuedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public string PlanCode { get; set; } = "unknown";

    /// <summary>서버가 판단한 "명목상" 기능 맵 (grace/offline 재평가 이전의 원본 값).</summary>
    public Dictionary<string, bool> Features { get; set; } = new();
}

/// <summary>서명된 entitlement — payload + Ed25519 서명(base64).</summary>
public sealed class SignedEntitlement
{
    public required EntitlementPayload Payload { get; set; }

    /// <summary>Payload의 canonical JSON bytes에 대한 Ed25519 서명, base64.</summary>
    public required string SignatureBase64 { get; set; }
}
