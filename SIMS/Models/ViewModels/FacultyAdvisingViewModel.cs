using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultyAdvisingTicketItemViewModel
    {
        // Ticket Fields
        public Guid Id { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Priority { get; set; } = "Normal"; // Normal, High, Urgent
        public string Status { get; set; } = "Open"; // Open, In Review, Resolved, Closed
        public DateTime? PreferredMeetingDate { get; set; }
        public string? ResponseMessage { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public bool IsUrgentOrHigh => string.Equals(Priority, "Urgent", StringComparison.OrdinalIgnoreCase)
                                      || string.Equals(Priority, "High", StringComparison.OrdinalIgnoreCase);
        public bool IsActionable => string.Equals(Status, "Open", StringComparison.OrdinalIgnoreCase)
                                    || string.Equals(Status, "In Review", StringComparison.OrdinalIgnoreCase);

        // Student Academic Context
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentFullName { get; set; } = string.Empty;
        public string StudentInitials { get; set; } = string.Empty;
        public string StudentEmail { get; set; } = string.Empty;
        public string StudentProgram { get; set; } = string.Empty;
        public double StudentGpa { get; set; }
        public List<string> SharedCourseCodes { get; set; } = new();
    }

    public class FacultyAdvisingViewModel
    {
        // Faculty Header & Sidebar Badges
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; } // Open + In Review

        // Filter State
        public string StatusFilter { get; set; } = "All"; // All, Open, In Review, Resolved, Closed
        public string PriorityFilter { get; set; } = "All"; // All, Urgent, High, Normal
        public string CategoryFilter { get; set; } = "All";
        public string SearchQuery { get; set; } = string.Empty;
        public List<string> AvailableCategories { get; set; } = new();

        // KPI Summary Strip (computed across all faculty tickets before filters)
        public int OpenTicketsCount { get; set; }
        public int InReviewTicketsCount { get; set; }
        public int ResolvedTicketsCount { get; set; }
        public int UpcomingMeetingsCount { get; set; }

        // Filter Pill Counts
        public int AllCount { get; set; }
        public int OpenCount { get; set; }
        public int InReviewCount { get; set; }
        public int ResolvedCount { get; set; }
        public int ClosedCount { get; set; }
        public int UrgentActiveCount { get; set; }

        // Upcoming Advising Meetings Strip (up to 4 soonest Open/In Review tickets with PreferredMeetingDate)
        public List<FacultyAdvisingTicketItemViewModel> UpcomingMeetings { get; set; } = new();

        // Filtered & Sorted Tickets
        public List<FacultyAdvisingTicketItemViewModel> Tickets { get; set; } = new();
    }

    public class RespondAdvisingTicketInputModel
    {
        [Required]
        public Guid TicketId { get; set; }

        [Required(ErrorMessage = "Target status is required.")]
        public string Status { get; set; } = "Resolved";

        [Required(ErrorMessage = "Advisor response message is required.")]
        [StringLength(1500, MinimumLength = 5, ErrorMessage = "Response message must be between 5 and 1500 characters.")]
        public string ResponseMessage { get; set; } = string.Empty;

        public string? ReturnStatusFilter { get; set; }
    }

    public class UpdateAdvisingStatusInputModel
    {
        [Required]
        public Guid TicketId { get; set; }

        [Required(ErrorMessage = "Target status is required.")]
        public string Status { get; set; } = "In Review";

        public string? ReturnStatusFilter { get; set; }
    }
}
