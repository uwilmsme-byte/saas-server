using NSec.Cryptography;

namespace Hubone.Shared.Crypto;

/// <summary>
/// Ed25519 서명 생성. Private key는 Control Plane API에만 존재해야 한다
/// (이 클래스는 Shared에 있지만, private key seed는 Api 측 설정에서만 로드된다).
/// </summary>
public sealed class Ed25519Signer
{
    private readonly Key _key;

    private Ed25519Signer(Key key) => _key = key;

    /// <summary>32바이트 raw seed(예: base64 환경변수)로부터 signer를 만든다.</summary>
    public static Ed25519Signer FromSeed(ReadOnlySpan<byte> seed32)
    {
        var algo = SignatureAlgorithm.Ed25519;
        var key = Key.Import(algo, seed32, KeyBlobFormat.RawPrivateKey);
        return new Ed25519Signer(key);
    }

    public static Ed25519Signer FromSeedBase64(string seedBase64)
        => FromSeed(Convert.FromBase64String(seedBase64));

    /// <summary>개발/테스트 편의를 위한 신규 랜덤 키 생성. 운영에서는 생성된 시드를 안전하게 보관해야 한다.</summary>
    public static (Ed25519Signer Signer, string SeedBase64, string PublicKeyBase64) GenerateNew()
    {
        var algo = SignatureAlgorithm.Ed25519;
        using var key = Key.Create(algo, new KeyCreationParameters
        {
            ExportPolicy = KeyExportPolicies.AllowPlaintextExport,
        });
        var seed = key.Export(KeyBlobFormat.RawPrivateKey);
        var pub = key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var signer = FromSeed(seed);
        return (signer, Convert.ToBase64String(seed), Convert.ToBase64String(pub));
    }

    public byte[] Sign(ReadOnlySpan<byte> data)
        => SignatureAlgorithm.Ed25519.Sign(_key, data);

    public string PublicKeyBase64
        => Convert.ToBase64String(_key.PublicKey.Export(KeyBlobFormat.RawPublicKey));
}
