
using System;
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
}
