using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class AdminSidebarViewModel
    {
        public string ActiveMenu { get; set; } = "Dashboard";
        public string AdminName { get; set; } = "System Administrator";
        public int TotalStudents { get; set; }
        public int TotalFaculty { get; set; }
        public int ActiveCourses { get; set; }
        public int? TotalEnrollments { get; set; }
        public int? OpenSupportTicketsCount { get; set; }
    }

    public class StudentRecordItemViewModel
    {
        public Guid Id { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public DateTime EnrollmentDate { get; set; }
        public string Status { get; set; } = "Active"; // Active, Suspended, Graduated
        public double Gpa { get; set; }
    }

    public class SystemAuditLogViewModel
    {
        public Guid Id { get; set; }
        public string Action { get; set; } = string.Empty;
        public string PerformedBy { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string TargetEntity { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }
        public string TimeAgo { get; set; } = string.Empty;
        public string Severity { get; set; } = "Info"; // Info, Warning, Critical
    }

    public class CreateStudentInputModel
    {
        [Required, StringLength(20)]
        public string StudentCode { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress, StringLength(100)]
        public string? Email { get; set; }
        [StringLength(100)]
        public string Program { get; set; } = "Software Engineering";
        public string DegreeLevel { get; set; } = "Undergraduate";
        public DateTime EnrollmentDate { get; set; } = DateTime.UtcNow;
        [Required(ErrorMessage = "Initial password is required"), StringLength(72, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters")]
        public string Password { get; set; } = string.Empty;

        [StringLength(50)]
        public string? InitialSemester { get; set; }
    }

    public class UpdateStudentInputModel
    {
        [Required]
        public Guid Id { get; set; }
        [Required, StringLength(100)]
        public string FullName { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(100)]
        public string Email { get; set; } = string.Empty;
        [Required, StringLength(100)]
        public string Program { get; set; } = string.Empty;
        [Required, RegularExpression("^(Active|Graduated|Suspended|Archived)$")]
        public string Status { get; set; } = string.Empty;
    }

    public class UpdateFacultyInputModel
    {
        [Required]
        public Guid FacultyId { get; set; }
        [Required, StringLength(100)]
        public string FacultyName { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(100)]
        public string Email { get; set; } = string.Empty;
        [Required, StringLength(100)]
        public string Department { get; set; } = string.Empty;
    }

    public class FacultyRecordItemViewModel
    {
        public Guid FacultyId { get; set; }
        public string FacultyName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AssignedCoursesCount { get; set; }
        public List<string> AssignedCourseCodes { get; set; } = new();
    }

    public class AdminCourseOptionViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string Semester { get; set; } = "Semester 1";
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public Guid? FacultyId { get; set; }
        public string AssignedFacultyName { get; set; } = "Unassigned";
        public int EnrolledCount { get; set; }
    }

    public class AssignCourseInputModel
    {
        [Required]
        public Guid CourseId { get; set; }

        public Guid? FacultyId { get; set; }
    }

    public class CreateFacultyInputModel
    {
        [Required(ErrorMessage = "Faculty name is required"), StringLength(100)]
        public string FacultyName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Institutional email is required"), EmailAddress, StringLength(100)]
        public string Email { get; set; } = string.Empty;

        [StringLength(100)]
        public string Department { get; set; } = "Department of Software Engineering & Architecture";

        [Required(ErrorMessage = "Initial password is required"), StringLength(72, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters")]
        public string Password { get; set; } = string.Empty;

        public List<Guid> AssignedCourseIds { get; set; } = new();
    }

    public class AdminDashboardViewModel
    {
        public string AdminName { get; set; } = string.Empty;
        public int TotalStudents { get; set; }
        public int TotalFaculty { get; set; }
        public int ActiveCourses { get; set; }
        public int TotalEnrollments { get; set; }
        public int OpenSupportTicketsCount { get; set; }
        public double AverageSystemGpa { get; set; }
        public int SystemAlertsCount { get; set; }

        public string SearchQuery { get; set; } = string.Empty;
        public string SelectedProgramFilter { get; set; } = "All";
        public string SelectedStatusFilter { get; set; } = "All";
        public List<string> AvailablePrograms { get; set; } = new();

        public List<StudentRecordItemViewModel> Students { get; set; } = new();
        public List<FacultyRecordItemViewModel> Faculties { get; set; } = new();
        public List<AdminCourseOptionViewModel> Courses { get; set; } = new();
        public List<SystemAuditLogViewModel> AuditLogs { get; set; } = new();
        public CreateStudentInputModel NewStudent { get; set; } = new();
        public CreateFacultyInputModel NewFaculty { get; set; } = new();
    }
}
