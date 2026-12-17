using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIMS.Models.Entities
{
    public class Course
    {
        public static readonly string[] DefaultSemesters =
        {
            "Semester 1",
            "Semester 2",
            "Semester 3",
            "Semester 4",
            "Elective"
        };

        [Key]
        public Guid CourseId { get; set; } = Guid.NewGuid();

        [Required, MaxLength(20)]
        public string CourseCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string CourseName { get; set; } = string.Empty;

        [Required, MaxLength(50)]
        public string Semester { get; set; } = "Semester 1";

        public int Credits { get; set; }

        [MaxLength(100)]
        public string ScheduleTime { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Room { get; set; } = string.Empty;

        public Guid? FacultyId { get; set; }

        [Timestamp]
        public byte[]? RowVersion { get; set; }

        // Navigation Properties
        [ForeignKey(nameof(FacultyId))]
        public virtual Faculty? Faculty { get; set; }

        public virtual ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
    }
}
