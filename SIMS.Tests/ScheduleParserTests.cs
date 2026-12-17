using System;
using SIMS.Services.Helpers;
using Xunit;

namespace SIMS.Tests
{
    public class ScheduleParserTests
    {
        [Fact]
        public void Parse_MultiDayStandardSchedule_ReturnsOrderedSlotsWithExactTimesAndDuration()
        {
            var result = ScheduleParser.Parse("Mon, Wed (09:00 - 11:30)");

            Assert.True(result.IsParsed);
            Assert.Equal(2, result.Slots.Count);

            Assert.Equal(DayOfWeek.Monday, result.Slots[0].DayOfWeek);
            Assert.Equal("Mon", result.Slots[0].DayShortName);
            Assert.Equal("Monday", result.Slots[0].DayFullName);
            Assert.Equal(new TimeSpan(9, 0, 0), result.Slots[0].StartTime);
            Assert.Equal(new TimeSpan(11, 30, 0), result.Slots[0].EndTime);
            Assert.Equal("09:00 - 11:30", result.Slots[0].TimeRange);
            Assert.Equal(2.5, result.Slots[0].DurationHours);

            Assert.Equal(DayOfWeek.Wednesday, result.Slots[1].DayOfWeek);
            Assert.Equal("Wed", result.Slots[1].DayShortName);
            Assert.Equal("09:00 - 11:30", result.Slots[1].TimeRange);
        }

        [Fact]
        public void Parse_SingleDayWithAmPmFormat_ExtractsCorrectSlot()
        {
            var result = ScheduleParser.Parse("Friday 1:30 PM - 3:30 PM");

            Assert.True(result.IsParsed);
            var slot = Assert.Single(result.Slots);
            Assert.Equal(DayOfWeek.Friday, slot.DayOfWeek);
            Assert.Equal("Fri", slot.DayShortName);
            Assert.Equal(new TimeSpan(13, 30, 0), slot.StartTime);
            Assert.Equal(new TimeSpan(15, 30, 0), slot.EndTime);
            Assert.Equal("13:30 - 15:30", slot.TimeRange);
            Assert.Equal(2.0, slot.DurationHours);
        }

        [Fact]
        public void Parse_UnsortedDaysWithDuplicates_OrdersByAcademicWeekWithoutDuplicates()
        {
            var result = ScheduleParser.Parse("Thu, Tue, Thursday (13:30 - 15:30)");

            Assert.True(result.IsParsed);
            Assert.Equal(2, result.Slots.Count);
            Assert.Equal(DayOfWeek.Tuesday, result.Slots[0].DayOfWeek);
            Assert.Equal(DayOfWeek.Thursday, result.Slots[1].DayOfWeek);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("TBA")]
        [InlineData("Mon, Wed (invalid-time)")]
        [InlineData("Mon (14:00 - 12:00)")]
        [InlineData("Mon (10:00 - 10:00)")]
        [InlineData("09:00 - 11:00")]
        public void Parse_InvalidOrBlankInputs_ReturnsUnparsedWithoutThrowing(string? rawSchedule)
        {
            var result = ScheduleParser.Parse(rawSchedule);

            Assert.False(result.IsParsed);
            Assert.Empty(result.Slots);
        }

        [Theory]
        [InlineData(DayOfWeek.Monday, "Mon", "MO")]
        [InlineData(DayOfWeek.Tuesday, "Tue", "TU")]
        [InlineData(DayOfWeek.Wednesday, "Wed", "WE")]
        [InlineData(DayOfWeek.Thursday, "Thu", "TH")]
        [InlineData(DayOfWeek.Friday, "Fri", "FR")]
        [InlineData(DayOfWeek.Saturday, "Sat", "SA")]
        [InlineData(DayOfWeek.Sunday, "Sun", "SU")]
        public void DayHelpers_ValidDayOfWeek_ReturnExpectedShortNameAndIcsCode(
            DayOfWeek day,
            string expectedShortName,
            string expectedIcsCode)
        {
            Assert.Equal(expectedShortName, ScheduleParser.GetDayShortName(day));
            Assert.Equal(expectedIcsCode, ScheduleParser.GetIcsByDayCode(day));
            Assert.Equal(day.ToString(), ScheduleParser.GetDayFullName(day));
        }

        [Theory]
        [InlineData("Sun (09:00 - 11:30)")]
        [InlineData("Sunday 14:00 - 16:00")]
        public void Parse_SundaySchedules_ParsesSundaySlot(string rawSchedule)
        {
            var result = ScheduleParser.Parse(rawSchedule);
            Assert.True(result.IsParsed);
            Assert.Single(result.Slots);
            Assert.Equal(DayOfWeek.Sunday, result.Slots[0].DayOfWeek);
        }

        [Fact]
        public void HasOverlap_ConflictingAndNonConflictingSchedules_DetectsAccurately()
        {
            Assert.True(ScheduleParser.HasOverlap("Mon, Wed (09:00 - 11:00)", "Wed, Fri (10:30 - 12:30)"));
            Assert.False(ScheduleParser.HasOverlap("Mon, Wed (09:00 - 11:00)", "Mon, Wed (11:00 - 13:00)"));
            Assert.False(ScheduleParser.HasOverlap("Mon, Wed (09:00 - 11:00)", "Tue, Thu (09:00 - 11:00)"));
        }

        [Fact]
        public void Parse_SingleSidedAmPmRanges_InfersMeridiemCorrectly()
        {
            var afternoon = ScheduleParser.Parse("Mon (1:30 - 3:30 PM)");
            Assert.True(afternoon.IsParsed);
            var afternoonSlot = Assert.Single(afternoon.Slots);
            Assert.Equal(new TimeSpan(13, 30, 0), afternoonSlot.StartTime);
            Assert.Equal(new TimeSpan(15, 30, 0), afternoonSlot.EndTime);
            Assert.Equal(2.0, afternoonSlot.DurationHours);

            var noonCrossing = ScheduleParser.Parse("Tue (11:00 - 1:00 PM)");
            Assert.True(noonCrossing.IsParsed);
            var noonSlot = Assert.Single(noonCrossing.Slots);
            Assert.Equal(new TimeSpan(11, 0, 0), noonSlot.StartTime);
            Assert.Equal(new TimeSpan(13, 0, 0), noonSlot.EndTime);

            var morning = ScheduleParser.Parse("Wed (9:00 - 11:30 AM)");
            Assert.True(morning.IsParsed);
            var morningSlot = Assert.Single(morning.Slots);
            Assert.Equal(new TimeSpan(9, 0, 0), morningSlot.StartTime);
            Assert.Equal(new TimeSpan(11, 30, 0), morningSlot.EndTime);

            // Reversed afternoon range must be rejected rather than warped into 03:30 AM
            var reversedPm = ScheduleParser.Parse("Mon (3:30 - 1:30 PM)");
            Assert.False(reversedPm.IsParsed);
        }

        [Fact]
        public void Parse_HyphenatedDayRanges_ExpandsAllInclusiveDaysAndRejectsReversedRange()
        {
            var weekdays = ScheduleParser.Parse("Mon-Fri (09:00 - 11:00)");
            Assert.True(weekdays.IsParsed);
            Assert.Equal(5, weekdays.Slots.Count);
            Assert.Equal(DayOfWeek.Monday, weekdays.Slots[0].DayOfWeek);
            Assert.Equal(DayOfWeek.Tuesday, weekdays.Slots[1].DayOfWeek);
            Assert.Equal(DayOfWeek.Wednesday, weekdays.Slots[2].DayOfWeek);
            Assert.Equal(DayOfWeek.Thursday, weekdays.Slots[3].DayOfWeek);
            Assert.Equal(DayOfWeek.Friday, weekdays.Slots[4].DayOfWeek);

            var reversed = ScheduleParser.Parse("Fri-Mon (09:00 - 11:00)");
            Assert.False(reversed.IsParsed);
        }

        [Fact]
        public void Parse_MultiSlotScheduleWithDifferentTimes_ParsesAllSlotsAccuratelyAndRejectsMalformed()
        {
            var multi = ScheduleParser.Parse("Mon (09:00 - 11:00), Wed (13:00 - 15:00)");
            Assert.True(multi.IsParsed);
            Assert.Equal(2, multi.Slots.Count);

            Assert.Equal(DayOfWeek.Monday, multi.Slots[0].DayOfWeek);
            Assert.Equal(new TimeSpan(9, 0, 0), multi.Slots[0].StartTime);
            Assert.Equal(new TimeSpan(11, 0, 0), multi.Slots[0].EndTime);

            Assert.Equal(DayOfWeek.Wednesday, multi.Slots[1].DayOfWeek);
            Assert.Equal(new TimeSpan(13, 0, 0), multi.Slots[1].StartTime);
            Assert.Equal(new TimeSpan(15, 0, 0), multi.Slots[1].EndTime);

            // Overlap check works on second slot specifically
            Assert.True(ScheduleParser.HasOverlap("Mon (09:00 - 11:00), Wed (13:00 - 15:00)", "Wed (14:00 - 16:00)"));
            Assert.False(ScheduleParser.HasOverlap("Mon (09:00 - 11:00), Wed (13:00 - 15:00)", "Wed (09:00 - 11:00)"));

            // Malformed multi-slot missing day before second time range must fail cleanly
            Assert.False(ScheduleParser.Parse("Mon (09:00 - 11:00), (13:00 - 15:00)").IsParsed);
            // Trailing day without a time range must fail cleanly
            Assert.False(ScheduleParser.Parse("Mon (09:00 - 11:00), Wed (13:00 - 15:00), Fri").IsParsed);
        }
    }
}
