using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class AdminSupportTicketItemViewModel
    {
        public Guid Id { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public string Category { get; set; } = "Academic Advising";
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Priority { get; set; } = "Normal";
        public string Status { get; set; } = "Open";
        public DateTime? PreferredMeetingDate { get; set; }
        public string? ResponseMessage { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentFullName { get; set; } = string.Empty;
        public string StudentEmail { get; set; } = string.Empty;
        public string StudentProgram { get; set; } = string.Empty;
        public string StudentStatus { get; set; } = "Active";

        public bool IsClosed => string.Equals(Status, "Closed", StringComparison.OrdinalIgnoreCase);
        public bool IsActionable => string.Equals(Status, "Open", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Status, "In Review", StringComparison.OrdinalIgnoreCase);
    }

    public class AdminSupportTicketsViewModel
    {
        public string AdminName { get; set; } = string.Empty;
        public int TotalStudents { get; set; }
        public int TotalFaculty { get; set; }
        public int ActiveCourses { get; set; }
        public int TotalEnrollments { get; set; }

        public int TotalCount { get; set; }
        public int OpenCount { get; set; }
        public int InReviewCount { get; set; }
        public int ResolvedCount { get; set; }
        public int ClosedCount { get; set; }
        public int UrgentActiveCount { get; set; }

        public int PendingCount => OpenCount + InReviewCount;

        public string StatusFilter { get; set; } = "All";
        public string CategoryFilter { get; set; } = "All";
        public string PriorityFilter { get; set; } = "All";
        public string SearchQuery { get; set; } = string.Empty;

        public List<string> AvailableCategories { get; set; } = new();
        public List<AdminSupportTicketItemViewModel> Tickets { get; set; } = new();
    }

    public class AdminRespondSupportTicketInputModel
    {
        [Required]
        public Guid TicketId { get; set; }

        [Required]
        [StringLength(30)]
        public string Status { get; set; } = "Resolved";

        [Required(ErrorMessage = "Response message is required.")]
        [StringLength(1500, MinimumLength = 5, ErrorMessage = "Response message must be between 5 and 1500 characters.")]
        public string ResponseMessage { get; set; } = string.Empty;

        public string? ReturnStatusFilter { get; set; }
        public string? ReturnCategoryFilter { get; set; }
        public string? ReturnPriorityFilter { get; set; }
        public string? ReturnSearchQuery { get; set; }
    }

    public class AdminUpdateSupportTicketStatusInputModel
    {
        [Required]
        public Guid TicketId { get; set; }

        [Required]
        [StringLength(30)]
        public string Status { get; set; } = "In Review";

        public string? ReturnStatusFilter { get; set; }
        public string? ReturnCategoryFilter { get; set; }
        public string? ReturnPriorityFilter { get; set; }
        public string? ReturnSearchQuery { get; set; }
    }
}
