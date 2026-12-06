using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class FacultySidebarViewModel
    {
        public string ActiveMenu { get; set; } = "Gradebook";
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; }
    }

    public class FacultyCourseOptionViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public int EnrolledCount { get; set; }
    }

    public class FacultyStudentGradeRowViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentFullName { get; set; } = string.Empty;
        public string StudentEmail { get; set; } = string.Empty;

        public double? AttendanceScore { get; set; }
        public double? MidtermScore { get; set; }
        public double? AssignmentScore { get; set; }
        public double? FinalScore { get; set; }
        public double? TotalScore { get; set; }

        public string LetterGrade { get; set; } = "N/A";
        public string Status { get; set; } = "Draft";
        public string? Note { get; set; }
    }

    public class FacultyGradebookViewModel
    {
        // Logged-in Faculty Header Info
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public int PendingAdvisingCount { get; set; }

        // Assigned Courses & Active Course Selection
        public List<FacultyCourseOptionViewModel> AssignedCourses { get; set; } = new();
        public FacultyCourseOptionViewModel? SelectedCourse { get; set; }

        // KPI Strip Metrics for Selected Course
        public int TotalEnrolled { get; set; }
        public int GradedEntriesCount { get; set; }
        public int PendingSubmissionsCount { get; set; }
        public double ClassAverageScore { get; set; }
        public double ClassAverageGpa { get; set; }
        public double PassRatePercentage { get; set; }

        // Gradebook Rows
        public List<FacultyStudentGradeRowViewModel> StudentGrades { get; set; } = new();
    }

    public class SaveGradebookInputModel
    {
        [Required]
        public Guid CourseId { get; set; }

        /// <summary>"draft" saves component scores without publishing; "publish" finalizes grades, updates GPA, and notifies students.</summary>
        public string SubmitAction { get; set; } = "publish";

        public bool AllowOverwriteSubmitted { get; set; }

        public List<StudentGradeUpdateInput> Grades { get; set; } = new();
    }

    public class StudentGradeUpdateInput
    {
        [Required]
        public Guid EnrollmentId { get; set; }

        [Range(0, 10, ErrorMessage = "Attendance score must be between 0 and 10.")]
        public double? AttendanceScore { get; set; }

        [Range(0, 30, ErrorMessage = "Midterm score must be between 0 and 30.")]
        public double? MidtermScore { get; set; }

        [Range(0, 20, ErrorMessage = "Assignment score must be between 0 and 20.")]
        public double? AssignmentScore { get; set; }

        [Range(0, 40, ErrorMessage = "Final exam score must be between 0 and 40.")]
        public double? FinalScore { get; set; }

        [StringLength(300, ErrorMessage = "Faculty note cannot exceed 300 characters.")]
        public string? Note { get; set; }
    }
}
