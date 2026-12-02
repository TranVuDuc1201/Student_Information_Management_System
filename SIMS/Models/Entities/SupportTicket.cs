using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIMS.Models.Entities
{
    public class SupportTicket
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required, MaxLength(30)]
        public string TicketCode { get; set; } = string.Empty;

        [Required]
        public Guid StudentId { get; set; }

        public Guid? TargetFacultyId { get; set; }

        [Required, MaxLength(50)]
        public string Category { get; set; } = "Academic Advising";

        [Required, MaxLength(150)]
        public string Subject { get; set; } = string.Empty;

        [Required, MaxLength(1500)]
        public string Message { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Priority { get; set; } = "Normal";

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Open"; // Open, In Review, Resolved, Closed

        public DateTime? PreferredMeetingDate { get; set; }

        [MaxLength(1500)]
        public string? ResponseMessage { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }

        // Navigation Properties
        [ForeignKey(nameof(StudentId))]
        public virtual Student Student { get; set; } = null!;

        [ForeignKey(nameof(TargetFacultyId))]
        public virtual Faculty? TargetFaculty { get; set; }
    }
}
