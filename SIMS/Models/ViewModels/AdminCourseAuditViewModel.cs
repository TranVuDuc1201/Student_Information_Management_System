
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    // Task 3.1 - Create Course
    public class CreateCourseInputModel
    {
        [Required(ErrorMessage = "Course code is required.")]
        [StringLength(20, MinimumLength = 2, ErrorMessage = "Course code must be between 2 and 20 characters.")]
        public string CourseCode { get; set; } = string.Empty;

        [Required(ErrorMessage = "Course name is required.")]
        [StringLength(200, ErrorMessage = "Course name must not exceed 200 characters.")]
        public string CourseName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Semester is required.")]
        [StringLength(50, ErrorMessage = "Semester must not exceed 50 characters.")]
        public string Semester { get; set; } = "Semester 1";

        [Range(1, 6, ErrorMessage = "Credits must be between 1 and 6.")]
        public int Credits { get; set; } = 3;

        [Required(ErrorMessage = "Schedule time is required.")]
        [StringLength(100, ErrorMessage = "Schedule time must not exceed 100 characters.")]
        public string ScheduleTime { get; set; } = string.Empty;

        [Required(ErrorMessage = "Room is required.")]
        [StringLength(100, ErrorMessage = "Room must not exceed 100 characters.")]
        public string Room { get; set; } = string.Empty;

        public Guid? FacultyId { get; set; }
    }

    // Task 3.1 - Update Course
    public class UpdateCourseInputModel : CreateCourseInputModel
    {
        public Guid CourseId { get; set; }
    }

    // Task 3.2 - Audit Logs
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

        public PaginatedList<SystemAuditLogViewModel> PaginatedLogs { get; set; } =
            new(System.Array.Empty<SystemAuditLogViewModel>(), 0, 1, 20);

        public List<SystemAuditLogViewModel> AuditLogs { get; set; } = new();
    }

    // Task 3.3 - Admin Change Password
    public class ChangeAdminPasswordInputModel
    {
        [Required(ErrorMessage = "Current password is required.")]
        [DataType(DataType.Password)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "New password is required.")]
        [MinLength(8, ErrorMessage = "New password must contain at least 8 characters.")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please confirm your new password.")]
        [DataType(DataType.Password)]
        [Compare(nameof(NewPassword),
            ErrorMessage = "Passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    // Task 3.3 - Admin Settings
    public class AdminSettingsViewModel
    {
        public string AdminName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public ChangeAdminPasswordInputModel PasswordInput { get; set; }
            = new();
    }
}
