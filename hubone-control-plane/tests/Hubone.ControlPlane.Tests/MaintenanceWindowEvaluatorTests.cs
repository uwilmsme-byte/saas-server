using Hubone.Shared.Updates;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class MaintenanceWindowEvaluatorTests
{
    [Theory]
    [InlineData("04:00", true)]
    [InlineData("02:59", false)]
    [InlineData("05:01", false)]
    public void SimpleWindow_WithinAndOutside(string nowTime, bool expected)
    {
        var result = MaintenanceWindowEvaluator.IsWithinWindow(
            TimeOnly.Parse(nowTime), DayOfWeek.Wednesday,
            TimeOnly.Parse("03:00"), TimeOnly.Parse("05:00"), Array.Empty<DayOfWeek>());

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("23:30", true)]  // 자정 넘어가는 창 (22:00~05:00) 안쪽
    [InlineData("01:00", true)]
    [InlineData("12:00", false)]
    public void MidnightCrossingWindow_IsHandledCorrectly(string nowTime, bool expected)
    {
        var result = MaintenanceWindowEvaluator.IsWithinWindow(
            TimeOnly.Parse(nowTime), DayOfWeek.Friday,
            TimeOnly.Parse("22:00"), TimeOnly.Parse("05:00"), Array.Empty<DayOfWeek>());

        Assert.Equal(expected, result);
    }

    [Fact]
    public void DisallowedDayOfWeek_IsAlwaysOutsideWindow()
    {
        var result = MaintenanceWindowEvaluator.IsWithinWindow(
            TimeOnly.Parse("04:00"), DayOfWeek.Sunday,
            TimeOnly.Parse("03:00"), TimeOnly.Parse("05:00"), new[] { DayOfWeek.Monday, DayOfWeek.Tuesday });

        Assert.False(result);
    }
}
