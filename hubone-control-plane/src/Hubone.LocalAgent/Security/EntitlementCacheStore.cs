using System.Text.Json;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Security;

/// <summary>
/// 서명 검증이 가능한 로컬 entitlement 캐시. 저장 전/로드 후 항상 Ed25519 서명을 검증해
/// 위변조된 캐시가 신뢰되는 일이 없도록 한다. 검증 실패는 "캐시 없음"과 동일하게 취급된다
/// (core.local_operations 강제 활성은 EntitlementEvaluator가 별도로 보장한다).
/// </summary>
public sealed class EntitlementCacheStore
{
    private readonly string _path;
    private readonly Ed25519Verifier _verifier;
    private readonly ILogger<EntitlementCacheStore> _logger;

    public EntitlementCacheStore(string path, Ed25519Verifier verifier, ILogger<EntitlementCacheStore> logger)
    {
        _path = path;
        _verifier = verifier;
        _logger = logger;
    }

    public bool Verify(SignedEntitlement signed)
    {
        var bytes = EntitlementJson.GetCanonicalBytes(signed.Payload);
        return _verifier.VerifyBase64(bytes, signed.SignatureBase64);
    }

    public void Save(SignedEntitlement signed)
    {
        if (!Verify(signed))
        {
            _logger.LogError(
                "Refusing to cache entitlement with invalid signature for device {DeviceId}. errorCode={ErrorCode}",
                signed.Payload.DeviceId, HuboneErrorCodes.EntitlementSignatureInvalid);
            throw new InvalidOperationException("Entitlement signature verification failed; refusing to cache.");
        }

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(signed, EntitlementJson.Options);
        var tmpPath = _path + ".tmp";
        File.WriteAllText(tmpPath, json);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(tmpPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        }

        File.Move(tmpPath, _path, overwrite: true);
    }

    /// <summary>서명이 유효한 캐시만 반환한다. 파일이 없거나, 손상되었거나, 서명이 위변조된 경우 null.</summary>
    public SignedEntitlement? LoadVerified()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        SignedEntitlement? signed;
        try
        {
            var json = File.ReadAllText(_path);
            signed = JsonSerializer.Deserialize<SignedEntitlement>(json, EntitlementJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogError(ex, "Failed to read cached entitlement at {Path}. errorCode={ErrorCode}", _path, HuboneErrorCodes.EntitlementCacheCorrupt);
            return null;
        }

        if (signed is null)
        {
            return null;
        }

        if (!Verify(signed))
        {
            _logger.LogError(
                "Cached entitlement signature verification failed — treating cache as untrusted. errorCode={ErrorCode}",
                HuboneErrorCodes.EntitlementCacheCorrupt);
            return null;
        }

        return signed;
    }
}
