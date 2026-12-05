namespace SIMS.Services.Helpers
{
    public static class AttendancePolicyHelper
    {
        public const double MinimumAttendancePercentage = 80.0;
        public const int DefaultTotalSessions = 20;
        public const int MaximumAllowedAbsences = 4;

        public static double CalculateAttendancePercentage(
            int presentCount,
            int lateCount,
            int excusedCount,
            int totalSessions = DefaultTotalSessions)
        {
            if (totalSessions <= 0)
            {
                return 0.0;
            }

            var attendedCount = presentCount + lateCount + excusedCount;
            var percentage = attendedCount / (double)totalSessions * 100.0;

            return Math.Clamp(percentage, 0.0, 100.0);
        }

        public static bool MeetsMinimumAttendance(
            int presentCount,
            int lateCount,
            int excusedCount,
            int totalSessions = DefaultTotalSessions)
        {
            return CalculateAttendancePercentage(
                presentCount,
                lateCount,
                excusedCount,
                totalSessions) >= MinimumAttendancePercentage;
        }

        public static bool HasExceededAbsenceLimit(
            int absentCount,
            int maximumAllowedAbsences = MaximumAllowedAbsences)
        {
            return absentCount > maximumAllowedAbsences;
        }

        public static int CalculateAbsentCount(
            int totalSessions,
            int presentCount,
            int lateCount,
            int excusedCount)
        {
            var attendedCount = presentCount + lateCount + excusedCount;
            return Math.Max(0, totalSessions - attendedCount);
        }
    }
}