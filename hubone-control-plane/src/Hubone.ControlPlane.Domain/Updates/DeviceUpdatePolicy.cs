namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>
/// 장비별 업데이트 정책. maintenance window 밖에서는 다운로드 준비까지만 허용하고
/// 실제 전환(current 링크 교체)은 하지 않는다 — 판단은 Shared.Updates.MaintenanceWindowEvaluator가 담당.
/// </summary>
public class DeviceUpdatePolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeviceId { get; set; }
    public Guid UpdateRingId { get; set; }

    public bool AutoUpdateEnabled { get; set; }

    /// <summary>"HH:mm" 형식, 병원 로컬 timezone 기준.</summary>
    public string MaintenanceWindowStartLocalTime { get; set; } = "03:00";
    public string MaintenanceWindowEndLocalTime { get; set; } = "05:00";

    /// <summary>쉼표로 구분된 요일(Mon,Tue,...) — 비어있으면 매일 허용.</summary>
    public string AllowedDaysOfWeekCsv { get; set; } = "Mon,Tue,Wed,Thu,Fri,Sat,Sun";

    public bool RequireManualApproval { get; set; } = true;
    public int MaxDeferralDays { get; set; } = 7;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public UpdateRing? UpdateRing { get; set; }

    public DayOfWeek[] GetAllowedDaysOfWeek()
        => AllowedDaysOfWeekCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseDay)
            .ToArray();

    private static DayOfWeek ParseDay(string s) => s switch
    {
        "Mon" => DayOfWeek.Monday,
        "Tue" => DayOfWeek.Tuesday,
        "Wed" => DayOfWeek.Wednesday,
        "Thu" => DayOfWeek.Thursday,
        "Fri" => DayOfWeek.Friday,
        "Sat" => DayOfWeek.Saturday,
        "Sun" => DayOfWeek.Sunday,
        _ => throw new ArgumentOutOfRangeException(nameof(s), s, "Unknown day abbreviation."),
    };
}
