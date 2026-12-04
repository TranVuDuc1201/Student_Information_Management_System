
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class CreateCourseInputModel
    {
        [Required(ErrorMessage = "Course code is required.")]
        public string CourseCode { get; set; } = string.Empty;

        [Required(ErrorMessage = "Course name is required.")]
        public string CourseName { get; set; } = string.Empty;

        [Range(1, 6, ErrorMessage = "Credits must be between 1 and 6.")]
        public int Credits { get; set; } = 3;

        public string? ScheduleTime { get; set; } = string.Empty;

        public string? Room { get; set; } = string.Empty;

        public Guid? FacultyId { get; set; }
    }

    public class UpdateCourseInputModel : CreateCourseInputModel
    {
        public Guid CourseId { get; set; }
    }

    // Member 3 - Task 3.2: Audit Logs
    public class AdminAuditLogsViewModel
    {
        public string AdminName { get; set; } = string.Empty;

        public string SearchQuery { get; set; } = string.Empty;

        public string SelectedRole { get; set; } = "All";

        public string SelectedSeverity { get; set; } = "All";

        public int TotalLogs { get; set; }

        public int InfoCount { get; set; }

        public int WarningCount { get; set; }

        public int CriticalCount { get; set; }

        public List<SystemAuditLogViewModel> AuditLogs { get; set; } = new();
    }
}
