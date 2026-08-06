using System.Diagnostics;
using System.IO.Compression;
using Hubone.Updater.Options;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

/// <summary>
/// 실제 파일시스템 구현. artifact는 ZIP 파일이라고 가정한다(README에 근거 기록).
/// symlink 전환은 "임시 이름으로 새 심볼릭 링크 생성 → 같은 파일시스템 내 rename"으로 처리해
/// POSIX rename(2)의 원자성(중간 상태 없음)을 그대로 물려받는다.
/// </summary>
public sealed class ReleaseFileSystem : IReleaseFileSystem
{
    private readonly UpdaterOptions _options;
    private readonly ILogger<ReleaseFileSystem> _logger;

    public ReleaseFileSystem(UpdaterOptions options, ILogger<ReleaseFileSystem> logger)
    {
        _options = options;
        _logger = logger;

        Directory.CreateDirectory(_options.ReleasesDirectory);
        Directory.CreateDirectory(_options.StagingDirectory);
        Directory.CreateDirectory(_options.SharedDirectory);
    }

    public bool ReleaseExists(string version) => Directory.Exists(Path.Combine(_options.ReleasesDirectory, version));

    public async Task ExtractArchiveToStagingAsync(string version, Stream archiveStream, CancellationToken ct = default)
    {
        var stagingPath = Path.Combine(_options.StagingDirectory, version);
        if (Directory.Exists(stagingPath))
        {
            Directory.Delete(stagingPath, recursive: true);
        }
        Directory.CreateDirectory(stagingPath);

        // ZipArchive는 동기 API만 제공하므로 ExtractToDirectory 자체는 동기지만,
        // 스트림을 임시 파일로 받는 부분만 비동기로 처리한다.
        var tempZipPath = Path.Combine(_options.StagingDirectory, $".{version}.download.tmp");
        await using (var fileStream = File.Create(tempZipPath))
        {
            await archiveStream.CopyToAsync(fileStream, ct);
        }

        try
        {
            ZipFile.ExtractToDirectory(tempZipPath, stagingPath, overwriteFiles: true);
        }
        finally
        {
            File.Delete(tempZipPath);
        }
    }

    public void PromoteStagingToRelease(string version)
    {
        var stagingPath = Path.Combine(_options.StagingDirectory, version);
        var releasePath = Path.Combine(_options.ReleasesDirectory, version);

        if (!Directory.Exists(stagingPath))
        {
            throw new DirectoryNotFoundException($"Staging directory for version {version} not found — did you extract it first?");
        }
        if (Directory.Exists(releasePath))
        {
            // 이미 releases/{version}이 존재하면(재시도 등) 손대지 않는다 — current가 이걸 가리키고 있을 수 있다.
            _logger.LogInformation("releases/{Version} already exists; skipping promotion (treated as already prepared).", version);
            return;
        }

        Directory.Move(stagingPath, releasePath);
    }

    public string? GetCurrentVersion() => ResolveSymlinkVersion(_options.CurrentLinkPath);

    public string? GetPreviousVersion() => ResolveSymlinkVersion(_options.PreviousLinkPath);

    public void SwitchCurrentTo(string newVersion)
    {
        var newReleasePath = Path.Combine(_options.ReleasesDirectory, newVersion);
        if (!Directory.Exists(newReleasePath))
        {
            throw new DirectoryNotFoundException($"releases/{newVersion} does not exist — cannot switch current to it.");
        }

        // 1) 지금의 current를 previous로 보존 (원자적 전환).
        var currentTarget = ResolveSymlinkTarget(_options.CurrentLinkPath);
        if (currentTarget is not null)
        {
            AtomicSymlinkSwitch(_options.PreviousLinkPath, currentTarget);
        }

        // 2) current를 새 release로 원자적으로 전환.
        AtomicSymlinkSwitch(_options.CurrentLinkPath, newReleasePath);
    }

    public void RevertCurrentToPrevious()
    {
        var previousTarget = ResolveSymlinkTarget(_options.PreviousLinkPath)
            ?? throw new InvalidOperationException("No previous release recorded — cannot roll back.");
        AtomicSymlinkSwitch(_options.CurrentLinkPath, previousTarget);
    }

    public long GetFreeDiskBytes()
    {
        var drive = new DriveInfo(new DirectoryInfo(_options.OptRoot).Root.FullName);
        return drive.AvailableFreeSpace;
    }

    private static void AtomicSymlinkSwitch(string linkPath, string targetPath)
    {
        var tempLinkPath = linkPath + ".tmp-" + Guid.NewGuid().ToString("N");
        Directory.CreateSymbolicLink(tempLinkPath, targetPath);

        // .NET의 File.Move/Directory.Move는 "디렉터리를 가리키는 심볼릭 링크"를 옮길 때 존재 여부
        // 판정이 대상(디렉터리)을 따라가 버려 소스를 못 찾는 것처럼 동작하는 경우가 있다.
        // 그래서 POSIX rename(2)을 그대로 쓰는 `mv -T`로 원자적 치환을 한다(같은 파일시스템 내 rename,
        // 중간 상태 없음) — Ubuntu 24.04(GNU coreutils) 기준으로 검증됨.
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "mv",
                ArgumentList = { "-T", tempLinkPath, linkPath },
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.Start();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new IOException($"Failed to atomically switch symlink '{linkPath}' -> '{targetPath}': {stderr}");
        }
    }

    private static string? ResolveSymlinkTarget(string linkPath)
    {
        var info = new DirectoryInfo(linkPath);
        if (!info.Exists)
        {
            return null;
        }
        return info.LinkTarget ?? info.FullName;
    }

    private static string? ResolveSymlinkVersion(string linkPath)
    {
        var target = ResolveSymlinkTarget(linkPath);
        return target is null ? null : Path.GetFileName(target.TrimEnd('/', '\\'));
    }
}
