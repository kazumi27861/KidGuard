using KidGuard.Shared.Models;
using Xunit;

namespace KidGuard.Tests;

public sealed class FocusScheduleItemTests
{
    [Fact]
    public void SameDaySchedule_ActiveWithinWindow_AndInactiveAtBoundaries()
    {
        var schedule = new FocusScheduleItem
        {
            Id = "study-evening",
            Name = "Học tối",
            DaysOfWeek = [1, 3, 5], // Mon, Wed, Fri
            StartTime = "19:00",
            EndTime = "21:00",
            Enabled = true
        };

        // 2026-04-13 is Monday (ISO weekday 1)
        var mondayBefore = new DateTime(2026, 4, 13, 18, 59, 59, DateTimeKind.Local);
        var mondayAtStart = new DateTime(2026, 4, 13, 19, 0, 0, DateTimeKind.Local);
        var mondayMid = new DateTime(2026, 4, 13, 20, 15, 30, DateTimeKind.Local);
        var mondayAtEnd = new DateTime(2026, 4, 13, 21, 0, 0, DateTimeKind.Local);
        var tuesdayMid = new DateTime(2026, 4, 14, 20, 0, 0, DateTimeKind.Local);

        Assert.False(schedule.IsActiveAt(mondayBefore));
        Assert.True(schedule.IsActiveAt(mondayAtStart));
        Assert.True(schedule.IsActiveAt(mondayMid));
        Assert.False(schedule.IsActiveAt(mondayAtEnd));
        Assert.False(schedule.IsActiveAt(tuesdayMid));
    }

    [Fact]
    public void OvernightSchedule_WrapsAcrossMidnightCorrectly()
    {
        var schedule = new FocusScheduleItem
        {
            Id = "overnight-study",
            Name = "Khuya",
            DaysOfWeek = [1], // Monday 22:00 -> Tuesday 06:00
            StartTime = "22:00",
            EndTime = "06:00",
            Enabled = true
        };

        // 2026-04-13 = Monday, 2026-04-14 = Tuesday, 2026-04-15 = Wednesday
        var mondayBefore = new DateTime(2026, 4, 13, 21, 59, 0, DateTimeKind.Local);
        var mondayNight = new DateTime(2026, 4, 13, 22, 0, 0, DateTimeKind.Local);
        var mondayLate = new DateTime(2026, 4, 13, 23, 45, 0, DateTimeKind.Local);
        var tuesdayEarly = new DateTime(2026, 4, 14, 0, 30, 0, DateTimeKind.Local);
        var tuesdayBeforeEnd = new DateTime(2026, 4, 14, 5, 59, 59, DateTimeKind.Local);
        var tuesdayAtEnd = new DateTime(2026, 4, 14, 6, 0, 0, DateTimeKind.Local);
        var wednesdayEarly = new DateTime(2026, 4, 15, 2, 0, 0, DateTimeKind.Local);

        Assert.False(schedule.IsActiveAt(mondayBefore));
        Assert.True(schedule.IsActiveAt(mondayNight));
        Assert.True(schedule.IsActiveAt(mondayLate));
        Assert.True(schedule.IsActiveAt(tuesdayEarly));
        Assert.True(schedule.IsActiveAt(tuesdayBeforeEnd));
        Assert.False(schedule.IsActiveAt(tuesdayAtEnd));
        Assert.False(schedule.IsActiveAt(wednesdayEarly));
    }

    [Fact]
    public void OvernightSchedule_SundayWrapsIntoMonday()
    {
        var schedule = new FocusScheduleItem
        {
            Id = "sun-night",
            DaysOfWeek = [7], // Sunday 22:00 -> Monday 06:00
            StartTime = "22:00",
            EndTime = "06:00",
            Enabled = true
        };

        // 2026-04-12 = Sunday, 2026-04-13 = Monday
        var mondayEarly = new DateTime(2026, 4, 13, 3, 0, 0, DateTimeKind.Local);
        var tuesdayEarly = new DateTime(2026, 4, 14, 3, 0, 0, DateTimeKind.Local);

        Assert.True(schedule.IsActiveAt(mondayEarly));
        Assert.False(schedule.IsActiveAt(tuesdayEarly));
    }

    [Fact]
    public void DisabledOrInvalidSchedule_IsAlwaysInactiveAndZeroRemaining()
    {
        var disabled = new FocusScheduleItem
        {
            DaysOfWeek = [1, 2, 3, 4, 5, 6, 7],
            StartTime = "08:00",
            EndTime = "23:00",
            Enabled = false
        };

        var equalTimes = new FocusScheduleItem
        {
            DaysOfWeek = [1],
            StartTime = "19:00",
            EndTime = "19:00",
            Enabled = true
        };

        var badFormat = new FocusScheduleItem
        {
            DaysOfWeek = [1],
            StartTime = "25:99",
            EndTime = "21:00",
            Enabled = true
        };

        var now = new DateTime(2026, 4, 13, 20, 0, 0, DateTimeKind.Local);

        Assert.False(disabled.IsActiveAt(now));
        Assert.Equal(0, disabled.RemainingSecondsUntilEnd(now));
        Assert.False(equalTimes.IsActiveAt(now));
        Assert.Equal(0, equalTimes.RemainingSecondsUntilEnd(now));
        Assert.False(badFormat.IsActiveAt(now));
        Assert.Equal(0, badFormat.RemainingSecondsUntilEnd(now));
    }

    [Fact]
    public void RemainingSecondsUntilEnd_CalculatesSameDayAndOvernightAccurately()
    {
        var sameDay = new FocusScheduleItem
        {
            DaysOfWeek = [1],
            StartTime = "19:00",
            EndTime = "21:00",
            Enabled = true
        };

        var monday201530 = new DateTime(2026, 4, 13, 20, 15, 30, DateTimeKind.Local);
        // 44 minutes + 30 seconds = 2670s
        Assert.Equal(2670, sameDay.RemainingSecondsUntilEnd(monday201530));
        Assert.Equal(0, sameDay.RemainingSecondsUntilEnd(new DateTime(2026, 4, 13, 18, 0, 0, DateTimeKind.Local)));

        var overnight = new FocusScheduleItem
        {
            DaysOfWeek = [1],
            StartTime = "22:00",
            EndTime = "06:00",
            Enabled = true
        };

        var monday2300 = new DateTime(2026, 4, 13, 23, 0, 0, DateTimeKind.Local);
        // 7 hours = 25200s
        Assert.Equal(25200, overnight.RemainingSecondsUntilEnd(monday2300));

        var tuesday053015 = new DateTime(2026, 4, 14, 5, 30, 15, DateTimeKind.Local);
        // 29 minutes + 45 seconds = 1785s
        Assert.Equal(1785, overnight.RemainingSecondsUntilEnd(tuesday053015));
    }
}
