using System;
using System.Collections.Generic;

namespace SIMS.Models.ViewModels
{
    public class ScheduleSessionItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string InstructorName { get; set; } = string.Empty;
        public string InstructorEmail { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;

        public DayOfWeek DayOfWeek { get; set; }
        public string DayShortName { get; set; } = string.Empty;
        public string DayFullName { get; set; } = string.Empty;
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string TimeRange { get; set; } = string.Empty;
        public double DurationHours { get; set; }
        public string RawScheduleTime { get; set; } = string.Empty;

        public string Status { get; set; } = "In Progress";
        public string ColorVariant { get; set; } = "orange";
        public bool IsToday { get; set; }
        public bool HasConflict { get; set; }
    }

    public class UnscheduledCourseItemViewModel
    {
        public Guid EnrollmentId { get; set; }
        public Guid CourseId { get; set; }
        public string CourseCode { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public string InstructorName { get; set; } = string.Empty;
        public string InstructorEmail { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public string RawScheduleTime { get; set; } = "TBA";
        public string Status { get; set; } = "In Progress";
        public string ColorVariant { get; set; } = "orange";
    }

    public class StudentScheduleViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string StudentCode { get; set; } = string.Empty;
        public string MajorProgram { get; set; } = string.Empty;
        public string AcademicYear { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;

        public int EnrolledCoursesCount { get; set; }
        public int TodayClassesCount { get; set; }
        public int TotalWeeklySessions { get; set; }
        public double TotalWeeklyHours { get; set; }
        public DayOfWeek CurrentDayOfWeek { get; set; } = DateTime.Now.DayOfWeek;
        public string CurrentDayName { get; set; } = DateTime.Now.DayOfWeek.ToString();

        public bool HasScheduleConflicts { get; set; }
        public List<string> ConflictMessages { get; set; } = new();

        public ScheduleSessionItemViewModel? NextUpcomingClass { get; set; }
        public List<ScheduleSessionItemViewModel> Sessions { get; set; } = new();
        public Dictionary<DayOfWeek, List<ScheduleSessionItemViewModel>> SessionsByDay { get; set; } = new();
        public List<UnscheduledCourseItemViewModel> UnscheduledCourses { get; set; } = new();
        public List<StudentNotificationItemViewModel> Notifications { get; set; } = new();
    }
}
