using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIMS.Models.Entities
{
    public class AttendanceRecord
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public Guid EnrollmentId { get; set; }

        public int SessionNumber { get; set; }

        public DateTime SessionDate { get; set; }

        [Required, MaxLength(50)]
        public string TimeSlot { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Room { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Present"; // Present, Late, Absent, Excused

        [MaxLength(300)]
        public string? InstructorNote { get; set; }

        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

        // Navigation Property
        [ForeignKey(nameof(EnrollmentId))]
        public virtual Enrollment Enrollment { get; set; } = null!;
    }
}
