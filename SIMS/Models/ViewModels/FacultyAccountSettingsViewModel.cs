using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class UpdateFacultyProfileInputModel
    {
        [Required(ErrorMessage = "Faculty name is required.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Faculty name must be between 2 and 100 characters.")]
        public string FacultyName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Institutional email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [StringLength(100, ErrorMessage = "Email address cannot exceed 100 characters.")]
        public string Email { get; set; } = string.Empty;
    }

    public class ChangeFacultyPasswordInputModel
    {
        [Required(ErrorMessage = "Current password is required.")]
        [DataType(DataType.Password)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "New password is required.")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "New password must be at least 8 characters long.")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please confirm your new password.")]
        [Compare(nameof(NewPassword), ErrorMessage = "New password and confirmation do not match.")]
        [DataType(DataType.Password)]
        public string ConfirmNewPassword { get; set; } = string.Empty;
    }

    public class FacultyActivityItemViewModel
    {
        public Guid Id { get; set; }
        public string Action { get; set; } = string.Empty;
        public string TargetEntity { get; set; } = string.Empty;
        public string Severity { get; set; } = "Info";
        public DateTime Timestamp { get; set; }
    }

    public class FacultyCourseSummaryItem
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public int EnrolledCount { get; set; }
    }

    public class FacultyAccountSettingsViewModel
    {
        // Identity & Sidebar Badges
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Initials { get; set; } = "F";
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int TotalActiveStudentsCount { get; set; }
        public int PendingAdvisingCount { get; set; }
        public int ResolvedAdvisingCount { get; set; }

        // Form Input Models
        public UpdateFacultyProfileInputModel ProfileInput { get; set; } = new();
        public ChangeFacultyPasswordInputModel PasswordInput { get; set; } = new();

        // Activity & Course Summaries
        public List<FacultyActivityItemViewModel> RecentSecurityLogs { get; set; } = new();
        public List<FacultyCourseSummaryItem> AssignedCourseSummaries { get; set; } = new();

        // Active Tab State ("profile", "security", or "activity")
        public string ActiveTab { get; set; } = "profile";
    }
}
