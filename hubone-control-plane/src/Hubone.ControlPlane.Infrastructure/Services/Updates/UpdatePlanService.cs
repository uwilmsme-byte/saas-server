using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Hubone.Shared.Updates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

/// <summary>
/// 장비가 조회할 update plan을 계산하고, 진행 상태/완료/취소 보고를 반영한다.
/// 판단 규칙(유지보수 시간대, 버전 비교)은 Shared의 순수 함수를 그대로 쓴다.
/// </summary>
public sealed class UpdatePlanService : IUpdatePlanService
{
    /// <summary>이 단계에 도달한 attempt는 이미 "커밋"된 것으로 보고, 배포가 취소/철회돼도 plan을 계속 제공한다.</summary>
    private static readonly HashSet<UpdateAttemptStatus> CommittedStatuses = new()
    {
        UpdateAttemptStatus.Stopping, UpdateAttemptStatus.Switching, UpdateAttemptStatus.Starting,
        UpdateAttemptStatus.HealthChecking, UpdateAttemptStatus.RollingBack,
    };

    private readonly ControlPlaneDbContext _db;
    private readonly IArtifactStorage _artifactStorage;
    private readonly IUpdateAlertService _alertService;
    private readonly ControlPlaneOptions _options;

    public UpdatePlanService(
        ControlPlaneDbContext db, IArtifactStorage artifactStorage, IUpdateAlertService alertService, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _artifactStorage = artifactStorage;
        _alertService = alertService;
        _options = options.Value;
    }

    public async Task<UpdatePlanResponse> ResolvePlanAsync(Device device, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var response = new UpdatePlanResponse { ServerTimeUtc = now, DeviceId = device.Id };

        response.PendingCommands = await DeliverPendingCommandsAsync(device.Id, ct);

        var policy = await _db.DeviceUpdatePolicies.Include(p => p.UpdateRing)
            .FirstOrDefaultAsync(p => p.DeviceId == device.Id, ct);
        if (policy is null)
        {
            response.HasPlan = false;
            response.NoPlanReason = "NO_UPDATE_POLICY";
            return response;
        }

        // 이미 "커밋된" 단계까지 진행한 attempt가 있으면, 배포 상태와 무관하게 그 plan을 계속 제공한다
        // ("이미 설치를 시작한 장비는 안전한 중단 지점 전까지 상태를 유지한다").
        var committedAttempt = await _db.DeviceUpdateAttempts
            .Where(a => a.DeviceId == device.Id && CommittedStatuses.Contains(a.Status))
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        Deployment? deployment;
        SoftwareRelease? release;
        DeviceUpdateAttempt attempt;

        if (committedAttempt is not null)
        {
            deployment = await _db.Deployments.Include(d => d.Release).FirstOrDefaultAsync(d => d.Id == committedAttempt.DeploymentId && d.Release!.Product == "HuboneServer", ct);
            release = deployment?.Release;
            attempt = committedAttempt;
            if (release is null)
            {
                response.HasPlan = false;
                response.NoPlanReason = "RELEASE_NOT_FOUND";
                return response;
            }
        }
        else
        {
            var candidate = await FindEligibleCandidateAsync(device, policy, ct);
            if (candidate is null)
            {
                response.HasPlan = false;
                response.NoPlanReason = "NO_ELIGIBLE_DEPLOYMENT";
                return response;
            }
            (deployment, release) = candidate.Value;

            var existingAttempt = await _db.DeviceUpdateAttempts.FirstOrDefaultAsync(a =>
                a.DeviceId == device.Id && a.DeploymentId == deployment.Id && a.TargetVersion == release.Version &&
                !DeviceUpdateAttempt.TerminalStatuses.Contains(a.Status), ct);

            if (existingAttempt is not null)
            {
                attempt = existingAttempt;
            }
            else
            {
                attempt = new DeviceUpdateAttempt
                {
                    DeploymentId = deployment.Id,
                    DeviceId = device.Id,
                    FromVersion = device.CurrentAppVersion,
                    TargetVersion = release.Version,
                    Status = UpdateAttemptStatus.Pending,
                };
                _db.DeviceUpdateAttempts.Add(attempt);
                await _db.SaveChangesAsync(ct);
            }
        }

        var site = await _db.Sites.FirstOrDefaultAsync(s => s.Id == device.SiteId, ct);
        var withinWindow = IsWithinMaintenanceWindow(policy, site?.TimeZone, now);

        var manifest = ReleaseManifestJson.Deserialize(release!.ManifestJson);

        response.HasPlan = true;
        response.AttemptId = attempt.Id;
        response.DeploymentId = deployment!.Id;
        response.TargetVersion = release.Version;
        response.Manifest = manifest;
        response.ManifestSignatureBase64 = release.SignatureBase64;
        response.ArtifactUrl = _artifactStorage.CreatePresignedDownloadUrl(release.ArtifactUrl, TimeSpan.FromMinutes(_options.UpdateArtifactUrlTtlMinutes));
        response.ArtifactUrlExpiresAtUtc = now.AddMinutes(_options.UpdateArtifactUrlTtlMinutes);
        response.ExecutionPolicy = new UpdateExecutionPolicyDto
        {
            AllowDownloadNow = true,
            AllowInstallNow = withinWindow && (!policy.RequireManualApproval || deployment.Mode == DeploymentMode.Manual),
            MaintenanceWindowStartLocalTime = policy.MaintenanceWindowStartLocalTime,
            MaintenanceWindowEndLocalTime = policy.MaintenanceWindowEndLocalTime,
            AllowedDaysOfWeek = policy.AllowedDaysOfWeekCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            RequireNoActiveCalls = true,
            MaxDeferralDays = policy.MaxDeferralDays,
        };

        return response;
    }

    private async Task<(Deployment Deployment, SoftwareRelease Release)?> FindEligibleCandidateAsync(
        Device device, DeviceUpdatePolicy policy, CancellationToken ct)
    {
        var candidates = await _db.Deployments
            .Include(d => d.Release)
            .Where(d => d.Status == DeploymentStatus.Active && d.Release != null && d.Release.Product == "HuboneServer" && d.Release.Status == ReleaseStatus.Published)
            .Where(d =>
                (d.TargetType == DeploymentTargetType.Device && d.TargetId == device.Id) ||
                (d.TargetType == DeploymentTargetType.Tenant && d.TargetId == device.TenantId) ||
                (d.TargetType == DeploymentTargetType.UpdateRing && d.TargetId == policy.UpdateRingId))
            .ToListAsync(ct);

        var prioritized = candidates
            .OrderBy(d => d.TargetType switch
            {
                DeploymentTargetType.Device => 0,
                DeploymentTargetType.UpdateRing => 1,
                DeploymentTargetType.Tenant => 2,
                _ => 3,
            })
            .ThenByDescending(d => d.RequestedAtUtc);

        foreach (var deployment in prioritized)
        {
            var release = deployment.Release!;

            if (!SimpleVersion.TryParse(release.Version, out var targetVersion))
            {
                continue;
            }
            if (SimpleVersion.TryParse(device.CurrentAppVersion, out var current) && current >= targetVersion)
            {
                continue; // 이미 같은 버전이거나 더 최신
            }
            if (!SimpleVersion.Satisfies(device.CurrentAppVersion, release.MinimumSupportedVersion))
            {
                continue;
            }

            // 같은 배포에서 이 버전으로 이미 실패한 적이 있으면 자동으로 다시 제시하지 않는다(#10 요구사항).
            var failedBefore = await _db.DeviceUpdateAttempts.AnyAsync(a =>
                a.DeviceId == device.Id && a.DeploymentId == deployment.Id &&
                a.TargetVersion == release.Version && a.Status == UpdateAttemptStatus.Failed, ct);
            if (failedBefore)
            {
                continue;
            }

            return (deployment, release);
        }

        return null;
    }

    private static bool IsWithinMaintenanceWindow(DeviceUpdatePolicy policy, string? timeZoneId, DateTime nowUtc)
    {
        TimeZoneInfo tz;
        try
        {
            tz = string.IsNullOrWhiteSpace(timeZoneId) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            tz = TimeZoneInfo.Utc;
        }

        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, tz);
        if (!TimeOnly.TryParse(policy.MaintenanceWindowStartLocalTime, out var start) ||
            !TimeOnly.TryParse(policy.MaintenanceWindowEndLocalTime, out var end))
        {
            return false;
        }

        return MaintenanceWindowEvaluator.IsWithinWindow(
            TimeOnly.FromDateTime(nowLocal), nowLocal.DayOfWeek, start, end, policy.GetAllowedDaysOfWeek());
    }

    private async Task<List<DeviceUpdateCommandDto>> DeliverPendingCommandsAsync(Guid deviceId, CancellationToken ct)
    {
        var pending = await _db.DeviceUpdateCommands
            .Where(c => c.DeviceId == deviceId && c.Status == DeviceUpdateCommandStatus.Pending)
            .ToListAsync(ct);

        if (pending.Count == 0)
        {
            return new List<DeviceUpdateCommandDto>();
        }

        foreach (var command in pending)
        {
            command.Status = DeviceUpdateCommandStatus.Delivered;
            command.DeliveredAtUtc = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);

        return pending.Select(c => new DeviceUpdateCommandDto { CommandId = c.Id, CommandType = c.CommandType.ToString() }).ToList();
    }

    public async Task RecordProgressAsync(Guid tenantId, Guid deviceId, Guid attemptId, UpdateAttemptProgressRequest request, CancellationToken ct = default)
    {
        var attempt = await LoadOwnedAttemptAsync(deviceId, attemptId, ct);

        if (Enum.TryParse<UpdateAttemptStatus>(request.Status, ignoreCase: true, out var status))
        {
            attempt.Status = status;
            if (attempt.StartedAtUtc is null && status != UpdateAttemptStatus.Pending)
            {
                attempt.StartedAtUtc = DateTime.UtcNow;
            }
        }
        attempt.ErrorCode = request.ErrorCode;
        attempt.ErrorMessageSafe = request.ErrorMessageSafe;
        attempt.UpdatedAtUtc = DateTime.UtcNow;

        if (status == UpdateAttemptStatus.PreflightFailed)
        {
            await _alertService.OnPreflightFailedAsync(attempt, tenantId, ct);
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task RecordCompletionAsync(Guid tenantId, Guid deviceId, Guid attemptId, UpdateAttemptCompleteRequest request, CancellationToken ct = default)
    {
        var attempt = await LoadOwnedAttemptAsync(deviceId, attemptId, ct);

        if (!Enum.TryParse<UpdateAttemptStatus>(request.Status, ignoreCase: true, out var status))
        {
            status = UpdateAttemptStatus.Failed;
        }

        attempt.Status = status;
        attempt.RollbackReason = request.RollbackReason;
        attempt.ErrorCode = request.ErrorCode;
        attempt.ErrorMessageSafe = request.ErrorMessageSafe;
        attempt.CompletedAtUtc = DateTime.UtcNow;
        attempt.UpdatedAtUtc = DateTime.UtcNow;

        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is not null)
        {
            if (status == UpdateAttemptStatus.Succeeded)
            {
                device.CurrentAppVersion = request.InstalledVersion ?? attempt.TargetVersion;
            }
            else if (status == UpdateAttemptStatus.RolledBack && attempt.FromVersion is not null)
            {
                device.CurrentAppVersion = attempt.FromVersion;
            }
            device.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await _alertService.OnAttemptCompletedAsync(attempt, tenantId, ct);
    }

    public async Task CancelAttemptAsync(Guid tenantId, Guid deviceId, Guid attemptId, string? reason, CancellationToken ct = default)
    {
        var attempt = await LoadOwnedAttemptAsync(deviceId, attemptId, ct);
        if (!attempt.IsTerminal)
        {
            attempt.Status = UpdateAttemptStatus.Cancelled;
            attempt.CompletedAtUtc = DateTime.UtcNow;
            attempt.ErrorMessageSafe = reason;
            attempt.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task<DeviceUpdateAttempt> LoadOwnedAttemptAsync(Guid deviceId, Guid attemptId, CancellationToken ct)
        => await _db.DeviceUpdateAttempts.FirstOrDefaultAsync(a => a.Id == attemptId && a.DeviceId == deviceId, ct)
            ?? throw new UpdateAttemptNotFoundException(attemptId);
}
