using Hubone.Shared.Crypto;

namespace Hubone.Shared.Updates;

public enum ManifestValidationFailureCode
{
    SignatureInvalid,
    ProductMismatch,
    ArtifactHashMismatch,
    ArtifactSizeMismatch,
    VersionNotSupported,
    SchemaIncompatible,
}

public sealed record ManifestValidationResult(bool IsValid, ManifestValidationFailureCode? FailureCode)
{
    public static readonly ManifestValidationResult Valid = new(true, null);
    public static ManifestValidationResult Invalid(ManifestValidationFailureCode code) => new(false, code);
}

/// <summary>
/// Updater가 파일 전환 전에 반드시 통과해야 하는 각 검증 항목. 하나라도 실패하면 절대 파일을
/// 전환하지 않고 PreflightFailed로 안전하게 멈춰야 한다 — 그래서 각 검사를 독립된 순수 함수로 분리했다.
/// </summary>
public static class ManifestValidator
{
    public static ManifestValidationResult ValidateSignature(ReleaseManifest manifest, string signatureBase64, Ed25519Verifier verifier)
    {
        var bytes = ReleaseManifestJson.GetCanonicalBytes(manifest);
        return verifier.VerifyBase64(bytes, signatureBase64)
            ? ManifestValidationResult.Valid
            : ManifestValidationResult.Invalid(ManifestValidationFailureCode.SignatureInvalid);
    }

    public static ManifestValidationResult ValidateArtifactIntegrity(ReleaseManifest manifest, string actualSha256Hex, long actualSizeBytes)
    {
        if (!string.Equals(manifest.ArtifactSha256, actualSha256Hex, StringComparison.OrdinalIgnoreCase))
        {
            return ManifestValidationResult.Invalid(ManifestValidationFailureCode.ArtifactHashMismatch);
        }
        if (manifest.ArtifactSizeBytes != actualSizeBytes)
        {
            return ManifestValidationResult.Invalid(ManifestValidationFailureCode.ArtifactSizeMismatch);
        }
        return ManifestValidationResult.Valid;
    }

    public static ManifestValidationResult ValidateProduct(ReleaseManifest manifest, string expectedProduct)
        => string.Equals(manifest.Product, expectedProduct, StringComparison.OrdinalIgnoreCase)
            ? ManifestValidationResult.Valid
            : ManifestValidationResult.Invalid(ManifestValidationFailureCode.ProductMismatch);

    public static ManifestValidationResult ValidateVersionSupported(ReleaseManifest manifest, string currentInstalledVersion)
        => SimpleVersion.Satisfies(currentInstalledVersion, manifest.MinimumSupportedVersion)
            ? ManifestValidationResult.Valid
            : ManifestValidationResult.Invalid(ManifestValidationFailureCode.VersionNotSupported);

    public static ManifestValidationResult ValidateSchemaCompatibility(ReleaseManifest manifest, int currentSchemaVersion)
        => currentSchemaVersion >= manifest.MinimumDatabaseSchemaVersion && currentSchemaVersion <= manifest.MaximumDatabaseSchemaVersion
            ? ManifestValidationResult.Valid
            : ManifestValidationResult.Invalid(ManifestValidationFailureCode.SchemaIncompatible);
}
