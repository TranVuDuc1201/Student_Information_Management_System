using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Implementations
{
    public partial class SqlStudentService
    {
        public async Task<StudentCoursesViewModel> GetStudentCoursesAsync(string userEmail, string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var student = await BuildStudentLookupQuery(userEmail, asNoTracking: true)
                .AsSplitQuery()
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .FirstOrDefaultAsync();

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var allAssignedCourses = new List<EnrolledCourseItemViewModel>();

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    bool isSubmitted = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase);

                    var letterGrade = isSubmitted && !string.IsNullOrWhiteSpace(enrollment.LetterGrade)
                        ? enrollment.LetterGrade
                        : "N/A";

                    allAssignedCourses.Add(new EnrolledCourseItemViewModel
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        Credits = course.Credits,
                        InstructorName = course.Faculty?.FacultyName ?? "Assigned Faculty",
                        Department = course.Faculty?.Department ?? "General Studies",
                        ScheduleTime = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime,
                        Room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room,
                        Status = isSubmitted ? "Submitted" : "In Progress",
                        AttendanceScore = isSubmitted ? enrollment.AttendanceScore : null,
                        MidtermScore = isSubmitted ? enrollment.MidtermScore : null,
                        AssignmentScore = isSubmitted ? enrollment.AssignmentScore : null,
                        FinalScore = isSubmitted ? enrollment.FinalScore : null,
                        TotalScore = isSubmitted ? enrollment.TotalScore : null,
                        LetterGrade = letterGrade,
                        Note = isSubmitted ? enrollment.Note : null,
                        ProgressPercentage = isSubmitted ? CalculateCourseProgress(enrollment) : 50
                    });
                }
            }

            var trimmedSearch = searchQuery?.Trim();
            var displayedCourses = string.IsNullOrWhiteSpace(trimmedSearch)
                ? allAssignedCourses
                : allAssignedCourses
                    .Where(c => c.CourseCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                        || c.CourseName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                        || c.InstructorName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                        || c.Room.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase))
                    .ToList();

            var notifications = student.Notifications?
                .OrderByDescending(n => n.Timestamp)
                .Take(10)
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
                .ToList() ?? new List<StudentNotificationItemViewModel>();

            return new StudentCoursesViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AvatarUrl = DefaultAvatarUrl,
                TotalEnrolledCount = allAssignedCourses.Count,
                TotalEnrolledCredits = allAssignedCourses
                    .Where(c => !string.Equals(c.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    .Sum(c => c.Credits),
                MaxAllowedCredits = MaxAllowedTermCredits,
                SearchQuery = trimmedSearch,
                EnrolledCourses = displayedCourses,
                Notifications = notifications
            };
        }
    }
}
