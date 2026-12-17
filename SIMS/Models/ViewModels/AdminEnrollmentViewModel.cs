using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class AdminEnrollmentCourseSummaryViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string Semester { get; set; } = "Semester 1";
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string FacultyName { get; set; } = "Unassigned";
        public int EnrolledCount { get; set; }
        public int MaxCapacity { get; set; } = 40;

        public int RemainingSeats => Math.Max(0, MaxCapacity - EnrolledCount);
        public bool IsFull => EnrolledCount >= MaxCapacity;
        public int OccupancyPercentage => MaxCapacity > 0
            ? Math.Min(100, (int)Math.Round((double)EnrolledCount / MaxCapacity * 100))
            : 0;
    }

    public class AdminEnrolledStudentItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public string StudentStatus { get; set; } = "Active";
        public string EnrollmentStatus { get; set; } = "In Progress";
        public string LetterGrade { get; set; } = "N/A";
        public bool CanRemove { get; set; }
        public string? CannotRemoveReason { get; set; }
    }

    public class AdminEligibleStudentItemViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public int CurrentCredits { get; set; }
        public int MaxCredits { get; set; } = 24;
        public bool HasScheduleConflict { get; set; }
        public string? ConflictingCourseCode { get; set; }
        public string? ConflictingCourseName { get; set; }
        public bool WouldExceedCreditCap { get; set; }
        public bool IsCourseFull { get; set; }

        public bool IsEligible => !HasScheduleConflict && !WouldExceedCreditCap && !IsCourseFull;
    }

    public class AdminEnrollmentStudentOptionViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public string Status { get; set; } = "Active";
        public int CurrentCredits { get; set; }
        public int MaxCredits { get; set; } = 24;
        public int AssignedCourseCount { get; set; }
    }

    public class AdminStudentAssignedCourseItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string Semester { get; set; } = "Semester 1";
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string FacultyName { get; set; } = "Unassigned";
        public string Status { get; set; } = "In Progress";
        public string LetterGrade { get; set; } = "N/A";
        public bool CanRemove { get; set; }
        public string? CannotRemoveReason { get; set; }
    }

    public class AdminStudentAvailableCourseItemViewModel
    {
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string Semester { get; set; } = "Semester 1";
        public int Credits { get; set; }
        public string ScheduleTime { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string FacultyName { get; set; } = "Unassigned";
        public int EnrolledCount { get; set; }
        public int MaxCapacity { get; set; } = 40;
        public int RemainingSeats => Math.Max(0, MaxCapacity - EnrolledCount);
        public bool IsFull => EnrolledCount >= MaxCapacity;
        public int OccupancyPercentage => MaxCapacity > 0
            ? Math.Min(100, (int)Math.Round((double)EnrolledCount / MaxCapacity * 100))
            : 0;

        public bool HasScheduleConflict { get; set; }
        public string? ConflictingCourseCode { get; set; }
        public string? ConflictingCourseName { get; set; }
        public bool WouldExceedCreditCap { get; set; }
        public bool IsStudentInactive { get; set; }

        public bool CanAssign => !IsFull && !HasScheduleConflict && !WouldExceedCreditCap && !IsStudentInactive;
    }

    public class AdminSelectedStudentDetailViewModel
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Program { get; set; } = string.Empty;
        public string Status { get; set; } = "Active";
        public int CurrentCredits { get; set; }
        public int MaxCredits { get; set; } = 24;

        public bool IsActive => string.Equals(Status, "Active", StringComparison.OrdinalIgnoreCase);
        public int RemainingCredits => Math.Max(0, MaxCredits - CurrentCredits);
        public int CreditUtilizationPercentage => MaxCredits > 0
            ? Math.Min(100, (int)Math.Round((double)CurrentCredits / MaxCredits * 100))
            : 0;

        public List<AdminStudentAssignedCourseItemViewModel> AssignedCourses { get; set; } = new();
        public List<AdminStudentAvailableCourseItemViewModel> AvailableCourses { get; set; } = new();
    }

    public class AdminEnrollmentViewModel
    {
        public string AdminName { get; set; } = string.Empty;

        // Current View Mode: "by-semester", "by-course", or "by-student"
        public string ViewMode { get; set; } = "by-semester";

        // Summary metrics
        public int TotalStudents { get; set; }
        public int TotalFaculty { get; set; }
        public int ActiveCourses { get; set; }
        public int TotalEnrollments { get; set; }

        // Filtering parameters
        public string? Search { get; set; }
        public string? Program { get; set; }
        public string SelectedSemester { get; set; } = "All";
        public Guid? CourseId { get; set; }
        public Guid? StudentId { get; set; }
        public List<string> AvailablePrograms { get; set; } = new();
        public List<string> AvailableSemesters { get; set; } = new();

        // Course summary list & Semester-grouped bundles
        public List<AdminEnrollmentCourseSummaryViewModel> Courses { get; set; } = new();
        public Dictionary<string, List<AdminEnrollmentCourseSummaryViewModel>> CoursesBySemester { get; set; } = new();

        // Selected Course details (by-course mode)
        public AdminEnrollmentCourseSummaryViewModel? SelectedCourse { get; set; }
        public List<AdminEnrolledStudentItemViewModel> EnrolledStudents { get; set; } = new();
        public List<AdminEligibleStudentItemViewModel> EligibleStudents { get; set; } = new();

        // Student selector & Selected Student details (by-student mode)
        public List<AdminEnrollmentStudentOptionViewModel> Students { get; set; } = new();
        public AdminSelectedStudentDetailViewModel? SelectedStudent { get; set; }
    }

    public class SkippedAssignmentItem
    {
        public string TargetLabel { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    public class AdminEnrollmentOperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int AssignedCount { get; set; }
        public List<SkippedAssignmentItem> SkippedItems { get; set; } = new();
        public bool HasSkipped => SkippedItems.Count > 0;
    }

    public class AdminAssignCoursesInputModel
    {
        public Guid? CourseId { get; set; }
        public List<Guid> StudentIds { get; set; } = new();

        public Guid? StudentId { get; set; }
        public List<Guid> CourseIds { get; set; } = new();

        public string? ViewMode { get; set; }
        public string? Semester { get; set; }
        public string? Program { get; set; }
        public string? Search { get; set; }
    }

    public class AssignCoursesToStudentsInputModel
    {
        public List<Guid> StudentIds { get; set; } = new();
        public List<Guid> CourseIds { get; set; } = new();

        [StringLength(50)]
        public string? SemesterPackage { get; set; }

        public string? SelectedSemester { get; set; }
        public Guid? FocusStudentId { get; set; }
        public string? Program { get; set; }
        public string? Search { get; set; }
    }

    public class AdminUnassignEnrollmentInputModel
    {
        [Required]
        public Guid EnrollmentId { get; set; }

        public string? ViewMode { get; set; }
        public string? Semester { get; set; }
        public Guid? CourseId { get; set; }
        public Guid? StudentId { get; set; }
        public string? Program { get; set; }
        public string? Search { get; set; }
    }
}
