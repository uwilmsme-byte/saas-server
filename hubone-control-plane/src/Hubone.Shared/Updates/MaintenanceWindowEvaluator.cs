namespace Hubone.Shared.Updates;

/// <summary>
/// "지금이 이 병원의 유지보수 허용 시간대인가"를 판단하는 순수 함수. 자정을 넘어가는 창(예: 22:00~05:00)도
/// 지원한다. Api(계획 생성 시 참고)와 Updater(실제 전환 직전 최종 확인)가 동일 로직을 공유한다.
/// </summary>
public static class MaintenanceWindowEvaluator
{
    public static bool IsWithinWindow(
        TimeOnly nowLocal,
        DayOfWeek nowLocalDayOfWeek,
        TimeOnly windowStart,
        TimeOnly windowEnd,
        IReadOnlyCollection<DayOfWeek> allowedDaysOfWeek)
    {
        if (allowedDaysOfWeek.Count > 0 && !allowedDaysOfWeek.Contains(nowLocalDayOfWeek))
        {
            return false;
        }

        if (windowStart == windowEnd)
        {
            // 시작==끝이면 "항상 허용"으로 취급한다(설정 실수로 창이 0초가 되는 것을 막기 위한 관용적 해석).
            return true;
        }

        return windowStart < windowEnd
            ? nowLocal >= windowStart && nowLocal <= windowEnd
            : nowLocal >= windowStart || nowLocal <= windowEnd; // 자정을 넘어가는 창
    }
}
