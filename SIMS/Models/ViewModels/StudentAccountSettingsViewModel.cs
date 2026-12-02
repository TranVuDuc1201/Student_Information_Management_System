using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class UpdateProfileInputModel
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Institutional email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [StringLength(100, ErrorMessage = "Email must not exceed 100 characters.")]
        [Display(Name = "Institutional Email")]
        public string Email { get; set; } = string.Empty;
    }

    public class ChangePasswordInputModel
    {
        [Required(ErrorMessage = "Current password is required.")]
        [DataType(DataType.Password)]
        [Display(Name = "Current Password")]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "New password is required.")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "New password must be at least 8 characters long.")]
        [DataType(DataType.Password)]
        [Display(Name = "New Password")]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please confirm your new password.")]
        [Compare(nameof(NewPassword), ErrorMessage = "The new password and confirmation password do not match.")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm New Password")]
        public string ConfirmNewPassword { get; set; } = string.Empty;
    }

    public class AccountNotificationItemViewModel
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Category { get; set; } = "General";
        public bool IsUnread { get; set; }
        public DateTime Timestamp { get; set; }
        public string TimeAgo { get; set; } = string.Empty;
    }

    public class AccountActivityItemViewModel
    {
        public Guid Id { get; set; }
        public string Action { get; set; } = string.Empty;
        public string TargetEntity { get; set; } = string.Empty;
        public string Severity { get; set; } = "Info";
        public DateTime Timestamp { get; set; }
        public string TimeAgo { get; set; } = string.Empty;
    }

    public class StudentAccountSettingsViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public DateTime EnrollmentDate { get; set; }
        public string Status { get; set; } = "Active";
        public double CumulativeGpa { get; set; }
        public string AvatarUrl { get; set; } = string.Empty;

        public int EnrolledCoursesCount { get; set; }
        public int UnreadNotificationsCount { get; set; }

        public string ActiveTab { get; set; } = "profile";

        public UpdateProfileInputModel ProfileInput { get; set; } = new();
        public ChangePasswordInputModel PasswordInput { get; set; } = new();

        public List<AccountNotificationItemViewModel> RecentNotifications { get; set; } = new();
        public List<AccountActivityItemViewModel> RecentSecurityLogs { get; set; } = new();
    }
}
