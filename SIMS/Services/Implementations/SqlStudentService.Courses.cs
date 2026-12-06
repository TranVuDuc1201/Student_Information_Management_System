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
using SIMS.Services.Exporters;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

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

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.Notifications)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var enrolledCourseIds = new HashSet<Guid>();
            var enrolledCourses = new List<EnrolledCourseItemViewModel>();

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    enrolledCourseIds.Add(course.CourseId);

                    bool isFinalized = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                        || enrollment.FinalScore.HasValue
                        || enrollment.TotalScore.HasValue;

                    var letterGrade = !string.IsNullOrWhiteSpace(enrollment.LetterGrade)
                        ? enrollment.LetterGrade
                        : "N/A";

                    enrolledCourses.Add(new EnrolledCourseItemViewModel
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
                        Status = string.IsNullOrWhiteSpace(enrollment.Status) ? "In Progress" : enrollment.Status,
                        AttendanceScore = enrollment.AttendanceScore,
                        MidtermScore = enrollment.MidtermScore,
                        AssignmentScore = enrollment.AssignmentScore,
                        FinalScore = enrollment.FinalScore,
                        TotalScore = enrollment.TotalScore,
                        LetterGrade = letterGrade,
                        Note = enrollment.Note,
                        ProgressPercentage = CalculateCourseProgress(enrollment),
                        CanDrop = !isFinalized
                    });
                }
            }

            var catalogCourses = await _context.Courses
                .AsNoTracking()
                .Include(c => c.Faculty)
                .Include(c => c.Enrollments)
                .OrderBy(c => c.CourseCode)
                .ToListAsync();

            var trimmedSearch = searchQuery?.Trim();

            var availableCourses = catalogCourses
                .Where(c => !enrolledCourseIds.Contains(c.CourseId))
                .Where(c => string.IsNullOrWhiteSpace(trimmedSearch)
                    || c.CourseCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || c.CourseName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || (c.Faculty != null && c.Faculty.FacultyName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)))
                .Select(c => new AvailableCourseItemViewModel
                {
                    CourseId = c.CourseId,
                    CourseCode = c.CourseCode,
                    CourseName = c.CourseName,
                    Credits = c.Credits,
                    InstructorName = c.Faculty?.FacultyName ?? "Assigned Faculty",
                    Department = c.Faculty?.Department ?? "General Studies",
                    ScheduleTime = string.IsNullOrWhiteSpace(c.ScheduleTime) ? "TBA" : c.ScheduleTime,
                    Room = string.IsNullOrWhiteSpace(c.Room) ? "TBA" : c.Room,
                    CurrentEnrollmentCount = c.Enrollments?.Count ?? 0,
                    MaxCapacity = DefaultCourseCapacity
                })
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
                TotalEnrolledCount = enrolledCourses.Count,
                TotalEnrolledCredits = enrolledCourses.Sum(c => c.Credits),
                MaxAllowedCredits = MaxAllowedTermCredits,
                SearchQuery = trimmedSearch,
                EnrolledCourses = enrolledCourses,
                AvailableCourses = availableCourses,
                Notifications = notifications
            };
        }

        public async Task<(bool Success, string Message)> EnrollCourseAsync(string userEmail, Guid courseId)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return (false, "Unable to verify student identity. Please sign in again.");
            }

            if (courseId == Guid.Empty)
            {
                return (false, "Invalid course selection.");
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found in the system.");
            }

            if (!string.Equals(student.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Course enrollment is only permitted for Active student accounts (current status: {student.Status}).");
            }

            var course = await _context.Courses
                .Include(c => c.Enrollments)
                .FirstOrDefaultAsync(c => c.CourseId == courseId);

            if (course == null)
            {
                return (false, "The selected course no longer exists in the catalog.");
            }

            if (student.Enrollments.Any(e => e.CourseId == courseId))
            {
                return (false, $"You are already enrolled in {course.CourseCode} — {course.CourseName}.");
            }

            var currentCredits = student.Enrollments
                .Where(e => e.Course != null)
                .Sum(e => e.Course.Credits);

            if (currentCredits + course.Credits > MaxAllowedTermCredits)
            {
                return (false, $"Enrolling in {course.CourseCode} ({course.Credits} Cr) would exceed the {MaxAllowedTermCredits}-credit term limit (currently {currentCredits} Cr).");
            }

            if (course.Enrollments.Count >= DefaultCourseCapacity)
            {
                return (false, $"{course.CourseCode} — {course.CourseName} has reached its maximum capacity of {DefaultCourseCapacity} seats.");
            }

            foreach (var existingEnrollment in student.Enrollments.Where(e =>
                e.Course != null &&
                !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase)))
            {
                if (ScheduleParser.HasOverlap(existingEnrollment.Course!.ScheduleTime, course.ScheduleTime))
                {
                    return (false, $"Schedule conflict detected between {course.CourseCode} ({course.ScheduleTime}) and your enrolled course {existingEnrollment.Course.CourseCode} ({existingEnrollment.Course.ScheduleTime}).");
                }
            }

            var enrollment = new Enrollment
            {
                EnrollmentId = Guid.NewGuid(),
                StudentId = student.Id,
                CourseId = course.CourseId,
                Status = "In Progress",
                LetterGrade = "N/A"
            };

            var notification = NotificationFactory.EnrollmentConfirmed(
                student.Id, course.CourseCode, course.CourseName, course.Credits);

            var auditLog = AuditLogFactory.CreateInfo(
                "Student Course Enrollment",
                $"{student.FullName} ({student.StudentCode})",
                "Student",
                $"Course: {course.CourseCode}");

            _context.Enrollments.Add(enrollment);
            _context.Notifications.Add(notification);
            _context.AuditLogs.Add(auditLog);

            try
            {
                await _context.SaveChangesAsync();
                return (true, $"Successfully enrolled in {course.CourseCode} — {course.CourseName}.");
            }
            catch (DbUpdateException)
            {
                return (false, $"Could not complete enrollment for {course.CourseCode}. You may already be enrolled.");
            }
        }

        public async Task<(bool Success, string Message)> DropCourseAsync(string userEmail, Guid enrollmentId)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return (false, "Unable to verify student identity. Please sign in again.");
            }

            if (enrollmentId == Guid.Empty)
            {
                return (false, "Invalid enrollment selection.");
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found in the system.");
            }

            if (!string.Equals(student.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Dropping courses is only permitted for Active student accounts (current status: {student.Status}).");
            }

            var enrollment = await _context.Enrollments
                .Include(e => e.Course)
                .Include(e => e.AttendanceRecords)
                .FirstOrDefaultAsync(e => e.EnrollmentId == enrollmentId && e.StudentId == student.Id);

            if (enrollment == null)
            {
                return (false, "Enrollment record was not found or you do not have permission to drop it.");
            }

            bool isFinalized = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                || enrollment.FinalScore.HasValue
                || enrollment.TotalScore.HasValue;

            if (isFinalized)
            {
                return (false, $"Cannot drop {enrollment.Course?.CourseCode ?? "this course"} because grades have already been finalized.");
            }

            bool hasRecordedAttendance = enrollment.AttendanceRecords != null && enrollment.AttendanceRecords.Any();
            if (hasRecordedAttendance)
            {
                return (false, $"Cannot drop {enrollment.Course?.CourseCode ?? "this course"} because attendance sessions have already been recorded.");
            }

            bool hasComponentScores = enrollment.AttendanceScore.HasValue
                || enrollment.MidtermScore.HasValue
                || enrollment.AssignmentScore.HasValue;
            if (hasComponentScores)
            {
                return (false, $"Cannot drop {enrollment.Course?.CourseCode ?? "this course"} because component assessment scores have already been entered.");
            }

            var courseCode = enrollment.Course?.CourseCode ?? "Course";
            var courseName = enrollment.Course?.CourseName ?? string.Empty;

            _context.Enrollments.Remove(enrollment);

            _context.Notifications.Add(NotificationFactory.CourseDropped(student.Id, courseCode, courseName));
            _context.AuditLogs.Add(AuditLogFactory.CreateWarning(
                "Student Course Drop",
                $"{student.FullName} ({student.StudentCode})",
                "Student",
                $"Course: {courseCode}"));

            await _context.SaveChangesAsync();
            return (true, $"Successfully dropped {courseCode} — {courseName}.");
        }

    }
}
