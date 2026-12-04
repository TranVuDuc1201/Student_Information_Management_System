using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultyAttendanceStudentRowViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentFullName { get; set; } = string.Empty;
        public string StudentEmail { get; set; } = string.Empty;

        public int RecordedCount { get; set; }
        public double CurrentAttendanceRate { get; set; }
        public double? CurrentAttendanceScore { get; set; }
        public int AbsentCount { get; set; }
        public int RemainingAllowedAbsences { get; set; }
        public bool IsAtRisk { get; set; }

        public string SelectedStatus { get; set; } = "Present"; // Present, Late, Excused, Absent
        public string? InstructorNote { get; set; }
    }

    public class FacultyRecordedSessionSummaryViewModel
    {
        public int SessionNumber { get; set; }
        public DateTime SessionDate { get; set; }
        public string TimeSlot { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public int PresentCount { get; set; }
        public int LateCount { get; set; }
        public int ExcusedCount { get; set; }
        public int AbsentCount { get; set; }
        public int TotalMarked { get; set; }
    }

    public class FacultyAttendanceViewModel
    {
        // Faculty Header & Sidebar Badges
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; }

        // Course Switcher
        public List<FacultyCourseOptionViewModel> AssignedCourses { get; set; } = new();
        public FacultyCourseOptionViewModel? SelectedCourse { get; set; }

        // Session Editing State
        public bool IsEditingExistingSession { get; set; }
        public int ActiveSessionNumber { get; set; } = 1;
        public int NextNewSessionNumber { get; set; } = 1;
        public DateTime SessionDate { get; set; } = DateTime.Today;
        public string TimeSlot { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;

        // KPI Summary Strip (Selected Course)
        public int TotalEnrolled { get; set; }
        public int RecordedSessionsCount { get; set; }
        public int PlannedSessionsCount { get; set; } = 20;
        public double? CourseAverageAttendanceRate { get; set; }
        public int AtRiskStudentsCount { get; set; }

        // Roll Call Rows & Session History
        public List<FacultyAttendanceStudentRowViewModel> StudentRows { get; set; } = new();
        public List<FacultyRecordedSessionSummaryViewModel> RecordedSessions { get; set; } = new();
    }

    public class StudentAttendanceEntryInput
    {
        [Required]
        public Guid EnrollmentId { get; set; }

        [Required(ErrorMessage = "Attendance status is required.")]
        public string Status { get; set; } = "Present";

        [StringLength(300, ErrorMessage = "Instructor note cannot exceed 300 characters.")]
        public string? InstructorNote { get; set; }
    }

    public class SaveAttendanceSessionInputModel
    {
        [Required]
        public Guid CourseId { get; set; }

        [Range(1, 100, ErrorMessage = "Session number must be between 1 and 100.")]
        public int SessionNumber { get; set; }

        [Required(ErrorMessage = "Session date is required.")]
        public DateTime SessionDate { get; set; } = DateTime.Today;

        [Required(ErrorMessage = "Time slot is required.")]
        [StringLength(50, ErrorMessage = "Time slot cannot exceed 50 characters.")]
        public string TimeSlot { get; set; } = string.Empty;

        [Required(ErrorMessage = "Room location is required.")]
        [StringLength(100, ErrorMessage = "Room cannot exceed 100 characters.")]
        public string Room { get; set; } = string.Empty;

        public bool SyncAttendanceScoreToGradebook { get; set; } = true;

        public List<StudentAttendanceEntryInput> Entries { get; set; } = new();
    }
}
