using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultyAssignedCourseCardViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;

        public int EnrolledCount { get; set; }
        public int MaxCapacity { get; set; } = 40;
        public int SeatFillPercentage { get; set; }

        public int GradedCount { get; set; }
        public int PendingGradesCount { get; set; }
        public double? ClassAverageScore { get; set; }
        public double? ClassAverageAttendanceRate { get; set; }
        public int RecordedAttendanceSessionsCount { get; set; }

        public List<string> StudentInitialsPreview { get; set; } = new();
    }

    public class FacultyCoursesViewModel
    {
        // Faculty Header & Sidebar Badges
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; }

        // Unfiltered KPI Summary Strip Metrics
        public int TotalAssignedCourses { get; set; }
        public int TotalActiveStudents { get; set; }
        public int TotalTeachingCredits { get; set; }
        public double EstimatedWeeklyTeachingHours { get; set; }
        public double? OverallAverageClassScore { get; set; }
        public int TotalPendingGrades { get; set; }

        // Filtered Course Cards
        public List<FacultyAssignedCourseCardViewModel> Courses { get; set; } = new();

        // Filter State
        public string SearchQuery { get; set; } = string.Empty;
    }

    public class UpdateCourseLogisticsInputModel
    {
        [Required]
        public Guid CourseId { get; set; }

        [Required(ErrorMessage = "Schedule time is required.")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Schedule time must be between 3 and 100 characters.")]
        public string ScheduleTime { get; set; } = string.Empty;

        [Required(ErrorMessage = "Room location is required.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Room location must be between 2 and 100 characters.")]
        public string Room { get; set; } = string.Empty;
    }

    public class SendCourseAnnouncementInputModel
    {
        [Required]
        public Guid CourseId { get; set; }

        [Required(ErrorMessage = "Announcement category is required.")]
        public string Category { get; set; } = "Notice";

        [Required(ErrorMessage = "Announcement title is required.")]
        [StringLength(120, MinimumLength = 3, ErrorMessage = "Title must be between 3 and 120 characters.")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Announcement message is required.")]
        [StringLength(800, MinimumLength = 5, ErrorMessage = "Message must be between 5 and 800 characters.")]
        public string Message { get; set; } = string.Empty;
    }
}
