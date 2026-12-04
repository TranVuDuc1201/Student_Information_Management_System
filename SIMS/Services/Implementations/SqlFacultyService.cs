using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
    public class SqlFacultyService : IFacultyService
    {
        private const int DefaultCourseCapacity = 40;
        private static readonly HashSet<string> AllowedAnnouncementCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Notice",
            "Exam",
            "Assignment"
        };

        private readonly SimsDbContext _context;

        public SqlFacultyService(SimsDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<FacultyGradebookViewModel> GetGradebookAsync(string facultyEmail, Guid? courseId = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // Load ONLY courses owned by this authenticated faculty member
            var ownedCourses = await _context.Courses
                .AsNoTracking()
                .Where(c => c.FacultyId == faculty.FacultyId)
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.Student)
                .OrderBy(c => c.CourseCode)
                .ToListAsync();

            var pendingAdvisingCount = await _context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.TargetFacultyId == faculty.FacultyId &&
                                 (t.Status == "Open" || t.Status == "In Review"));

            var courseOptions = ownedCourses.Select(c => new FacultyCourseOptionViewModel
            {
                CourseId = c.CourseId,
                CourseCode = c.CourseCode,
                CourseName = c.CourseName,
                Credits = c.Credits,
                ScheduleTime = string.IsNullOrWhiteSpace(c.ScheduleTime) ? "TBA" : c.ScheduleTime,
                Room = string.IsNullOrWhiteSpace(c.Room) ? "TBA" : c.Room,
                EnrolledCount = c.Enrollments.Count
            }).ToList();

            var vm = new FacultyGradebookViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = courseOptions.Count,
                PendingAdvisingCount = pendingAdvisingCount,
                AssignedCourses = courseOptions
            };

            // Brand-new faculty with 0 assigned courses -> return clean empty state
            if (!ownedCourses.Any())
            {
                return vm;
            }

            // Ownership check: only select a course that belongs to this faculty
            Course selectedEntity = courseId.HasValue
                ? ownedCourses.FirstOrDefault(c => c.CourseId == courseId.Value) ?? ownedCourses.First()
                : ownedCourses.First();

            vm.SelectedCourse = courseOptions.First(c => c.CourseId == selectedEntity.CourseId);

            var rows = selectedEntity.Enrollments
                .Where(e => e.Student != null)
                .OrderBy(e => e.Student.StudentCode)
                .Select(e =>
                {
                    bool hasScore = e.TotalScore.HasValue ||
                                    e.AttendanceScore.HasValue ||
                                    e.MidtermScore.HasValue ||
                                    e.AssignmentScore.HasValue ||
                                    e.FinalScore.HasValue;

                    double? totalScore = e.TotalScore;
                    if (!totalScore.HasValue && hasScore)
                    {
                        totalScore = Math.Round(
                            (e.AttendanceScore ?? 0) +
                            (e.MidtermScore ?? 0) +
                            (e.AssignmentScore ?? 0) +
                            (e.FinalScore ?? 0), 2);
                    }

                    string letterGrade = totalScore.HasValue
                        ? (!string.IsNullOrWhiteSpace(e.LetterGrade) && e.Status == "Submitted"
                            ? e.LetterGrade
                            : GetLetterGrade(totalScore.Value))
                        : "N/A";

                    return new FacultyStudentGradeRowViewModel
                    {
                        EnrollmentId = e.EnrollmentId,
                        StudentId = e.StudentId,
                        StudentCode = e.Student.StudentCode,
                        StudentFullName = e.Student.FullName,
                        StudentEmail = e.Student.Email,
                        AttendanceScore = e.AttendanceScore,
                        MidtermScore = e.MidtermScore,
                        AssignmentScore = e.AssignmentScore,
                        FinalScore = e.FinalScore,
                        TotalScore = totalScore,
                        LetterGrade = letterGrade,
                        Status = string.IsNullOrWhiteSpace(e.Status) ? "Draft" : e.Status,
                        Note = e.Note
                    };
                })
                .ToList();

            vm.StudentGrades = rows;
            vm.TotalEnrolled = rows.Count;

            var gradedRows = rows.Where(r => r.TotalScore.HasValue && string.Equals(r.Status, "Submitted", StringComparison.OrdinalIgnoreCase)).ToList();
            vm.GradedEntriesCount = gradedRows.Count;
            vm.PendingSubmissionsCount = rows.Count - gradedRows.Count;

            if (gradedRows.Any())
            {
                vm.ClassAverageScore = Math.Round(gradedRows.Average(r => r.TotalScore!.Value), 1);
                vm.ClassAverageGpa = Math.Round(gradedRows.Average(r => ComputeGradePoint4Scale(r.LetterGrade, r.TotalScore)), 2);

                int passedCount = gradedRows.Count(r => r.TotalScore!.Value >= 50.0 && !string.Equals(r.LetterGrade, "F", StringComparison.OrdinalIgnoreCase));
                vm.PassRatePercentage = Math.Round((double)passedCount / gradedRows.Count * 100.0, 1);
            }

            return vm;
        }

        public async Task<(bool Success, string Message)> SaveGradesAsync(string facultyEmail, SaveGradebookInputModel input)
        {
            if (input == null || input.CourseId == Guid.Empty)
            {
                return (false, "Invalid gradebook submission.");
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

            // IDOR Prevention: ensure this faculty owns the target course
            var course = await _context.Courses
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CourseId == input.CourseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                return (false, "Access denied. You can only submit grades for courses assigned to you.");
            }

            if (input.Grades == null || !input.Grades.Any())
            {
                return (false, "No student grade entries were provided.");
            }

            // Validate score bounds server-side
            foreach (var entry in input.Grades)
            {
                if (entry.AttendanceScore.HasValue && (entry.AttendanceScore.Value < 0 || entry.AttendanceScore.Value > 10))
                    return (false, "Attendance score must be between 0 and 10.");
                if (entry.MidtermScore.HasValue && (entry.MidtermScore.Value < 0 || entry.MidtermScore.Value > 30))
                    return (false, "Midterm score must be between 0 and 30.");
                if (entry.AssignmentScore.HasValue && (entry.AssignmentScore.Value < 0 || entry.AssignmentScore.Value > 20))
                    return (false, "Assignment score must be between 0 and 20.");
                if (entry.FinalScore.HasValue && (entry.FinalScore.Value < 0 || entry.FinalScore.Value > 40))
                    return (false, "Final exam score must be between 0 and 40.");
            }

            // Load ONLY enrollments belonging to this verified course
            var courseEnrollments = await _context.Enrollments
                .Include(e => e.Student)
                .Where(e => e.CourseId == course.CourseId)
                .ToListAsync();

            var enrollmentMap = courseEnrollments.ToDictionary(e => e.EnrollmentId);
            var affectedStudentIds = new HashSet<Guid>();
            int updatedCount = 0;

            foreach (var entry in input.Grades)
            {
                if (!enrollmentMap.TryGetValue(entry.EnrollmentId, out var enrollment))
                {
                    continue; // Ignore any foreign enrollmentId (IDOR protection)
                }

                bool hasAnyScore = entry.AttendanceScore.HasValue ||
                                   entry.MidtermScore.HasValue ||
                                   entry.AssignmentScore.HasValue ||
                                   entry.FinalScore.HasValue;

                var trimmedNote = string.IsNullOrWhiteSpace(entry.Note)
                    ? null
                    : entry.Note.Trim();
                if (trimmedNote != null && trimmedNote.Length > 300)
                {
                    trimmedNote = trimmedNote.Substring(0, 300);
                }

                if (!hasAnyScore)
                {
                    enrollment.Note = trimmedNote;
                    continue;
                }

                double att = Math.Round(entry.AttendanceScore ?? 0, 2);
                double mid = Math.Round(entry.MidtermScore ?? 0, 2);
                double asg = Math.Round(entry.AssignmentScore ?? 0, 2);
                double fin = Math.Round(entry.FinalScore ?? 0, 2);
                double total = Math.Round(att + mid + asg + fin, 2);
                string letter = GetLetterGrade(total);

                enrollment.AttendanceScore = entry.AttendanceScore.HasValue ? att : null;
                enrollment.MidtermScore = entry.MidtermScore.HasValue ? mid : null;
                enrollment.AssignmentScore = entry.AssignmentScore.HasValue ? asg : null;
                enrollment.FinalScore = entry.FinalScore.HasValue ? fin : null;
                enrollment.TotalScore = total;
                enrollment.LetterGrade = letter;
                enrollment.Status = "Submitted";
                enrollment.Note = trimmedNote;

                affectedStudentIds.Add(enrollment.StudentId);
                updatedCount++;

                // Notify student of published grade
                await _context.Notifications.AddAsync(new Notification
                {
                    Id = Guid.NewGuid(),
                    StudentId = enrollment.StudentId,
                    Category = "Grade",
                    Title = $"Grades Published: {course.CourseCode}",
                    Message = $"Your final grade ({letter} - {total.ToString("0.##", CultureInfo.InvariantCulture)}/100) has been updated by {faculty.FacultyName}.",
                    IsUnread = true,
                    Timestamp = DateTime.UtcNow
                });
            }

            if (updatedCount == 0)
            {
                return (false, "Enter at least one component score before saving.");
            }

            // Recalculate cumulative credit-weighted 4.0 GPA for every affected student across all their Submitted enrollments
            var affectedStudents = await _context.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Where(s => affectedStudentIds.Contains(s.Id))
                .ToListAsync();

            foreach (var student in affectedStudents)
            {
                double weightedPoints = 0;
                int totalCredits = 0;

                foreach (var enr in student.Enrollments)
                {
                    if (!string.Equals(enr.Status, "Submitted", StringComparison.OrdinalIgnoreCase) || !enr.TotalScore.HasValue)
                    {
                        continue;
                    }

                    int credits = enr.Course?.Credits > 0 ? enr.Course.Credits : 3;
                    double gp = ComputeGradePoint4Scale(enr.LetterGrade, enr.TotalScore);
                    weightedPoints += gp * credits;
                    totalCredits += credits;
                }

                if (totalCredits > 0)
                {
                    student.Gpa = Math.Round(weightedPoints / totalCredits, 2);
                }
            }

            // Audit Log
            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Faculty Grades Submitted",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Course: {course.CourseCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            // Single atomic transaction
            await _context.SaveChangesAsync();

            return (true, $"Saved {updatedCount} student grade {(updatedCount == 1 ? "entry" : "entries")} for {course.CourseCode} — cumulative GPAs recalculated and students notified.");
        }

        public async Task<(byte[] Content, string FileName)> ExportCourseGradebookCsvAsync(string facultyEmail, Guid courseId)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // IDOR Prevention: verify course ownership
            var course = await _context.Courses
                .AsNoTracking()
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.Student)
                .FirstOrDefaultAsync(c => c.CourseId == courseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                throw new UnauthorizedAccessException("You do not have permission to export this course gradebook.");
            }

            var sb = new StringBuilder();
            sb.AppendLine("Student Code,Student Name,Email,Attendance (/10),Midterm (/30),Assignment (/20),Final (/40),Total (/100),Letter Grade,Status,Faculty Note");

            foreach (var e in course.Enrollments.Where(x => x.Student != null).OrderBy(x => x.Student.StudentCode))
            {
                sb.AppendLine(string.Join(",",
                    EscapeCsvField(e.Student.StudentCode),
                    EscapeCsvField(e.Student.FullName),
                    EscapeCsvField(e.Student.Email),
                    e.AttendanceScore.HasValue ? e.AttendanceScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.MidtermScore.HasValue ? e.MidtermScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.AssignmentScore.HasValue ? e.AssignmentScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.FinalScore.HasValue ? e.FinalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.TotalScore.HasValue ? e.TotalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    EscapeCsvField(e.TotalScore.HasValue ? e.LetterGrade : "N/A"),
                    EscapeCsvField(e.Status),
                    EscapeCsvField(e.Note)));
            }

            var utf8Bom = Encoding.UTF8.GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var content = new byte[utf8Bom.Length + bodyBytes.Length];
            Buffer.BlockCopy(utf8Bom, 0, content, 0, utf8Bom.Length);
            Buffer.BlockCopy(bodyBytes, 0, content, utf8Bom.Length, bodyBytes.Length);

            var safeCourseCode = string.Concat(course.CourseCode.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
            var fileName = $"SIMS_Gradebook_{safeCourseCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

        public async Task<FacultyCoursesViewModel> GetAssignedCoursesAsync(string facultyEmail, string? searchQuery = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // Load ONLY courses owned by this authenticated faculty member
            var ownedCourses = await _context.Courses
                .AsNoTracking()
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

                double? attendanceRate = null;
                if (allAttendance.Any())
                {
                    int attendedCount = allAttendance.Count(a =>
                        string.Equals(a.Status, "Present", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.Status, "Late", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                    attendanceRate = Math.Round((double)attendedCount / allAttendance.Count * 100.0, 1);
                }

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

            var newSchedule = input.ScheduleTime.Trim();
            var newRoom = input.Room.Trim();

            // Update ONLY ScheduleTime and Room (prevent over-posting of CourseCode, Credits, FacultyId)
            course.ScheduleTime = newSchedule;
            course.Room = newRoom;

            var enrolledStudentIds = course.Enrollments.Select(e => e.StudentId).Distinct().ToList();
            var notifTitle = Truncate($"Schedule Updated: {course.CourseCode}", 150);
            var notifMessage = Truncate($"Updated to {course.ScheduleTime} at {course.Room} by {faculty.FacultyName}.", 500);

            foreach (var studentId in enrolledStudentIds)
            {
                await _context.Notifications.AddAsync(new Notification
                {
                    Id = Guid.NewGuid(),
                    StudentId = studentId,
                    Category = "Notice",
                    Title = notifTitle,
                    Message = notifMessage,
                    IsUnread = true,
                    Timestamp = DateTime.UtcNow
                });
            }

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Course Logistics Updated",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Course: {course.CourseCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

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

            var notifTitle = Truncate($"[{course.CourseCode}] {input.Title.Trim()}", 150);
            var notifMessage = Truncate($"{input.Message.Trim()} — {faculty.FacultyName}", 500);

            foreach (var studentId in enrolledStudentIds)
            {
                await _context.Notifications.AddAsync(new Notification
                {
                    Id = Guid.NewGuid(),
                    StudentId = studentId,
                    Category = normalizedCategory,
                    Title = notifTitle,
                    Message = notifMessage,
                    IsUnread = true,
                    Timestamp = DateTime.UtcNow
                });
            }

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Course Announcement Broadcast",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Course: {course.CourseCode} ({enrolledStudentIds.Count} recipients)",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            return (true, $"Announcement broadcast to {enrolledStudentIds.Count} enrolled {(enrolledStudentIds.Count == 1 ? "student" : "students")} in {course.CourseCode}.");
        }

        private static string ExtractInitials(string? fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "ST";
            var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
            }
            return parts[0].Length >= 2
                ? parts[0].Substring(0, 2).ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
            return value.Substring(0, maxLength - 3) + "...";
        }

        private async Task<Faculty> ResolveFacultyAsync(string facultyEmail, bool asNoTracking)
        {
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                throw new KeyNotFoundException("Authenticated faculty identity is missing.");
            }

            var normalized = facultyEmail.Trim().ToLowerInvariant();
            var query = asNoTracking ? _context.Faculties.AsNoTracking() : _context.Faculties.AsQueryable();

            var faculty = await query.FirstOrDefaultAsync(f =>
                f.Email.ToLower() == normalized || f.FacultyName.ToLower() == normalized);

            if (faculty == null)
            {
                throw new KeyNotFoundException($"Faculty account '{facultyEmail}' was not found.");
            }

            return faculty;
        }

        private static string GetLetterGrade(double score)
        {
            return score switch
            {
                >= 90 => "A+",
                >= 85 => "A",
                >= 80 => "A-",
                >= 75 => "B+",
                >= 70 => "B",
                >= 65 => "C+",
                >= 60 => "C",
                >= 50 => "D",
                _ => "F"
            };
        }

        private static double ComputeGradePoint4Scale(string? letterGrade, double? totalScore)
        {
            var normalized = (letterGrade ?? string.Empty).Trim().ToUpperInvariant();
            return normalized switch
            {
                "A+" or "A" => 4.0,
                "A-" => 3.7,
                "B+" => 3.3,
                "B" => 3.0,
                "B-" => 2.7,
                "C+" => 2.3,
                "C" => 2.0,
                "C-" => 1.7,
                "D+" => 1.3,
                "D" => 1.0,
                "F" => 0.0,
                _ => totalScore.HasValue ? ComputeGradePoint4Scale(GetLetterGrade(totalScore.Value), null) : 0.0
            };
        }

        private static string EscapeCsvField(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            var sanitized = value;
            if (sanitized.StartsWith("=") || sanitized.StartsWith("+") || sanitized.StartsWith("-") || sanitized.StartsWith("@"))
            {
                sanitized = "'" + sanitized;
            }

            if (sanitized.Contains(',') || sanitized.Contains('"') || sanitized.Contains('\n') || sanitized.Contains('\r'))
            {
                return $"\"{sanitized.Replace("\"", "\"\"")}\"";
            }

            return sanitized;
        }
    }
}
