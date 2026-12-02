using System;
using System.Collections.Generic;

namespace SIMS.Models.ViewModels
{
    public class CourseFilterOptionViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
    }

    public class CourseAttendanceSummaryViewModel
    {
        public Guid CourseId { get; set; }
        public Guid EnrollmentId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string InstructorName { get; set; } = string.Empty;
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;

        public int TotalRecordedSessions { get; set; }
        public int PlannedCourseSessions { get; set; } = 20;
        public int PresentCount { get; set; }
        public int LateCount { get; set; }
        public int AbsentCount { get; set; }
        public int ExcusedCount { get; set; }

        public double AttendanceRate { get; set; }
        public double? AttendanceScore { get; set; }

        public int MaxAllowedAbsences { get; set; } = 4;
        public int RemainingAllowedAbsences { get; set; } = 4;
        public string EligibilityStatus { get; set; } = "Pending"; // Eligible, Warning, At Risk, Pending
    }

    public class AttendanceLogItemViewModel
    {
        public Guid Id { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int SessionNumber { get; set; }
        public DateTime SessionDate { get; set; }
        public string TimeSlot { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string Status { get; set; } = "Present";
        public string InstructorName { get; set; } = string.Empty;
        public string? InstructorNote { get; set; }
        public DateTime RecordedAt { get; set; }
    }

    public class StudentAttendanceViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public string AcademicYear { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;

        public int EnrolledCoursesCount { get; set; }
        public double OverallAttendanceRate { get; set; }
        public int TotalSessionsRecorded { get; set; }
        public int PresentCount { get; set; }
        public int LateCount { get; set; }
        public int AbsentCount { get; set; }
        public int ExcusedCount { get; set; }

        public string AttendanceStanding { get; set; } = "Pending";
        public int CoursesAtRiskCount { get; set; }
        public int CoursesWarningCount { get; set; }
        public double MinimumRequiredRate { get; set; } = 80.0;

        public List<CourseAttendanceSummaryViewModel> CourseSummaries { get; set; } = new();
        public List<AttendanceLogItemViewModel> AttendanceLogs { get; set; } = new();
        public List<CourseFilterOptionViewModel> EnrolledCourseOptions { get; set; } = new();
        public List<StudentNotificationItemViewModel> Notifications { get; set; } = new();

        public Guid? SelectedCourseId { get; set; }
        public string StatusFilter { get; set; } = "All";
        public string? SearchQuery { get; set; }
    }
}
