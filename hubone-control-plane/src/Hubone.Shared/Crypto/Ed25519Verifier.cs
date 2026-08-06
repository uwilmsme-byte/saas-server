using NSec.Cryptography;

namespace Hubone.Shared.Crypto;

/// <summary>Ed25519 서명 검증. LocalAgent와 HUBONE 앱에는 public key만 배포된다.</summary>
public sealed class Ed25519Verifier
{
    private readonly PublicKey _publicKey;

    private Ed25519Verifier(PublicKey publicKey) => _publicKey = publicKey;

    public static Ed25519Verifier FromPublicKey(ReadOnlySpan<byte> publicKey32)
    {
        var algo = SignatureAlgorithm.Ed25519;
        var key = PublicKey.Import(algo, publicKey32, KeyBlobFormat.RawPublicKey);
        return new Ed25519Verifier(key);
    }

    public static Ed25519Verifier FromPublicKeyBase64(string publicKeyBase64)
        => FromPublicKey(Convert.FromBase64String(publicKeyBase64));

    public bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
        => SignatureAlgorithm.Ed25519.Verify(_publicKey, data, signature);

    public bool VerifyBase64(ReadOnlySpan<byte> data, string signatureBase64)
    {
        byte[] sig;
        try
        {
            sig = Convert.FromBase64String(signatureBase64);
        }
        catch (FormatException)
        {
            return false;
        }
        return Verify(data, sig);
    }
}
