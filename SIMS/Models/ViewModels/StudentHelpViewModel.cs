using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultyAdvisorCardViewModel
    {
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public List<string> CoursesTaught { get; set; } = new();
        public bool IsCurrentInstructor { get; set; }
    }

    public class SupportTicketItemViewModel
    {
        public Guid Id { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Priority { get; set; } = "Normal";
        public string Status { get; set; } = "Open";
        public string TargetFacultyName { get; set; } = "General Support";
        public string? TargetFacultyEmail { get; set; }
        public DateTime? PreferredMeetingDate { get; set; }
        public string? ResponseMessage { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool CanClose { get; set; }
    }

    public class FaqItemViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Question { get; set; } = string.Empty;
        public string Answer { get; set; } = string.Empty;
    }

    public class CreateSupportTicketInputModel
    {
        [Required(ErrorMessage = "Please select a request category.")]
        [StringLength(50)]
        public string Category { get; set; } = "Academic Advising";

        public Guid? TargetFacultyId { get; set; }

        [Required(ErrorMessage = "Please select a priority level.")]
        [StringLength(20)]
        public string Priority { get; set; } = "Normal";

        [Required(ErrorMessage = "Subject is required.")]
        [StringLength(150, MinimumLength = 5, ErrorMessage = "Subject must be between 5 and 150 characters.")]
        public string Subject { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please describe your request or question.")]
        [StringLength(1500, MinimumLength = 10, ErrorMessage = "Message must be between 10 and 1500 characters.")]
        public string Message { get; set; } = string.Empty;

        public DateTime? PreferredMeetingDate { get; set; }
    }

    public class StudentHelpViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;

        public int EnrolledCoursesCount { get; set; }
        public int OpenTicketsCount { get; set; }
        public int ResolvedTicketsCount { get; set; }
        public int TotalTicketsCount { get; set; }
        public int AdvisorsCount { get; set; }

        public List<FacultyAdvisorCardViewModel> Advisors { get; set; } = new();
        public List<SupportTicketItemViewModel> Tickets { get; set; } = new();
        public List<FaqItemViewModel> Faqs { get; set; } = new();
        public List<StudentNotificationItemViewModel> Notifications { get; set; } = new();

        public CreateSupportTicketInputModel CreateTicketInput { get; set; } = new();

        public string StatusFilter { get; set; } = "All";
        public string? SearchQuery { get; set; }
    }
}
