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
    public partial class SqlFacultyService
    {
        public async Task<FacultyCoursesViewModel> GetAssignedCoursesAsync(string facultyEmail, string? searchQuery = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // Load ONLY courses owned by this authenticated faculty member
            var ownedCourses = await _context.Courses
                .AsNoTracking()
                .AsSplitQuery()
                .Where(c => c.FacultyId == faculty.FacultyId)
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.Student)
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.AttendanceRecords)
                .OrderBy(c => c.CourseCode)
                .ToListAsync();

            var pendingAdvisingCount = await _context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.TargetFacultyId == faculty.FacultyId &&
                                 (t.Status == "Open" || t.Status == "In Review"));

            // Compute unfiltered KPI metrics first (zero division-by-zero risks)
            int totalActiveStudents = 0;
            int totalTeachingCredits = 0;
            double estimatedWeeklyHours = 0;
            int totalPendingGrades = 0;
            var allGradedScores = new List<double>();
            var allCourseCards = new List<FacultyAssignedCourseCardViewModel>();

            foreach (var course in ownedCourses)
            {
                var enrollments = course.Enrollments ?? new List<Enrollment>();
                int enrolledCount = enrollments.Count;
                totalActiveStudents += enrolledCount;
                totalTeachingCredits += course.Credits;

                var parsedSchedule = ScheduleParser.Parse(course.ScheduleTime);
                if (parsedSchedule.IsParsed && parsedSchedule.Slots.Any())
                {
                    estimatedWeeklyHours += parsedSchedule.Slots.Sum(s => s.DurationHours);
                }

                var gradedEnrollments = enrollments
                    .Where(e => e.TotalScore.HasValue && string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                int gradedCount = gradedEnrollments.Count;
                int pendingCount = enrolledCount - gradedCount;
                totalPendingGrades += pendingCount;

                foreach (var g in gradedEnrollments)
                {
                    allGradedScores.Add(g.TotalScore!.Value);
                }

                double? classAvgScore = gradedEnrollments.Any()
                    ? Math.Round(gradedEnrollments.Average(e => e.TotalScore!.Value), 1)
                    : null;

                var allAttendance = enrollments
                    .SelectMany(e => e.AttendanceRecords ?? Enumerable.Empty<AttendanceRecord>())
                    .ToList();

                int recordedSessions = allAttendance.Any()
                    ? allAttendance.Select(a => a.SessionNumber).Distinct().Count()
                    : 0;

                var studentAttendanceRates = new List<double>();
                foreach (var enr in enrollments)
                {
                    var recs = enr.AttendanceRecords;
                    if (recs == null || !recs.Any()) continue;

                    int presentCount = recs.Count(a => string.Equals(a.Status, "Present", StringComparison.OrdinalIgnoreCase));
                    int lateCount = recs.Count(a => string.Equals(a.Status, "Late", StringComparison.OrdinalIgnoreCase));
                    int excusedCount = recs.Count(a => string.Equals(a.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                    studentAttendanceRates.Add(AttendancePolicyHelper.CalculateAttendanceRate(presentCount, lateCount, excusedCount, recs.Count));
                }

                double? attendanceRate = studentAttendanceRates.Any()
                    ? Math.Round(studentAttendanceRates.Average(), 1, MidpointRounding.AwayFromZero)
                    : null;

                var initialsPreview = enrollments
                    .Where(e => e.Student != null)
                    .OrderBy(e => e.Student.StudentCode)
                    .Take(4)
                    .Select(e => ExtractInitials(e.Student.FullName))
                    .ToList();

                int seatFillPct = DefaultCourseCapacity > 0
                    ? Math.Min(100, (int)Math.Round((double)enrolledCount / DefaultCourseCapacity * 100.0))
                    : 0;

                allCourseCards.Add(new FacultyAssignedCourseCardViewModel
                {
                    CourseId = course.CourseId,
                    CourseCode = course.CourseCode,
                    CourseName = course.CourseName,
                    Credits = course.Credits,
                    ScheduleTime = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime,
                    Room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room,
                    EnrolledCount = enrolledCount,
                    MaxCapacity = DefaultCourseCapacity,
                    SeatFillPercentage = seatFillPct,
                    GradedCount = gradedCount,
                    PendingGradesCount = pendingCount,
                    ClassAverageScore = classAvgScore,
                    ClassAverageAttendanceRate = attendanceRate,
                    RecordedAttendanceSessionsCount = recordedSessions,
                    StudentInitialsPreview = initialsPreview
                });
            }

            var filteredCards = allCourseCards;
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                var q = searchQuery.Trim().ToLowerInvariant();
                filteredCards = allCourseCards
                    .Where(c => c.CourseCode.ToLowerInvariant().Contains(q) ||
                                c.CourseName.ToLowerInvariant().Contains(q) ||
                                c.Room.ToLowerInvariant().Contains(q))
                    .ToList();
            }

            return new FacultyCoursesViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = ownedCourses.Count,
                PendingAdvisingCount = pendingAdvisingCount,
                TotalAssignedCourses = ownedCourses.Count,
                TotalActiveStudents = totalActiveStudents,
                TotalTeachingCredits = totalTeachingCredits,
                EstimatedWeeklyTeachingHours = Math.Round(estimatedWeeklyHours, 1),
                OverallAverageClassScore = allGradedScores.Any() ? Math.Round(allGradedScores.Average(), 1) : null,
                TotalPendingGrades = totalPendingGrades,
                Courses = filteredCards,
                SearchQuery = searchQuery?.Trim() ?? string.Empty
            };
        }

        public async Task<(bool Success, string Message)> UpdateCourseLogisticsAsync(string facultyEmail, UpdateCourseLogisticsInputModel input)
        {
            if (input == null || input.CourseId == Guid.Empty)
            {
                return (false, "Invalid course logistics request.");
            }

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.");
            }

            // IDOR Prevention: verify faculty owns the target course
            var course = await _context.Courses
                .Include(c => c.Enrollments)
                .FirstOrDefaultAsync(c => c.CourseId == input.CourseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                return (false, "Access denied. You can only update schedule or room details for courses assigned to you.");
            }

            if (string.IsNullOrWhiteSpace(input.ScheduleTime) || string.IsNullOrWhiteSpace(input.Room))
            {
                return (false, "Schedule time and room location are required.");
            }

            var newSchedule = input.ScheduleTime.Trim();
            var newRoom = input.Room.Trim();

            if (newSchedule.Length > 100 || newRoom.Length > 100)
            {
                return (false, "Schedule time and room location cannot exceed 100 characters.");
            }

            if (!ScheduleParser.Parse(newSchedule).IsParsed)
            {
                return (false, "Invalid schedule format. Please use a format like 'Mon, Wed (09:00 - 11:30)'.");
            }

            // Update ONLY ScheduleTime and Room (prevent over-posting of CourseCode, Credits, FacultyId)
            course.ScheduleTime = newSchedule;
            course.Room = newRoom;

            var enrolledStudentIds = course.Enrollments.Select(e => e.StudentId).Distinct().ToList();
            var notifTitle = $"Schedule Updated: {course.CourseCode}";
            var notifMessage = $"Updated to {course.ScheduleTime} at {course.Room} by {faculty.FacultyName}.";

            foreach (var studentId in enrolledStudentIds)
            {
                await _context.Notifications.AddAsync(NotificationFactory.DirectMessage(
                    studentId,
                    "Notice",
                    notifTitle,
                    notifMessage));
            }

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "Course Logistics Updated",
                faculty.FacultyName,
                "Faculty",
                $"Course: {course.CourseCode}",
                actorUserId: faculty.FacultyId));

            await _context.SaveChangesAsync();

            var studentText = enrolledStudentIds.Count == 1 ? "1 enrolled student notified" : $"{enrolledStudentIds.Count} enrolled students notified";
            return (true, $"Updated schedule & room for {course.CourseCode} ({studentText}).");
        }

        public async Task<(bool Success, string Message)> SendCourseAnnouncementAsync(string facultyEmail, SendCourseAnnouncementInputModel input)
        {
            if (input == null || input.CourseId == Guid.Empty)
            {
                return (false, "Invalid announcement request.");
            }

            var category = (input.Category ?? string.Empty).Trim();
            if (!AllowedAnnouncementCategories.Contains(category))
            {
                return (false, "Invalid announcement category. Allowed values are Notice, Exam, or Assignment.");
            }

            // Normalize category casing to match whitelist
            var normalizedCategory = AllowedAnnouncementCategories.First(c => c.Equals(category, StringComparison.OrdinalIgnoreCase));

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.");
            }

            // IDOR Prevention: verify faculty owns the target course
            var course = await _context.Courses
                .AsNoTracking()
                .Include(c => c.Enrollments)
                .FirstOrDefaultAsync(c => c.CourseId == input.CourseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                return (false, "Access denied. You can only send announcements to courses assigned to you.");
            }

            var enrolledStudentIds = course.Enrollments.Select(e => e.StudentId).Distinct().ToList();
            if (!enrolledStudentIds.Any())
            {
                return (false, "Cannot broadcast announcement because no students are currently enrolled in this course.");
            }

            var notifTitle = $"[{course.CourseCode}] {input.Title.Trim()}";
            var notifMessage = $"{input.Message.Trim()} — {faculty.FacultyName}";

            foreach (var studentId in enrolledStudentIds)
            {
                await _context.Notifications.AddAsync(NotificationFactory.DirectMessage(
                    studentId,
                    normalizedCategory,
                    notifTitle,
                    notifMessage));
            }

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "Course Announcement Broadcast",
                faculty.FacultyName,
                "Faculty",
                $"Course: {course.CourseCode} ({enrolledStudentIds.Count} recipients)",
                actorUserId: faculty.FacultyId));

            await _context.SaveChangesAsync();

            return (true, $"Announcement broadcast to {enrolledStudentIds.Count} enrolled {(enrolledStudentIds.Count == 1 ? "student" : "students")} in {course.CourseCode}.");
        }

    }
}
