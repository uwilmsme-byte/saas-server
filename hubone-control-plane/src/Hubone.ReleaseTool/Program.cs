using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

// HUBONE 릴리스 발행 CLI — 운영자가 artifact를 직접 DB/storage에 넣지 않도록,
// "artifact 업로드 → SHA-256/manifest/서명은 서버가 계산 → publish"를 얇게 감싼다.
// 이 CLI는 update signing private key를 전혀 갖지 않는다 — 서명은 Control Plane API 안에서만 일어난다.

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    PrintUsage();
    return 0;
}

var command = args[0];
var options = ParseOptions(args.Skip(1).ToArray());

try
{
    return command switch
    {
        "hash" => await RunHashAsync(options),
        "publish" => await RunPublishAsync(options),
        "release" => await RunReleaseOnlyAsync(options),
        _ => Fail($"Unknown command '{command}'. Use 'hash', 'release', or 'publish'."),
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[ERROR] {ex.Message}");
    return 1;
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    var result = new Dictionary<string, string>();
    for (var i = 0; i < args.Length; i++)
    {
        if (!args[i].StartsWith("--"))
        {
            continue;
        }
        var key = args[i][2..];
        var value = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        result[key] = value;
    }
    return result;
}

static string Require(Dictionary<string, string> options, string key)
    => options.TryGetValue(key, out var value) ? value : throw new ArgumentException($"Missing required option --{key}");

static int Fail(string message)
{
    Console.Error.WriteLine($"[ERROR] {message}");
    return 1;
}

static async Task<int> RunHashAsync(Dictionary<string, string> options)
{
    var artifactPath = Require(options, "artifact");
    await using var stream = File.OpenRead(artifactPath);
    var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
    Console.WriteLine($"sha256={hash}");
    Console.WriteLine($"sizeBytes={new FileInfo(artifactPath).Length}");
    return 0;
}

// "release": draft만 만들고 끝 (검증용). "publish": draft 생성 + 즉시 publish까지.
static Task<int> RunReleaseOnlyAsync(Dictionary<string, string> options) => CreateAndMaybePublishAsync(options, publish: false);
static Task<int> RunPublishAsync(Dictionary<string, string> options) => CreateAndMaybePublishAsync(options, publish: true);

static async Task<int> CreateAndMaybePublishAsync(Dictionary<string, string> options, bool publish)
{
    var apiBase = Require(options, "api-base").TrimEnd('/') + "/";
    var adminKey = Require(options, "admin-key");
    var artifactPath = Require(options, "artifact");

    using var http = new HttpClient { BaseAddress = new Uri(apiBase), Timeout = TimeSpan.FromMinutes(30) };
    http.DefaultRequestHeaders.Add("X-Hubone-Admin-Api-Key", adminKey);

    Console.WriteLine($"Uploading {artifactPath} ...");

    using var form = new MultipartFormDataContent();
    await using var fileStream = File.OpenRead(artifactPath);
    var fileContent = new StreamContent(fileStream);
    fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    form.Add(fileContent, "Artifact", Path.GetFileName(artifactPath));

    form.Add(new StringContent(Require(options, "product")), "Product");
    form.Add(new StringContent(Require(options, "version")), "Version");
    form.Add(new StringContent(options.GetValueOrDefault("channel", "Beta")), "Channel");
    if (options.TryGetValue("release-notes", out var notes)) form.Add(new StringContent(notes), "ReleaseNotes");
    if (options.TryGetValue("min-supported-version", out var minVer)) form.Add(new StringContent(minVer), "MinimumSupportedVersion");
    form.Add(new StringContent(options.GetValueOrDefault("min-db-schema", "0")), "MinimumDatabaseSchemaVersion");
    form.Add(new StringContent(options.GetValueOrDefault("max-db-schema", "0")), "MaximumDatabaseSchemaVersion");
    form.Add(new StringContent(options.GetValueOrDefault("rollback-compatible", "true")), "RollbackCompatible");
    form.Add(new StringContent(options.GetValueOrDefault("health-timeout", "180")), "HealthCheckTimeoutSeconds");
    if (options.TryGetValue("health-endpoints", out var endpoints)) form.Add(new StringContent(endpoints), "HealthCheckRequiredEndpoints");

    var createResponse = await http.PostAsync("api/admin/releases", form);
    var createBody = await createResponse.Content.ReadAsStringAsync();
    if (!createResponse.IsSuccessStatusCode)
    {
        return Fail($"Create release failed ({(int)createResponse.StatusCode}): {createBody}");
    }

    using var createdDoc = JsonDocument.Parse(createBody);
    var releaseId = createdDoc.RootElement.GetProperty("id").GetString();
    var sha256 = createdDoc.RootElement.GetProperty("artifactSha256").GetString();
    Console.WriteLine($"Created draft release {releaseId} (sha256={sha256}).");

    if (!publish)
    {
        Console.WriteLine("Skipping publish (use 'publish' command to sign and publish).");
        return 0;
    }

    var publishResponse = await http.PostAsync($"api/admin/releases/{releaseId}/publish", content: null);
    var publishBody = await publishResponse.Content.ReadAsStringAsync();
    if (!publishResponse.IsSuccessStatusCode)
    {
        return Fail($"Publish failed ({(int)publishResponse.StatusCode}): {publishBody}");
    }

    Console.WriteLine("Published successfully:");
    Console.WriteLine(publishBody);
    return 0;
}

static void PrintUsage()
{
    Console.WriteLine("""
        HUBONE Release Publishing CLI

        Usage:
          hash    --artifact <path>
          release --api-base <url> --admin-key <key> --product <name> --version <x.y.z> --artifact <path> [options]
          publish --api-base <url> --admin-key <key> --product <name> --version <x.y.z> --artifact <path> [options]

        'release' creates a Draft release only (for reviewing before publish).
        'publish' creates the Draft and immediately publishes it (signs the manifest).

        Common options:
          --channel Beta|Stable                 (default Beta)
          --release-notes "..."
          --min-supported-version 1.0.0
          --min-db-schema 12  --max-db-schema 13
          --rollback-compatible true|false      (default true)
          --health-timeout 180
          --health-endpoints /healthz,/readyz

        Example:
          dotnet Hubone.ReleaseTool.dll publish \
            --api-base https://control-plane.example.com/ \
            --admin-key $ADMIN_API_KEY \
            --product HuboneServer --version 1.2.0 --channel Beta \
            --artifact ./dist/hubone-1.2.0.zip \
            --min-supported-version 1.0.0 --min-db-schema 12 --max-db-schema 13
        """);
}
