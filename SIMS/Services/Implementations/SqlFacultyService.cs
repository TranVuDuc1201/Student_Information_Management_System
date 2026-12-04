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
    public class SqlFacultyService : IFacultyService
    {
        private const int DefaultCourseCapacity = 40;
        private const int PlannedSessionsPerCourse = 20;
        private const int MaxAllowedAbsencesPerCourse = 4; // 20% of 20 sessions
        private const double MinRequiredAttendanceRate = 80.0;

        private static readonly HashSet<string> AllowedAnnouncementCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Notice",
            "Exam",
            "Assignment"
        };

        private static readonly HashSet<string> AllowedAttendanceStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Present",
            "Late",
            "Excused",
            "Absent"
        };

        private static readonly HashSet<string> AllowedDirectMessageCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Notice",
            "Attendance",
            "Grade",
            "Advising"
        };

        private static readonly HashSet<string> AllowedAdvisingTargetStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "In Review",
            "Resolved",
            "Closed"
        };

        private static readonly string[] StandardAdvisingCategories =
        {
            "Academic Advising",
            "Grade Inquiry",
            "Course Registration",
            "Attendance Appeal",
            "Technical Support"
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

        public async Task<FacultyAttendanceViewModel> GetAttendanceWorkspaceAsync(string facultyEmail, Guid? courseId = null, int? sessionNumber = null)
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

            var vm = new FacultyAttendanceViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = courseOptions.Count,
                PendingAdvisingCount = pendingAdvisingCount,
                AssignedCourses = courseOptions,
                PlannedSessionsCount = PlannedSessionsPerCourse
            };

            if (!ownedCourses.Any())
            {
                return vm;
            }

            // Ownership check: only select a course that belongs to this faculty
            var selectedEntity = courseId.HasValue
                ? ownedCourses.FirstOrDefault(c => c.CourseId == courseId.Value) ?? ownedCourses.First()
                : ownedCourses.First();

            vm.SelectedCourse = courseOptions.First(c => c.CourseId == selectedEntity.CourseId);

            // Resolve default time slot from Course.ScheduleTime via ScheduleParser
            var parsedSchedule = ScheduleParser.Parse(selectedEntity.ScheduleTime);
            string defaultTimeSlot = parsedSchedule.IsParsed && parsedSchedule.Slots.Any()
                ? parsedSchedule.Slots.First().TimeRange
                : (!string.IsNullOrWhiteSpace(selectedEntity.ScheduleTime) ? Truncate(selectedEntity.ScheduleTime.Trim(), 50) : "09:00 - 11:30");
            string defaultRoom = string.IsNullOrWhiteSpace(selectedEntity.Room) ? "TBA" : selectedEntity.Room.Trim();

            var enrollments = (selectedEntity.Enrollments ?? new List<Enrollment>())
                .Where(e => e.Student != null)
                .OrderBy(e => e.Student.StudentCode)
                .ToList();

            // Group recorded sessions across all enrollments of this course
            var allCourseRecords = enrollments
                .SelectMany(e => e.AttendanceRecords ?? Enumerable.Empty<AttendanceRecord>())
                .ToList();

            var recordedSessions = allCourseRecords
                .GroupBy(r => r.SessionNumber)
                .OrderByDescending(g => g.Key)
                .Select(g =>
                {
                    var sample = g.OrderByDescending(r => r.RecordedAt).First();
                    return new FacultyRecordedSessionSummaryViewModel
                    {
                        SessionNumber = g.Key,
                        SessionDate = sample.SessionDate,
                        TimeSlot = string.IsNullOrWhiteSpace(sample.TimeSlot) ? defaultTimeSlot : sample.TimeSlot,
                        Room = string.IsNullOrWhiteSpace(sample.Room) ? defaultRoom : sample.Room,
                        PresentCount = g.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase)),
                        LateCount = g.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase)),
                        ExcusedCount = g.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase)),
                        AbsentCount = g.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase)),
                        TotalMarked = g.Count()
                    };
                })
                .ToList();

            int nextNewSessionNumber = recordedSessions.Any()
                ? recordedSessions.Max(s => s.SessionNumber) + 1
                : 1;

            var editingSession = sessionNumber.HasValue
                ? recordedSessions.FirstOrDefault(s => s.SessionNumber == sessionNumber.Value)
                : null;

            vm.RecordedSessions = recordedSessions;
            vm.RecordedSessionsCount = recordedSessions.Count;
            vm.NextNewSessionNumber = nextNewSessionNumber;

            if (editingSession != null)
            {
                vm.IsEditingExistingSession = true;
                vm.ActiveSessionNumber = editingSession.SessionNumber;
                vm.SessionDate = editingSession.SessionDate;
                vm.TimeSlot = editingSession.TimeSlot;
                vm.Room = editingSession.Room;
            }
            else
            {
                vm.IsEditingExistingSession = false;
                vm.ActiveSessionNumber = nextNewSessionNumber;
                vm.SessionDate = DateTime.Today;
                vm.TimeSlot = defaultTimeSlot;
                vm.Room = defaultRoom;
            }

            // Build student rows using the exact policy from SqlStudentService.GetStudentAttendanceAsync
            var studentRows = new List<FacultyAttendanceStudentRowViewModel>();
            var studentRatesWithRecords = new List<double>();
            int atRiskCount = 0;

            foreach (var enrollment in enrollments)
            {
                var records = enrollment.AttendanceRecords ?? new List<AttendanceRecord>();
                int cTotal = records.Count;
                int cPresent = records.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                int cLate = records.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                int cExcused = records.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                int cAbsent = records.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                double cRate = cTotal > 0
                    ? Math.Round((double)(cPresent + cLate + cExcused) / cTotal * 100.0, 1)
                    : 0.0;

                int remainingAbsences = Math.Max(0, MaxAllowedAbsencesPerCourse - cAbsent);
                bool isAtRisk = cTotal > 0 && (cRate < MinRequiredAttendanceRate || cAbsent > MaxAllowedAbsencesPerCourse);

                if (cTotal > 0)
                {
                    studentRatesWithRecords.Add(cRate);
                }
                if (isAtRisk)
                {
                    atRiskCount++;
                }

                string selectedStatus = "Present";
                string? instructorNote = null;

                if (vm.IsEditingExistingSession)
                {
                    var existingRec = records.FirstOrDefault(r => r.SessionNumber == vm.ActiveSessionNumber);
                    if (existingRec != null)
                    {
                        selectedStatus = string.IsNullOrWhiteSpace(existingRec.Status) ? "Present" : existingRec.Status;
                        instructorNote = existingRec.InstructorNote;
                    }
                }

                studentRows.Add(new FacultyAttendanceStudentRowViewModel
                {
                    EnrollmentId = enrollment.EnrollmentId,
                    StudentId = enrollment.StudentId,
                    StudentCode = enrollment.Student.StudentCode,
                    StudentFullName = enrollment.Student.FullName,
                    StudentEmail = enrollment.Student.Email,
                    RecordedCount = cTotal,
                    CurrentAttendanceRate = cRate,
                    CurrentAttendanceScore = enrollment.AttendanceScore,
                    AbsentCount = cAbsent,
                    RemainingAllowedAbsences = remainingAbsences,
                    IsAtRisk = isAtRisk,
                    SelectedStatus = selectedStatus,
                    InstructorNote = instructorNote
                });
            }

            vm.StudentRows = studentRows;
            vm.TotalEnrolled = studentRows.Count;
            vm.AtRiskStudentsCount = atRiskCount;
            vm.CourseAverageAttendanceRate = studentRatesWithRecords.Any()
                ? Math.Round(studentRatesWithRecords.Average(), 1)
                : null;

            return vm;
        }

        public async Task<(bool Success, string Message)> SaveAttendanceSessionAsync(string facultyEmail, SaveAttendanceSessionInputModel input)
        {
            if (input == null || input.CourseId == Guid.Empty)
            {
                return (false, "Invalid attendance session submission.");
            }

            if (input.SessionNumber < 1 || input.SessionNumber > 100)
            {
                return (false, "Session number must be between 1 and 100.");
            }

            if (input.Entries == null || !input.Entries.Any())
            {
                return (false, "No student attendance entries were submitted.");
            }

            // Validate every submitted status against whitelist
            foreach (var entry in input.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Status) || !AllowedAttendanceStatuses.Contains(entry.Status.Trim()))
                {
                    return (false, "Invalid attendance status detected. Allowed values are Present, Late, Excused, or Absent.");
                }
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

            // IDOR Prevention: verify authenticated faculty owns the target course
            var course = await _context.Courses
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CourseId == input.CourseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                return (false, "Access denied. You can only record attendance for courses assigned to you.");
            }

            // Load ONLY enrollments belonging to this verified course
            var courseEnrollments = await _context.Enrollments
                .Include(e => e.Student)
                .Include(e => e.AttendanceRecords)
                .Where(e => e.CourseId == course.CourseId)
                .ToListAsync();

            var enrollmentMap = courseEnrollments.ToDictionary(e => e.EnrollmentId);
            bool isEdit = courseEnrollments.Any(e => e.AttendanceRecords.Any(r => r.SessionNumber == input.SessionNumber));

            var utcSessionDate = DateTime.SpecifyKind(input.SessionDate.Date, DateTimeKind.Utc);
            var cleanTimeSlot = Truncate(input.TimeSlot.Trim(), 50);
            var cleanRoom = Truncate(input.Room.Trim(), 100);
            var nowUtc = DateTime.UtcNow;

            var studentsNeedingGpaRecalc = new HashSet<Guid>();
            int processedCount = 0;
            int absentNotificationsCount = 0;

            foreach (var entry in input.Entries)
            {
                // Second IDOR guard: ignore any EnrollmentId not belonging to this course
                if (!enrollmentMap.TryGetValue(entry.EnrollmentId, out var enrollment))
                {
                    continue;
                }

                var normalizedStatus = AllowedAttendanceStatuses.First(s =>
                    s.Equals(entry.Status.Trim(), StringComparison.OrdinalIgnoreCase));

                var cleanNote = string.IsNullOrWhiteSpace(entry.InstructorNote)
                    ? null
                    : Truncate(entry.InstructorNote.Trim(), 300);

                var existingRecord = enrollment.AttendanceRecords
                    .FirstOrDefault(r => r.SessionNumber == input.SessionNumber);

                if (existingRecord != null)
                {
                    existingRecord.SessionDate = utcSessionDate;
                    existingRecord.TimeSlot = cleanTimeSlot;
                    existingRecord.Room = cleanRoom;
                    existingRecord.Status = normalizedStatus;
                    existingRecord.InstructorNote = cleanNote;
                    existingRecord.RecordedAt = nowUtc;
                }
                else
                {
                    var newRecord = new AttendanceRecord
                    {
                        Id = Guid.NewGuid(),
                        EnrollmentId = enrollment.EnrollmentId,
                        SessionNumber = input.SessionNumber,
                        SessionDate = utcSessionDate,
                        TimeSlot = cleanTimeSlot,
                        Room = cleanRoom,
                        Status = normalizedStatus,
                        InstructorNote = cleanNote,
                        RecordedAt = nowUtc
                    };
                    enrollment.AttendanceRecords.Add(newRecord);
                    await _context.AttendanceRecords.AddAsync(newRecord);
                }

                processedCount++;

                // Recalculate cumulative attendance rate (exact policy from SqlStudentService)
                var allRecs = enrollment.AttendanceRecords;
                int totalSessions = allRecs.Count;
                int attendedCount = allRecs.Count(r =>
                    string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                int absentCount = allRecs.Count(r =>
                    string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                double rate = totalSessions > 0
                    ? Math.Round((double)attendedCount / totalSessions * 100.0, 1)
                    : 0.0;

                // Optional Gradebook Attendance Score Sync (0.0 - 10.0)
                if (input.SyncAttendanceScoreToGradebook && totalSessions > 0)
                {
                    enrollment.AttendanceScore = Math.Round(rate / 10.0, 1);

                    if (string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    {
                        double totalScore = Math.Round(
                            (enrollment.AttendanceScore ?? 0) +
                            (enrollment.MidtermScore ?? 0) +
                            (enrollment.AssignmentScore ?? 0) +
                            (enrollment.FinalScore ?? 0), 2);
                        enrollment.TotalScore = totalScore;
                        enrollment.LetterGrade = GetLetterGrade(totalScore);
                        studentsNeedingGpaRecalc.Add(enrollment.StudentId);
                    }
                }

                // Notify student when marked Absent
                if (string.Equals(normalizedStatus, "Absent", StringComparison.OrdinalIgnoreCase))
                {
                    bool isAtRisk = rate < MinRequiredAttendanceRate || absentCount > MaxAllowedAbsencesPerCourse;
                    string baseMsg = $"You were marked Absent for {course.CourseCode} Session #{input.SessionNumber} on {utcSessionDate:MMM dd, yyyy} ({cleanTimeSlot}). Current attendance: {rate:0.0}%.";
                    string fullMsg = isAtRisk
                        ? $"{baseMsg} Warning: Your attendance rate is below the 80% minimum threshold — exam eligibility is at risk."
                        : baseMsg;

                    await _context.Notifications.AddAsync(new Notification
                    {
                        Id = Guid.NewGuid(),
                        StudentId = enrollment.StudentId,
                        Category = "Attendance",
                        Title = Truncate($"Absence Recorded: {course.CourseCode} (Session #{input.SessionNumber})", 150),
                        Message = Truncate(fullMsg, 500),
                        IsUnread = true,
                        Timestamp = nowUtc
                    });
                    absentNotificationsCount++;
                }
            }

            if (processedCount == 0)
            {
                return (false, "No valid student enrollments matched this course.");
            }

            // Recalculate cumulative 4.0 GPA if any Submitted enrollments were synced
            if (studentsNeedingGpaRecalc.Any())
            {
                var affectedStudents = await _context.Students
                    .Include(s => s.Enrollments)
                        .ThenInclude(e => e.Course)
                    .Where(s => studentsNeedingGpaRecalc.Contains(s.Id))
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
            }

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = isEdit ? "Attendance Session Updated" : "Attendance Session Recorded",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Course: {course.CourseCode} | Session #{input.SessionNumber}",
                Timestamp = nowUtc,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            var actionVerb = isEdit ? "Updated" : "Recorded";
            var syncNote = input.SyncAttendanceScoreToGradebook ? " Grade Book attendance scores synced." : string.Empty;
            var absentNote = absentNotificationsCount > 0 ? $" {absentNotificationsCount} absence alert(s) sent." : string.Empty;
            return (true, $"{actionVerb} Session #{input.SessionNumber} attendance for {processedCount} {(processedCount == 1 ? "student" : "students")} in {course.CourseCode}.{syncNote}{absentNote}");
        }

        public async Task<(byte[] Content, string FileName)> ExportCourseAttendanceCsvAsync(string facultyEmail, Guid courseId)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // IDOR Prevention: verify course ownership
            var course = await _context.Courses
                .AsNoTracking()
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.Student)
                .Include(c => c.Enrollments)
                    .ThenInclude(e => e.AttendanceRecords)
                .FirstOrDefaultAsync(c => c.CourseId == courseId && c.FacultyId == faculty.FacultyId);

            if (course == null)
            {
                throw new UnauthorizedAccessException("You do not have permission to export attendance for this course.");
            }

            var enrollments = course.Enrollments
                .Where(e => e.Student != null)
                .OrderBy(e => e.Student.StudentCode)
                .ToList();

            var sessionNumbers = enrollments
                .SelectMany(e => e.AttendanceRecords ?? Enumerable.Empty<AttendanceRecord>())
                .Select(r => r.SessionNumber)
                .Distinct()
                .OrderBy(n => n)
                .ToList();

            var sb = new StringBuilder();
            var headerCols = new List<string>
            {
                "Student Code",
                "Student Name",
                "Email",
                "Attendance Rate (%)",
                "Attendance Score (/10)",
                "Present",
                "Late",
                "Excused",
                "Absent",
                "Eligibility Status"
            };
            headerCols.AddRange(sessionNumbers.Select(n => $"Session #{n}"));
            sb.AppendLine(string.Join(",", headerCols.Select(EscapeCsvField)));

            foreach (var e in enrollments)
            {
                var recs = e.AttendanceRecords ?? new List<AttendanceRecord>();
                int cTotal = recs.Count;
                int cPresent = recs.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                int cLate = recs.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                int cExcused = recs.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                int cAbsent = recs.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                double cRate = cTotal > 0
                    ? Math.Round((double)(cPresent + cLate + cExcused) / cTotal * 100.0, 1)
                    : 0.0;

                string eligibility = cTotal == 0
                    ? "Pending"
                    : (cRate < MinRequiredAttendanceRate || cAbsent > MaxAllowedAbsencesPerCourse ? "At Risk" : "Eligible");

                var bySession = recs.ToDictionary(r => r.SessionNumber, r => r.Status);

                var rowCols = new List<string>
                {
                    EscapeCsvField(e.Student.StudentCode),
                    EscapeCsvField(e.Student.FullName),
                    EscapeCsvField(e.Student.Email),
                    cTotal > 0 ? cRate.ToString("0.0", CultureInfo.InvariantCulture) : "N/A",
                    e.AttendanceScore.HasValue ? e.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    cPresent.ToString(CultureInfo.InvariantCulture),
                    cLate.ToString(CultureInfo.InvariantCulture),
                    cExcused.ToString(CultureInfo.InvariantCulture),
                    cAbsent.ToString(CultureInfo.InvariantCulture),
                    EscapeCsvField(eligibility)
                };

                foreach (var sNum in sessionNumbers)
                {
                    rowCols.Add(EscapeCsvField(bySession.TryGetValue(sNum, out var st) ? st : "-"));
                }

                sb.AppendLine(string.Join(",", rowCols));
            }

            var utf8Bom = Encoding.UTF8.GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var content = new byte[utf8Bom.Length + bodyBytes.Length];
            Buffer.BlockCopy(utf8Bom, 0, content, 0, utf8Bom.Length);
            Buffer.BlockCopy(bodyBytes, 0, content, utf8Bom.Length, bodyBytes.Length);

            var safeCourseCode = string.Concat(course.CourseCode.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
            var fileName = $"SIMS_Attendance_{safeCourseCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

        public async Task<FacultyRosterViewModel> GetStudentRosterAsync(
            string facultyEmail,
            Guid? courseId = null,
            string? standingFilter = null,
            string? searchQuery = null)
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

            // Ownership check on optional courseId scope
            Course? selectedCourseEntity = courseId.HasValue
                ? ownedCourses.FirstOrDefault(c => c.CourseId == courseId.Value)
                : null;

            var coursesInScope = selectedCourseEntity != null
                ? new List<Course> { selectedCourseEntity }
                : ownedCourses;

            var selectedCourseLabel = selectedCourseEntity != null
                ? $"{selectedCourseEntity.CourseCode} — {selectedCourseEntity.CourseName}"
                : "All Assigned Courses";

            var scopedEntries = new List<FacultyRosterStudentItemViewModel>();

            foreach (var course in coursesInScope)
            {
                var schedule = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime;
                var room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room;

                foreach (var enrollment in (course.Enrollments ?? new List<Enrollment>()).Where(e => e.Student != null))
                {
                    var student = enrollment.Student;
                    var records = enrollment.AttendanceRecords ?? new List<AttendanceRecord>();

                    int cTotal = records.Count;
                    int cPresent = records.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                    int cLate = records.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                    int cExcused = records.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                    int cAbsent = records.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                    double cRate = cTotal > 0
                        ? Math.Round((double)(cPresent + cLate + cExcused) / cTotal * 100.0, 1)
                        : 0.0;

                    int remainingAbsences = Math.Max(0, MaxAllowedAbsencesPerCourse - cAbsent);

                    bool isGraded = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase) &&
                                    enrollment.TotalScore.HasValue;
                    string gradeStatus = isGraded ? "Submitted" : "In Progress";
                    string letterGrade = isGraded
                        ? (!string.IsNullOrWhiteSpace(enrollment.LetterGrade) ? enrollment.LetterGrade : GetLetterGrade(enrollment.TotalScore!.Value))
                        : "N/A";

                    bool attendanceRisk = cTotal > 0 && (cRate < MinRequiredAttendanceRate || cAbsent > MaxAllowedAbsencesPerCourse);
                    bool gradeRisk = isGraded && enrollment.TotalScore!.Value < 60.0;
                    bool isAtRisk = attendanceRisk || gradeRisk;

                    string? riskReason = (attendanceRisk, gradeRisk) switch
                    {
                        (true, true) => "Attendance & grade warning",
                        (true, false) => "Attendance below 80%",
                        (false, true) => "Low course score",
                        _ => null
                    };

                    scopedEntries.Add(new FacultyRosterStudentItemViewModel
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        StudentId = student.Id,
                        StudentCode = student.StudentCode,
                        FullName = student.FullName,
                        Initials = ExtractInitials(student.FullName),
                        Email = student.Email,
                        Program = string.IsNullOrWhiteSpace(student.Program) ? "General Studies" : student.Program,
                        EnrollmentDate = student.EnrollmentDate,
                        StudentStatus = string.IsNullOrWhiteSpace(student.Status) ? "Active" : student.Status,
                        CumulativeGpa = student.Gpa,
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        Credits = course.Credits,
                        ScheduleTime = schedule,
                        Room = room,
                        AttendanceScore = enrollment.AttendanceScore,
                        MidtermScore = enrollment.MidtermScore,
                        AssignmentScore = enrollment.AssignmentScore,
                        FinalScore = enrollment.FinalScore,
                        TotalScore = enrollment.TotalScore,
                        LetterGrade = letterGrade,
                        GradeStatus = gradeStatus,
                        FacultyNote = enrollment.Note,
                        RecordedSessionsCount = cTotal,
                        PresentCount = cPresent,
                        LateCount = cLate,
                        ExcusedCount = cExcused,
                        AbsentCount = cAbsent,
                        AttendanceRate = cRate,
                        RemainingAllowedAbsences = remainingAbsences,
                        IsAtRisk = isAtRisk,
                        RiskReason = riskReason
                    });
                }
            }

            // Compute unfiltered KPI metrics & standing pill counts over selected course scope
            var distinctStudents = scopedEntries
                .GroupBy(r => r.StudentId)
                .Select(g => g.First())
                .ToList();

            double? avgGpa = distinctStudents.Any()
                ? Math.Round(distinctStudents.Average(s => s.CumulativeGpa), 2)
                : null;

            var entriesWithAttendance = scopedEntries.Where(r => r.RecordedSessionsCount > 0).ToList();
            double? avgAttendance = entriesWithAttendance.Any()
                ? Math.Round(entriesWithAttendance.Average(r => r.AttendanceRate), 1)
                : null;

            int allCount = scopedEntries.Count;
            int atRiskCount = scopedEntries.Count(r => r.IsAtRisk);
            int goodStandingCount = allCount - atRiskCount;
            int gradedCount = scopedEntries.Count(r => r.GradeStatus == "Submitted");
            int pendingGradeCount = allCount - gradedCount;

            // Normalize standing filter
            string normalizedStanding = (standingFilter ?? "All").Trim() switch
            {
                var s when s.Equals("GoodStanding", StringComparison.OrdinalIgnoreCase) => "GoodStanding",
                var s when s.Equals("AtRisk", StringComparison.OrdinalIgnoreCase) => "AtRisk",
                var s when s.Equals("PendingGrade", StringComparison.OrdinalIgnoreCase) => "PendingGrade",
                var s when s.Equals("Graded", StringComparison.OrdinalIgnoreCase) => "Graded",
                _ => "All"
            };

            IEnumerable<FacultyRosterStudentItemViewModel> filtered = scopedEntries;

            filtered = normalizedStanding switch
            {
                "GoodStanding" => filtered.Where(r => !r.IsAtRisk),
                "AtRisk" => filtered.Where(r => r.IsAtRisk),
                "PendingGrade" => filtered.Where(r => r.GradeStatus != "Submitted"),
                "Graded" => filtered.Where(r => r.GradeStatus == "Submitted"),
                _ => filtered
            };

            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                var q = searchQuery.Trim().ToLowerInvariant();
                filtered = filtered.Where(r =>
                    r.FullName.ToLowerInvariant().Contains(q) ||
                    r.StudentCode.ToLowerInvariant().Contains(q) ||
                    r.Email.ToLowerInvariant().Contains(q) ||
                    r.Program.ToLowerInvariant().Contains(q) ||
                    r.CourseCode.ToLowerInvariant().Contains(q));
            }

            var orderedEntries = filtered
                .OrderBy(r => r.CourseCode)
                .ThenBy(r => r.FullName)
                .ToList();

            return new FacultyRosterViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = courseOptions.Count,
                PendingAdvisingCount = pendingAdvisingCount,
                AssignedCourses = courseOptions,
                SelectedCourseId = selectedCourseEntity?.CourseId,
                SelectedCourseLabel = selectedCourseLabel,
                StandingFilter = normalizedStanding,
                SearchQuery = searchQuery?.Trim() ?? string.Empty,
                TotalEnrollmentsCount = allCount,
                UniqueStudentsCount = distinctStudents.Count,
                AverageStudentGpa = avgGpa,
                AverageAttendanceRate = avgAttendance,
                AtRiskCount = atRiskCount,
                AllCount = allCount,
                GoodStandingCount = goodStandingCount,
                PendingGradeCount = pendingGradeCount,
                GradedCount = gradedCount,
                RosterEntries = orderedEntries
            };
        }

        public async Task<(bool Success, string Message)> SendDirectStudentMessageAsync(string facultyEmail, SendStudentMessageInputModel input)
        {
            if (input == null || input.EnrollmentId == Guid.Empty)
            {
                return (false, "Invalid student message request.");
            }

            var category = (input.Category ?? string.Empty).Trim();
            if (!AllowedDirectMessageCategories.Contains(category))
            {
                return (false, "Invalid message category. Allowed values are Notice, Attendance, Grade, or Advising.");
            }

            var normalizedCategory = AllowedDirectMessageCategories.First(c =>
                c.Equals(category, StringComparison.OrdinalIgnoreCase));

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.");
            }

            // Load target Enrollment with Course & Student and enforce strict IDOR ownership check
            var enrollment = await _context.Enrollments
                .AsNoTracking()
                .Include(e => e.Course)
                .Include(e => e.Student)
                .FirstOrDefaultAsync(e => e.EnrollmentId == input.EnrollmentId);

            if (enrollment == null || enrollment.Course == null || enrollment.Student == null ||
                enrollment.Course.FacultyId != faculty.FacultyId)
            {
                return (false, "Access denied. You can only message students enrolled in your assigned courses.");
            }

            var notifTitle = Truncate($"[{enrollment.Course.CourseCode}] {input.Title.Trim()}", 150);
            var notifMessage = Truncate($"{input.Message.Trim()} — {faculty.FacultyName}", 500);

            await _context.Notifications.AddAsync(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = enrollment.StudentId,
                Category = normalizedCategory,
                Title = notifTitle,
                Message = notifMessage,
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Faculty Direct Message Sent",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Student: {enrollment.Student.StudentCode} ({enrollment.Course.CourseCode})",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            return (true, $"Message sent to {enrollment.Student.FullName} ({enrollment.Student.StudentCode}) for {enrollment.Course.CourseCode}.");
        }

        public async Task<(byte[] Content, string FileName)> ExportRosterCsvAsync(string facultyEmail, Guid? courseId = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            if (courseId.HasValue)
            {
                var ownsCourse = await _context.Courses
                    .AsNoTracking()
                    .AnyAsync(c => c.CourseId == courseId.Value && c.FacultyId == faculty.FacultyId);

                if (!ownsCourse)
                {
                    throw new UnauthorizedAccessException("You do not have permission to export this course roster.");
                }
            }

            var roster = await GetStudentRosterAsync(facultyEmail, courseId, standingFilter: "All", searchQuery: null);

            var sb = new StringBuilder();
            sb.AppendLine("Student Code,Full Name,Email,Program,Course Code,Cumulative GPA,Attendance Rate (%),Present,Late,Excused,Absent,Course Score (/100),Letter Grade,Grade Status,Standing");

            foreach (var r in roster.RosterEntries)
            {
                string standingText = r.IsAtRisk
                    ? $"At Risk ({r.RiskReason})"
                    : "Good Standing";

                sb.AppendLine(string.Join(",",
                    EscapeCsvField(r.StudentCode),
                    EscapeCsvField(r.FullName),
                    EscapeCsvField(r.Email),
                    EscapeCsvField(r.Program),
                    EscapeCsvField(r.CourseCode),
                    r.CumulativeGpa.ToString("0.00", CultureInfo.InvariantCulture),
                    r.RecordedSessionsCount > 0 ? r.AttendanceRate.ToString("0.0", CultureInfo.InvariantCulture) : "N/A",
                    r.PresentCount.ToString(CultureInfo.InvariantCulture),
                    r.LateCount.ToString(CultureInfo.InvariantCulture),
                    r.ExcusedCount.ToString(CultureInfo.InvariantCulture),
                    r.AbsentCount.ToString(CultureInfo.InvariantCulture),
                    r.TotalScore.HasValue ? r.TotalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    EscapeCsvField(r.LetterGrade),
                    EscapeCsvField(r.GradeStatus),
                    EscapeCsvField(standingText)));
            }

            var utf8Bom = Encoding.UTF8.GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var content = new byte[utf8Bom.Length + bodyBytes.Length];
            Buffer.BlockCopy(utf8Bom, 0, content, 0, utf8Bom.Length);
            Buffer.BlockCopy(bodyBytes, 0, content, utf8Bom.Length, bodyBytes.Length);

            var scopeCode = roster.SelectedCourseId.HasValue
                ? roster.AssignedCourses.FirstOrDefault(c => c.CourseId == roster.SelectedCourseId.Value)?.CourseCode ?? "Course"
                : "AllCourses";
            var safeScope = string.Concat(scopeCode.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
            var fileName = $"SIMS_Roster_{safeScope}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

        public async Task<FacultyAdvisingViewModel> GetAdvisingRequestsAsync(
            string facultyEmail,
            string? statusFilter = null,
            string? priorityFilter = null,
            string? categoryFilter = null,
            string? searchQuery = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // Load assigned courses & student enrollment map for SharedCourseCodes context
            var ownedCourses = await _context.Courses
                .AsNoTracking()
                .Where(c => c.FacultyId == faculty.FacultyId)
                .Include(c => c.Enrollments)
                .OrderBy(c => c.CourseCode)
                .ToListAsync();

            var studentSharedCoursesMap = new Dictionary<Guid, List<string>>();
            foreach (var course in ownedCourses)
            {
                foreach (var enr in course.Enrollments ?? Enumerable.Empty<Enrollment>())
                {
                    if (!studentSharedCoursesMap.TryGetValue(enr.StudentId, out var codes))
                    {
                        codes = new List<string>();
                        studentSharedCoursesMap[enr.StudentId] = codes;
                    }
                    if (!codes.Contains(course.CourseCode))
                    {
                        codes.Add(course.CourseCode);
                    }
                }
            }

            // Strict IDOR scope: ONLY tickets explicitly targeted at this faculty member
            var rawTickets = await _context.SupportTickets
                .AsNoTracking()
                .Where(t => t.TargetFacultyId == faculty.FacultyId)
                .Include(t => t.Student)
                .ToListAsync();

            var allMapped = rawTickets
                .Where(t => t.Student != null)
                .Select(t => new FacultyAdvisingTicketItemViewModel
                {
                    Id = t.Id,
                    TicketCode = t.TicketCode,
                    Category = string.IsNullOrWhiteSpace(t.Category) ? "Academic Advising" : t.Category,
                    Subject = t.Subject,
                    Message = t.Message,
                    Priority = string.IsNullOrWhiteSpace(t.Priority) ? "Normal" : t.Priority,
                    Status = string.IsNullOrWhiteSpace(t.Status) ? "Open" : t.Status,
                    PreferredMeetingDate = t.PreferredMeetingDate,
                    ResponseMessage = t.ResponseMessage,
                    CreatedAt = t.CreatedAt,
                    UpdatedAt = t.UpdatedAt,
                    StudentId = t.StudentId,
                    StudentCode = t.Student.StudentCode,
                    StudentFullName = t.Student.FullName,
                    StudentInitials = ExtractInitials(t.Student.FullName),
                    StudentEmail = t.Student.Email,
                    StudentProgram = string.IsNullOrWhiteSpace(t.Student.Program) ? "General Studies" : t.Student.Program,
                    StudentGpa = t.Student.Gpa,
                    SharedCourseCodes = studentSharedCoursesMap.TryGetValue(t.StudentId, out var codes)
                        ? codes.OrderBy(c => c).ToList()
                        : new List<string>()
                })
                .ToList();

            // Unfiltered KPI metrics & pill counts
            int allCount = allMapped.Count;
            int openCount = allMapped.Count(t => string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase));
            int inReviewCount = allMapped.Count(t => string.Equals(t.Status, "In Review", StringComparison.OrdinalIgnoreCase));
            int resolvedCount = allMapped.Count(t => string.Equals(t.Status, "Resolved", StringComparison.OrdinalIgnoreCase));
            int closedCount = allMapped.Count(t => string.Equals(t.Status, "Closed", StringComparison.OrdinalIgnoreCase));
            int pendingAdvisingCount = openCount + inReviewCount;
            int urgentActiveCount = allMapped.Count(t => t.IsActionable && string.Equals(t.Priority, "Urgent", StringComparison.OrdinalIgnoreCase));

            var todayUtc = DateTime.UtcNow.Date;
            int upcomingMeetingsCount = allMapped.Count(t => t.IsActionable && t.PreferredMeetingDate.HasValue && t.PreferredMeetingDate.Value.Date >= todayUtc);

            var upcomingMeetings = allMapped
                .Where(t => t.IsActionable && t.PreferredMeetingDate.HasValue)
                .OrderBy(t => t.PreferredMeetingDate!.Value)
                .Take(4)
                .ToList();

            var availableCategories = StandardAdvisingCategories
                .Concat(allMapped.Select(t => t.Category))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            // Normalize filters
            string normalizedStatus = (statusFilter ?? "All").Trim() switch
            {
                var s when s.Equals("Open", StringComparison.OrdinalIgnoreCase) => "Open",
                var s when s.Equals("In Review", StringComparison.OrdinalIgnoreCase) => "In Review",
                var s when s.Equals("Resolved", StringComparison.OrdinalIgnoreCase) => "Resolved",
                var s when s.Equals("Closed", StringComparison.OrdinalIgnoreCase) => "Closed",
                _ => "All"
            };

            string normalizedPriority = (priorityFilter ?? "All").Trim() switch
            {
                var p when p.Equals("Urgent", StringComparison.OrdinalIgnoreCase) => "Urgent",
                var p when p.Equals("High", StringComparison.OrdinalIgnoreCase) => "High",
                var p when p.Equals("Normal", StringComparison.OrdinalIgnoreCase) => "Normal",
                _ => "All"
            };

            string normalizedCategory = string.IsNullOrWhiteSpace(categoryFilter) || categoryFilter.Equals("All", StringComparison.OrdinalIgnoreCase)
                ? "All"
                : categoryFilter.Trim();

            IEnumerable<FacultyAdvisingTicketItemViewModel> filtered = allMapped;

            if (normalizedStatus != "All")
            {
                filtered = filtered.Where(t => string.Equals(t.Status, normalizedStatus, StringComparison.OrdinalIgnoreCase));
            }
            if (normalizedPriority != "All")
            {
                filtered = filtered.Where(t => string.Equals(t.Priority, normalizedPriority, StringComparison.OrdinalIgnoreCase));
            }
            if (normalizedCategory != "All")
            {
                filtered = filtered.Where(t => string.Equals(t.Category, normalizedCategory, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                var q = searchQuery.Trim().ToLowerInvariant();
                filtered = filtered.Where(t =>
                    t.TicketCode.ToLowerInvariant().Contains(q) ||
                    t.Subject.ToLowerInvariant().Contains(q) ||
                    t.Message.ToLowerInvariant().Contains(q) ||
                    t.StudentFullName.ToLowerInvariant().Contains(q) ||
                    t.StudentCode.ToLowerInvariant().Contains(q) ||
                    t.Category.ToLowerInvariant().Contains(q));
            }

            // Sort: Open -> In Review -> Resolved -> Closed, then Urgent -> High -> Normal, then newest CreatedAt first
            var sortedTickets = filtered
                .OrderBy(t => GetTicketStatusOrder(t.Status))
                .ThenBy(t => GetTicketPriorityOrder(t.Priority))
                .ThenByDescending(t => t.CreatedAt)
                .ToList();

            return new FacultyAdvisingViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = ownedCourses.Count,
                PendingAdvisingCount = pendingAdvisingCount,
                StatusFilter = normalizedStatus,
                PriorityFilter = normalizedPriority,
                CategoryFilter = normalizedCategory,
                SearchQuery = searchQuery?.Trim() ?? string.Empty,
                AvailableCategories = availableCategories,
                OpenTicketsCount = openCount,
                InReviewTicketsCount = inReviewCount,
                ResolvedTicketsCount = resolvedCount,
                UpcomingMeetingsCount = upcomingMeetingsCount,
                AllCount = allCount,
                OpenCount = openCount,
                InReviewCount = inReviewCount,
                ResolvedCount = resolvedCount,
                ClosedCount = closedCount,
                UrgentActiveCount = urgentActiveCount,
                UpcomingMeetings = upcomingMeetings,
                Tickets = sortedTickets
            };
        }

        public async Task<(bool Success, string Message)> RespondToAdvisingTicketAsync(string facultyEmail, RespondAdvisingTicketInputModel input)
        {
            if (input == null || input.TicketId == Guid.Empty)
            {
                return (false, "Invalid advising response submission.");
            }

            var statusCandidate = (input.Status ?? string.Empty).Trim();
            if (!AllowedAdvisingTargetStatuses.Contains(statusCandidate))
            {
                return (false, "Invalid status. Allowed values are In Review, Resolved, or Closed.");
            }
            var normalizedStatus = AllowedAdvisingTargetStatuses.First(s =>
                s.Equals(statusCandidate, StringComparison.OrdinalIgnoreCase));

            var trimmedResponse = (input.ResponseMessage ?? string.Empty).Trim();
            if (trimmedResponse.Length < 5)
            {
                return (false, "Response message must be at least 5 characters long.");
            }
            if (trimmedResponse.Length > 1500)
            {
                trimmedResponse = trimmedResponse.Substring(0, 1500);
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

            // Strict IDOR check: load ticket and verify TargetFacultyId == currentFaculty.FacultyId
            var ticket = await _context.SupportTickets
                .Include(t => t.Student)
                .FirstOrDefaultAsync(t => t.Id == input.TicketId);

            if (ticket == null || ticket.Student == null || ticket.TargetFacultyId != faculty.FacultyId)
            {
                return (false, "Access denied. You can only respond to advising requests addressed to you.");
            }

            var nowUtc = DateTime.UtcNow;
            ticket.ResponseMessage = trimmedResponse;
            ticket.Status = normalizedStatus;
            ticket.UpdatedAt = nowUtc;

            var snippet = trimmedResponse.Length > 140 ? trimmedResponse.Substring(0, 140) + "..." : trimmedResponse;
            await _context.Notifications.AddAsync(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = ticket.StudentId,
                Category = "Advising",
                Title = Truncate($"Advisor Replied: {ticket.TicketCode} ({ticket.Status})", 150),
                Message = Truncate($"{faculty.FacultyName} updated your request \"{ticket.Subject}\": {snippet}", 500),
                IsUnread = true,
                Timestamp = nowUtc
            });

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = $"Advising Ticket {ticket.Status}",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Ticket: {ticket.TicketCode} ({ticket.Student.StudentCode})",
                Timestamp = nowUtc,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            return (true, $"Response sent for {ticket.TicketCode} — status updated to {ticket.Status} and {ticket.Student.FullName} notified.");
        }

        public async Task<(bool Success, string Message)> QuickUpdateTicketStatusAsync(string facultyEmail, UpdateAdvisingStatusInputModel input)
        {
            if (input == null || input.TicketId == Guid.Empty)
            {
                return (false, "Invalid status update request.");
            }

            var statusCandidate = (input.Status ?? string.Empty).Trim();
            if (!AllowedAdvisingTargetStatuses.Contains(statusCandidate))
            {
                return (false, "Invalid status. Allowed values are In Review, Resolved, or Closed.");
            }
            var normalizedStatus = AllowedAdvisingTargetStatuses.First(s =>
                s.Equals(statusCandidate, StringComparison.OrdinalIgnoreCase));

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.");
            }

            // Strict IDOR check
            var ticket = await _context.SupportTickets
                .Include(t => t.Student)
                .FirstOrDefaultAsync(t => t.Id == input.TicketId);

            if (ticket == null || ticket.Student == null || ticket.TargetFacultyId != faculty.FacultyId)
            {
                return (false, "Access denied. You can only update advising requests addressed to you.");
            }

            var nowUtc = DateTime.UtcNow;
            ticket.Status = normalizedStatus;
            ticket.UpdatedAt = nowUtc;

            await _context.Notifications.AddAsync(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = ticket.StudentId,
                Category = "Advising",
                Title = Truncate($"Request {ticket.Status}: {ticket.TicketCode}", 150),
                Message = Truncate($"{faculty.FacultyName} updated your request \"{ticket.Subject}\" to {ticket.Status}.", 500),
                IsUnread = true,
                Timestamp = nowUtc
            });

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = $"Advising Ticket {ticket.Status}",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Ticket: {ticket.TicketCode} ({ticket.Student.StudentCode})",
                Timestamp = nowUtc,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            return (true, $"Ticket {ticket.TicketCode} marked as {ticket.Status} and {ticket.Student.FullName} notified.");
        }

        public async Task<(byte[] Content, string FileName)> ExportAdvisingCsvAsync(string facultyEmail)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);

            // Strict IDOR scope: ONLY tickets addressed to this faculty member
            var tickets = await _context.SupportTickets
                .AsNoTracking()
                .Where(t => t.TargetFacultyId == faculty.FacultyId)
                .Include(t => t.Student)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("TicketCode,StudentCode,StudentName,Category,Priority,Status,PreferredMeetingDate,Subject,StudentMessage,AdvisorResponse,CreatedAt,UpdatedAt");

            foreach (var t in tickets.Where(x => x.Student != null))
            {
                sb.AppendLine(string.Join(",",
                    EscapeCsvField(t.TicketCode),
                    EscapeCsvField(t.Student.StudentCode),
                    EscapeCsvField(t.Student.FullName),
                    EscapeCsvField(t.Category),
                    EscapeCsvField(t.Priority),
                    EscapeCsvField(t.Status),
                    EscapeCsvField(t.PreferredMeetingDate.HasValue ? t.PreferredMeetingDate.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : ""),
                    EscapeCsvField(t.Subject),
                    EscapeCsvField(t.Message),
                    EscapeCsvField(t.ResponseMessage ?? ""),
                    EscapeCsvField(t.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                    EscapeCsvField(t.UpdatedAt.HasValue ? t.UpdatedAt.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "")));
            }

            var utf8Bom = Encoding.UTF8.GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var content = new byte[utf8Bom.Length + bodyBytes.Length];
            Buffer.BlockCopy(utf8Bom, 0, content, 0, utf8Bom.Length);
            Buffer.BlockCopy(bodyBytes, 0, content, utf8Bom.Length, bodyBytes.Length);

            var fileName = $"SIMS_Advising_{DateTime.UtcNow:yyyyMMdd}.csv";
            return (content, fileName);
        }

        private static int GetTicketStatusOrder(string status) => status.Trim().ToLowerInvariant() switch
        {
            "open" => 0,
            "in review" => 1,
            "resolved" => 2,
            "closed" => 3,
            _ => 4
        };

        private static int GetTicketPriorityOrder(string priority) => priority.Trim().ToLowerInvariant() switch
        {
            "urgent" => 0,
            "high" => 1,
            "normal" => 2,
            _ => 3
        };

        public async Task<FacultyAccountSettingsViewModel> GetAccountSettingsAsync(string facultyEmail, string activeTab = "profile")
        {
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                throw new KeyNotFoundException("Authenticated faculty identity is missing.");
            }

            var normalized = facultyEmail.Trim().ToLowerInvariant();
            var faculty = await _context.Faculties
                .AsNoTracking()
                .Include(f => f.AssignedCourses)
                    .ThenInclude(c => c.Enrollments)
                .FirstOrDefaultAsync(f => f.Email.ToLower() == normalized || f.FacultyName.ToLower() == normalized);

            if (faculty == null)
            {
                throw new KeyNotFoundException($"Faculty account '{facultyEmail}' was not found.");
            }

            var assignedCourses = (faculty.AssignedCourses ?? new List<Course>())
                .OrderBy(c => c.CourseCode)
                .ToList();

            var courseSummaries = assignedCourses.Select(c => new FacultyCourseSummaryItem
            {
                CourseId = c.CourseId,
                CourseCode = c.CourseCode,
                CourseName = c.CourseName,
                Credits = c.Credits,
                EnrolledCount = c.Enrollments?.Count ?? 0
            }).ToList();

            var pendingAdvisingCount = await _context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.TargetFacultyId == faculty.FacultyId &&
                                 (t.Status == "Open" || t.Status == "In Review"));

            var resolvedAdvisingCount = await _context.SupportTickets
                .AsNoTracking()
                .CountAsync(t => t.TargetFacultyId == faculty.FacultyId && t.Status == "Resolved");

            var facultyNameRef = faculty.FacultyName;
            var facultyEmailRef = faculty.Email;

            var recentLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a => a.Role == "Faculty" &&
                            (a.PerformedBy == facultyNameRef || a.TargetEntity.Contains(facultyEmailRef)))
                .OrderByDescending(a => a.Timestamp)
                .Take(15)
                .Select(a => new FacultyActivityItemViewModel
                {
                    Id = a.Id,
                    Action = a.Action,
                    TargetEntity = a.TargetEntity,
                    Severity = a.Severity,
                    Timestamp = a.Timestamp
                })
                .ToListAsync();

            var normalizedTab = (activeTab ?? "profile").Trim().ToLowerInvariant() switch
            {
                "security" => "security",
                "activity" => "activity",
                _ => "profile"
            };

            return new FacultyAccountSettingsViewModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = faculty.FacultyName,
                Initials = ExtractInitials(faculty.FacultyName),
                Email = faculty.Email,
                Department = string.IsNullOrWhiteSpace(faculty.Department) ? "Academic Faculty" : faculty.Department,
                AssignedCoursesCount = courseSummaries.Count,
                TotalActiveStudentsCount = courseSummaries.Sum(c => c.EnrolledCount),
                PendingAdvisingCount = pendingAdvisingCount,
                ResolvedAdvisingCount = resolvedAdvisingCount,
                ProfileInput = new UpdateFacultyProfileInputModel
                {
                    FacultyName = faculty.FacultyName,
                    Email = faculty.Email
                },
                PasswordInput = new ChangeFacultyPasswordInputModel(),
                RecentSecurityLogs = recentLogs,
                AssignedCourseSummaries = courseSummaries,
                ActiveTab = normalizedTab
            };
        }

        public async Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFacultyName)> UpdateFacultyProfileAsync(
            string currentFacultyEmail,
            UpdateFacultyProfileInputModel input)
        {
            if (input == null || string.IsNullOrWhiteSpace(input.FacultyName) || string.IsNullOrWhiteSpace(input.Email))
            {
                return (false, "Faculty name and institutional email are required.", null, null);
            }

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(currentFacultyEmail, asNoTracking: false);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.", null, null);
            }

            var newName = input.FacultyName.Trim();
            var newEmail = input.Email.Trim();
            var normalizedNewEmail = newEmail.ToLowerInvariant();
            var normalizedCurrentEmail = faculty.Email.Trim().ToLowerInvariant();

            if (!string.Equals(normalizedNewEmail, normalizedCurrentEmail, StringComparison.OrdinalIgnoreCase))
            {
                var existsInFaculties = await _context.Faculties.AnyAsync(f =>
                    f.FacultyId != faculty.FacultyId && f.Email.ToLower() == normalizedNewEmail);
                var existsInStudents = await _context.Students.AnyAsync(s =>
                    s.Email.ToLower() == normalizedNewEmail);
                var existsInAdmins = await _context.SystemAdmins.AnyAsync(a =>
                    a.Email.ToLower() == normalizedNewEmail);

                if (existsInFaculties || existsInStudents || existsInAdmins)
                {
                    return (false, $"The email '{newEmail}' is already registered to another SIMS account.", null, null);
                }
            }

            // Update ONLY FacultyName and Email (keep Department, FacultyId, PasswordHash untouched)
            faculty.FacultyName = newName;
            faculty.Email = newEmail;

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Faculty Profile Updated",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Faculty: {faculty.Email}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();

            return (true, "Your faculty profile and institutional email have been updated.", faculty.Email, faculty.FacultyName);
        }

        public async Task<(bool Success, string Message)> ChangeFacultyPasswordAsync(
            string facultyEmail,
            ChangeFacultyPasswordInputModel input)
        {
            if (input == null || string.IsNullOrWhiteSpace(input.CurrentPassword) || string.IsNullOrWhiteSpace(input.NewPassword))
            {
                return (false, "Please provide your current and new passwords.");
            }

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: false);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.");
            }

            bool isCurrentValid;
            try
            {
                isCurrentValid = BCrypt.Net.BCrypt.Verify(input.CurrentPassword, faculty.PasswordHash);
            }
            catch
            {
                isCurrentValid = false;
            }

            if (!isCurrentValid)
            {
                return (false, "Your current password is incorrect.");
            }

            if (string.Equals(input.CurrentPassword, input.NewPassword, StringComparison.Ordinal))
            {
                return (false, "New password must be different from your current password.");
            }

            if (input.NewPassword.Length < 8 || !input.NewPassword.Any(char.IsLetter) || !input.NewPassword.Any(char.IsDigit))
            {
                return (false, "New password must be at least 8 characters and include at least 1 letter and 1 digit.");
            }

            faculty.PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.NewPassword, 11);

            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Faculty Password Changed",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Faculty: {faculty.Email}",
                Timestamp = DateTime.UtcNow,
                Severity = "Warning"
            });

            await _context.SaveChangesAsync();

            return (true, "Your password has been updated securely using BCrypt work-factor 11.");
        }

        public async Task<(byte[] Content, string FileName)> ExportFacultyAccountDataJsonAsync(string facultyEmail)
        {
            var settings = await GetAccountSettingsAsync(facultyEmail);

            // Strictly exclude PasswordHash from portable export payload
            var exportPayload = new
            {
                exportedAtUtc = DateTime.UtcNow,
                portal = "SIMS Faculty Portal",
                facultyProfile = new
                {
                    facultyId = settings.FacultyId,
                    facultyName = settings.FacultyName,
                    email = settings.Email,
                    department = settings.Department,
                    accountStatus = "Active Faculty"
                },
                teachingSummary = new
                {
                    assignedCoursesCount = settings.AssignedCoursesCount,
                    totalActiveStudentsCount = settings.TotalActiveStudentsCount,
                    assignedCourses = settings.AssignedCourseSummaries.Select(c => new
                    {
                        c.CourseCode,
                        c.CourseName,
                        c.Credits,
                        c.EnrolledCount
                    })
                },
                advisingSummary = new
                {
                    pendingRequests = settings.PendingAdvisingCount,
                    resolvedRequests = settings.ResolvedAdvisingCount
                },
                recentAuditActivity = settings.RecentSecurityLogs.Select(l => new
                {
                    l.Action,
                    l.TargetEntity,
                    l.Severity,
                    timestampUtc = l.Timestamp
                })
            };

            var json = JsonSerializer.Serialize(exportPayload, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            var bytes = Encoding.UTF8.GetBytes(json);
            var fileName = $"SIMS_FacultyData_{DateTime.UtcNow:yyyyMMdd}.json";
            return (bytes, fileName);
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
