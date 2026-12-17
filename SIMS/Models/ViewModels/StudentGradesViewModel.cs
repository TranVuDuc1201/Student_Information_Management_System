using System;
using System.Collections.Generic;

namespace SIMS.Models.ViewModels
{
    public class CourseGradeItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string InstructorName { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;

        public double? AttendanceScore { get; set; }
        public double? MidtermScore { get; set; }
        public double? AssignmentScore { get; set; }
        public double? FinalScore { get; set; }
        public double? TotalScore { get; set; }
        public double? GradePoint4Scale { get; set; }

        public string LetterGrade { get; set; } = "N/A";
        public string Status { get; set; } = "In Progress";
        public string? Note { get; set; }
        public bool IsGraded { get; set; }
        public bool IsPassed { get; set; }
    }

    public class SemesterGpaItemViewModel
    {
        public string Semester { get; set; } = string.Empty;
        public double Gpa { get; set; }
    }

    public class StudentGradesViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;
        public DateTime EnrollmentDate { get; set; }
        public string AcademicStanding { get; set; } = "Good Standing";

        public double CumulativeGpa { get; set; }
        public double MaxGpa { get; set; } = 4.0;
        public int TotalEarnedCredits { get; set; }
        public int TotalGradedCredits { get; set; }
        public double TotalGradedQualityPoints { get; set; }
        public int TotalAttemptedCredits { get; set; }
        public int RequiredCredits { get; set; } = 135;

        public int GradedCoursesCount { get; set; }
        public int InProgressCoursesCount { get; set; }
        public double PassRatePercentage { get; set; }
        public double? AverageTotalScore { get; set; }
        public int EnrolledCoursesCount { get; set; }

        public int CreditCompletionPercentage => RequiredCredits > 0
            ? Math.Min(100, (int)Math.Round((double)TotalEarnedCredits / RequiredCredits * 100))
            : 0;

        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

        public List<CourseGradeItemViewModel> CourseGrades { get; set; } = new();
        public List<SemesterGpaItemViewModel> SemesterHistory { get; set; } = new();
        public Dictionary<string, int> GradeDistribution { get; set; } = new()
        {
            ["A"] = 0,
            ["B"] = 0,
            ["C"] = 0,
            ["D"] = 0,
            ["F"] = 0,
            ["In Progress"] = 0
        };
        public List<StudentNotificationItemViewModel> Notifications { get; set; } = new();

        public string? SearchQuery { get; set; }
        public string StatusFilter { get; set; } = "All";
    }
}
