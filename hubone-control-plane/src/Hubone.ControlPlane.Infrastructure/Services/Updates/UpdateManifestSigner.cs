using Hubone.Shared.Crypto;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

/// <summary>
/// entitlement 서명 키와 완전히 분리된 두 번째 Ed25519 키 쌍을 담는 래퍼.
/// DI 컨테이너에는 Ed25519Signer 타입 자체가 이미 entitlement용으로 등록되어 있으므로,
/// 이 타입으로 감싸서 "update manifest 서명 전용" 인스턴스를 별도로 주입받는다.
/// </summary>
public sealed class UpdateManifestSigner
{
    public Ed25519Signer Signer { get; }

    public UpdateManifestSigner(Ed25519Signer signer) => Signer = signer;
}
