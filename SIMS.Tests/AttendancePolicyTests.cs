using SIMS.Services.Helpers;
using Xunit;

namespace SIMS.Tests
{
    public class AttendancePolicyTests
    {
        [Fact]
        public void CalculateAttendanceRate_PresentLateExcused_CountsAllThreeAsAttended()
        {
            // (12 Present + 2 Late + 2 Excused) / 20 = 16 / 20 = 80.0%
            var rate = AttendancePolicyHelper.CalculateAttendanceRate(
                presentCount: 12,
                lateCount: 2,
                excusedCount: 2,
                totalSessions: 20);

            Assert.Equal(80.0, rate, precision: 1);
            Assert.True(AttendancePolicyHelper.MeetsMinimumAttendance(12, 2, 2, 20));
        }

        [Theory]
        [InlineData(79.9, 1, 20, true)]
        [InlineData(80.0, 4, 20, false)]
        [InlineData(85.0, 5, 20, true)]
        [InlineData(0.0, 0, 0, false)]
        public void IsAtRisk_BoundaryRatesAndAbsenceLimits_EvaluatesEligibilityCorrectly(
            double attendanceRate,
            int absentCount,
            int totalSessions,
            bool expectedAtRisk)
        {
            var actual = AttendancePolicyHelper.IsAtRisk(attendanceRate, absentCount, totalSessions);

            Assert.Equal(expectedAtRisk, actual);
        }

        [Theory]
        [InlineData(0, 4, false)]
        [InlineData(3, 1, false)]
        [InlineData(4, 0, false)]
        [InlineData(5, 0, true)]
        [InlineData(10, 0, true)]
        public void AbsenceLimit_MaxFourOutOfTwenty_ClampsRemainingAtZeroAndFlagsExcess(
            int absentCount,
            int expectedRemaining,
            bool expectedExceeded)
        {
            Assert.Equal(expectedRemaining, AttendancePolicyHelper.CalculateRemainingAllowedAbsences(absentCount));
            Assert.Equal(expectedExceeded, AttendancePolicyHelper.HasExceededAbsenceLimit(absentCount));
        }

        [Fact]
        public void CalculateAttendancePercentage_ZeroOrNegativeTotalSessions_ReturnsZeroWithoutDivideByZero()
        {
            Assert.Equal(0.0, AttendancePolicyHelper.CalculateAttendancePercentage(5, 1, 0, 0));
            Assert.Equal(0.0, AttendancePolicyHelper.CalculateAttendancePercentage(5, 1, 0, -3));
            Assert.Equal(0.0, AttendancePolicyHelper.CalculateAttendanceRate(0, 0, 0, 0));
            Assert.False(AttendancePolicyHelper.MeetsMinimumAttendance(0, 0, 0, 0));
        }

        [Theory]
        [InlineData(100.0, 10.0)]
        [InlineData(87.5, 8.8)]
        [InlineData(80.0, 8.0)]
        [InlineData(0.0, 0.0)]
        public void CalculateAttendanceScore_OutOfTen_RoundsToOneDecimalPlace(
            double attendanceRate,
            double expectedScore)
        {
            Assert.Equal(expectedScore, AttendancePolicyHelper.CalculateAttendanceScore(attendanceRate), precision: 1);
        }

        [Fact]
        public void CalculateAbsentCount_AttendedExceedsTotal_ClampsAtZero()
        {
            Assert.Equal(4, AttendancePolicyHelper.CalculateAbsentCount(20, 14, 1, 1));
            Assert.Equal(0, AttendancePolicyHelper.CalculateAbsentCount(10, 8, 2, 2));
        }
    }
}
