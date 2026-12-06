using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
    public partial class SqlStudentService : IStudentService
    {
        private const int MaxAllowedTermCredits = 24;
        private const int DefaultCourseCapacity = 40;
        private const string DefaultAvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80";

        private readonly SimsDbContext _context;

        public SqlStudentService(SimsDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<StudentDashboardViewModel> GetDashboardDataAsync(string userEmail)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            // Query real student from database by Email or StudentCode
            var student = await _context.Students
                .AsNoTracking()
                .AsSplitQuery()
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.GpaHistories)
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            // Map real enrolled courses from database
            var enrolledCourses = new List<CourseEnrollmentCardViewModel>();
            var colorPalette = new[] { "primary", "accent-purple", "accent-cyan", "accent-pink" };
            int colorIndex = 0;

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments)
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    // Calculate syllabus / assessment completion progress
                    int progress = 0;
                    if (enrollment.AttendanceScore.HasValue) progress += 20;
                    if (enrollment.AssignmentScore.HasValue) progress += 25;
                    if (enrollment.MidtermScore.HasValue) progress += 25;
                    if (enrollment.FinalScore.HasValue) progress += 30;
                    if (progress == 0) progress = 50; // Ongoing semester baseline

                    var currentGrade = !string.IsNullOrWhiteSpace(enrollment.LetterGrade)
                        ? enrollment.LetterGrade
                        : (enrollment.TotalScore.HasValue ? enrollment.TotalScore.Value.ToString("0.0") : "In Progress");

                    enrolledCourses.Add(new CourseEnrollmentCardViewModel
                    {
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        InstructorName = course.Faculty?.FacultyName ?? "Assigned Faculty",
                        Credits = course.Credits,
                        ProgressPercentage = progress,
                        CurrentGrade = currentGrade,
                        ScheduleTime = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime,
                        Room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room,
                        ColorClass = colorPalette[colorIndex % colorPalette.Length]
                    });
                    colorIndex++;
                }
            }

            // Calculate total credits from real enrolled courses
            var totalCredits = enrolledCourses.Sum(c => c.Credits);

            // Map real notifications
            var notifications = new List<StudentNotificationItemViewModel>();
            if (student.Notifications != null && student.Notifications.Any())
            {
                notifications = student.Notifications
                    .OrderByDescending(n => n.Timestamp)
                    .Select(n => new StudentNotificationItemViewModel
                    {
                        Id = n.Id,
                        Title = n.Title,
                        Message = n.Message,
                        Timestamp = n.Timestamp,
                        TimeAgo = CalculateTimeAgo(n.Timestamp),
                        Category = string.IsNullOrWhiteSpace(n.Category) ? "General" : n.Category,
                        IsUnread = n.IsUnread
                    })
                    .ToList();
            }

            // Map real Semester GPA History
            var gpaHistory = new List<GpaBreakdownItemViewModel>();
            if (student.GpaHistories != null && student.GpaHistories.Any())
            {
                gpaHistory = student.GpaHistories
                    .OrderBy(g => g.Semester)
                    .Select(g => new GpaBreakdownItemViewModel
                    {
                        Semester = g.Semester,
                        Gpa = Math.Round(g.Gpa, 2)
                    })
                    .ToList();
            }
            else
            {
                gpaHistory.Add(new GpaBreakdownItemViewModel
                {
                    Semester = "Current Sem",
                    Gpa = Math.Round(student.Gpa, 2)
                });
            }

            // Determine academic standing based on GPA
            string academicStanding;
            if (student.Gpa >= 3.6)
                academicStanding = "Distinction / First Class Honors";
            else if (student.Gpa >= 3.2)
                academicStanding = "Dean's List / High Honors";
            else if (student.Gpa >= 2.5)
                academicStanding = "Good Standing";
            else
                academicStanding = "Academic Warning";

            var currentYear = DateTime.UtcNow.Year;

            return new StudentDashboardViewModel
            {
                StudentId = student.Id,
                StudentCode = student.StudentCode,
                FullName = student.FullName,
                Email = student.Email,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AcademicYear = $"Academic Year {currentYear} - {currentYear + 1}",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                CumulativeGpa = student.Gpa,
                MaxGpa = 4.0,
                CompletedCredits = totalCredits,
                TotalRequiredCredits = 135,
                AcademicStanding = academicStanding,
                EnrolledCourses = enrolledCourses,
                Notifications = notifications,
                SemesterGpaHistory = gpaHistory
            };
        }


        private static string EscapeIcsText(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,")
                .Replace("\r\n", "\\n")
                .Replace("\n", "\\n");
        }

        private static string EscapeIcsTextPreserveNewlines(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value
                .Replace(";", "\\;")
                .Replace(",", "\\,");
        }

        private static string GetAcademicStanding(double gpa)
        {
            if (gpa >= 3.6) return "Distinction / First Class Honors";
            if (gpa >= 3.2) return "Dean's List / High Honors";
            if (gpa >= 2.5) return "Good Standing";
            return "Academic Warning";
        }

        private static int CalculateCourseProgress(Enrollment enrollment)
        {
            int progress = 0;
            if (enrollment.AttendanceScore.HasValue) progress += 20;
            if (enrollment.AssignmentScore.HasValue) progress += 25;
            if (enrollment.MidtermScore.HasValue) progress += 25;
            if (enrollment.FinalScore.HasValue) progress += 30;
            return progress == 0 ? 50 : progress;
        }

        private static string CalculateTimeAgo(DateTime timestamp)
        {
            var elapsed = DateTime.UtcNow - timestamp;
            if (elapsed.TotalMinutes < 1) return "Just now";
            if (elapsed.TotalMinutes < 60) return $"{(int)elapsed.TotalMinutes}m ago";
            if (elapsed.TotalHours < 24) return $"{(int)elapsed.TotalHours}h ago";
            if (elapsed.TotalDays < 7) return $"{(int)elapsed.TotalDays}d ago";
            return timestamp.ToString("MMM dd, yyyy");
        }
    }
}
