using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultyRosterStudentItemViewModel
    {
        // Identity
        public Guid EnrollmentId { get; set; }
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Initials { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public DateTime EnrollmentDate { get; set; }
        public string StudentStatus { get; set; } = "Active";
        public double CumulativeGpa { get; set; }

        // Course Context
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;

        // Performance Snapshot
        public double? AttendanceScore { get; set; }
        public double? MidtermScore { get; set; }
        public double? AssignmentScore { get; set; }
        public double? FinalScore { get; set; }
        public double? TotalScore { get; set; }
        public string LetterGrade { get; set; } = "N/A";
        public string GradeStatus { get; set; } = "In Progress"; // Submitted / In Progress
        public string? FacultyNote { get; set; }

        // Attendance Snapshot
        public int RecordedSessionsCount { get; set; }
        public int PresentCount { get; set; }
        public int LateCount { get; set; }
        public int ExcusedCount { get; set; }
        public int AbsentCount { get; set; }
        public double AttendanceRate { get; set; }
        public int RemainingAllowedAbsences { get; set; }

        // Risk Flagging
        public bool IsAtRisk { get; set; }
        public string? RiskReason { get; set; }
    }

    public class FacultyRosterViewModel
    {
        // Faculty Header & Sidebar Badges
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; }

        // Course Scope Selector
        public List<FacultyCourseOptionViewModel> AssignedCourses { get; set; } = new();
        public Guid? SelectedCourseId { get; set; }
        public string SelectedCourseLabel { get; set; } = "All Assigned Courses";

        // Filter State
        public string StandingFilter { get; set; } = "All"; // All, GoodStanding, AtRisk, PendingGrade, Graded
        public string SearchQuery { get; set; } = string.Empty;

        // KPI Summary Strip (computed over selected course scope before standing/search filters)
        public int TotalEnrollmentsCount { get; set; }
        public int UniqueStudentsCount { get; set; }
        public double? AverageStudentGpa { get; set; }
        public double? AverageAttendanceRate { get; set; }
        public int AtRiskCount { get; set; }

        // Filter Pill Counts
        public int AllCount { get; set; }
        public int GoodStandingCount { get; set; }
        public int PendingGradeCount { get; set; }
        public int GradedCount { get; set; }

        // Roster Rows
        public List<FacultyRosterStudentItemViewModel> RosterEntries { get; set; } = new();
    }

    public class SendStudentMessageInputModel
    {
        [Required]
        public Guid EnrollmentId { get; set; }

        public Guid? ReturnCourseId { get; set; }

        [Required(ErrorMessage = "Message category is required.")]
        public string Category { get; set; } = "Notice";

        [Required(ErrorMessage = "Message title is required.")]
        [StringLength(120, MinimumLength = 3, ErrorMessage = "Title must be between 3 and 120 characters.")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Message body is required.")]
        [StringLength(800, MinimumLength = 5, ErrorMessage = "Message must be between 5 and 800 characters.")]
        public string Message { get; set; } = string.Empty;
    }
}
