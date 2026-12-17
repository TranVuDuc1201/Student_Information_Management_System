using System;
using System.Collections.Generic;

namespace SIMS.Models.ViewModels
{
    public class StudentSidebarViewModel
    {
        public string ActiveMenu { get; set; } = "Dashboard";
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;
        public int EnrolledCoursesCount { get; set; }
    }

    public class EnrolledCourseItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string InstructorName { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string Status { get; set; } = "In Progress";

        public double? AttendanceScore { get; set; }
        public double? MidtermScore { get; set; }
        public double? AssignmentScore { get; set; }
        public double? FinalScore { get; set; }
        public double? TotalScore { get; set; }
        public string LetterGrade { get; set; } = "N/A";
        public string? Note { get; set; }

        public int ProgressPercentage { get; set; }
    }

    public class StudentCoursesViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;

        public int TotalEnrolledCount { get; set; }
        public int TotalEnrolledCredits { get; set; }
        public int MaxAllowedCredits { get; set; } = 24;

        public int CreditUtilizationPercentage => MaxAllowedCredits > 0
            ? Math.Min(100, (int)Math.Round((double)TotalEnrolledCredits / MaxAllowedCredits * 100))
            : 0;

        public string? SearchQuery { get; set; }

        public List<EnrolledCourseItemViewModel> EnrolledCourses { get; set; } = new();
        public List<StudentNotificationItemViewModel> Notifications { get; set; } = new();
    }
}
