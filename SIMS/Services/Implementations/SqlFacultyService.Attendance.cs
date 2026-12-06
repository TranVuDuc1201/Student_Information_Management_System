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
                PlannedSessionsCount = AttendancePolicyHelper.DefaultTotalSessions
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

                double cRate = AttendancePolicyHelper.CalculateAttendanceRate(cPresent, cLate, cExcused, cTotal);

                int remainingAbsences = AttendancePolicyHelper.CalculateRemainingAllowedAbsences(cAbsent);
                bool isAtRisk = AttendancePolicyHelper.IsAtRisk(cRate, cAbsent, cTotal);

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

                // Recalculate cumulative attendance rate via AttendancePolicyHelper
                var allRecs = enrollment.AttendanceRecords;
                int totalSessions = allRecs.Count;
                int presentCount = allRecs.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                int lateCount = allRecs.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                int excusedCount = allRecs.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                int absentCount = allRecs.Count(r =>
                    string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                double rate = AttendancePolicyHelper.CalculateAttendanceRate(presentCount, lateCount, excusedCount, totalSessions);

                // Optional Gradebook Attendance Score Sync (0.0 - 10.0)
                if (input.SyncAttendanceScoreToGradebook && totalSessions > 0)
                {
                    enrollment.AttendanceScore = AttendancePolicyHelper.CalculateAttendanceScore(rate);

                    if (string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    {
                        double totalScore = Math.Round(
                            (enrollment.AttendanceScore ?? 0) +
                            (enrollment.MidtermScore ?? 0) +
                            (enrollment.AssignmentScore ?? 0) +
                            (enrollment.FinalScore ?? 0), 2);
                        enrollment.TotalScore = totalScore;
                        enrollment.LetterGrade = GradingHelper.GetLetterGrade(totalScore);
                        studentsNeedingGpaRecalc.Add(enrollment.StudentId);
                    }
                }

                // Notify student when marked Absent
                if (string.Equals(normalizedStatus, "Absent", StringComparison.OrdinalIgnoreCase))
                {
                    bool isAtRisk = AttendancePolicyHelper.IsAtRisk(rate, absentCount, totalSessions);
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
                        double gp = GradingHelper.ComputeGradePoint4Scale(enr.LetterGrade, enr.TotalScore);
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
            sb.AppendLine(string.Join(",", headerCols.Select(CsvExportHelper.EscapeCsvField)));

            foreach (var e in enrollments)
            {
                var recs = e.AttendanceRecords ?? new List<AttendanceRecord>();
                int cTotal = recs.Count;
                int cPresent = recs.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                int cLate = recs.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                int cExcused = recs.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                int cAbsent = recs.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));

                double cRate = AttendancePolicyHelper.CalculateAttendanceRate(cPresent, cLate, cExcused, cTotal);

                string eligibility = cTotal == 0
                    ? "Pending"
                    : (AttendancePolicyHelper.IsAtRisk(cRate, cAbsent, cTotal) ? "At Risk" : "Eligible");

                var bySession = recs
                    .GroupBy(r => r.SessionNumber)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.RecordedAt).First().Status);

                var rowCols = new List<string>
                {
                    CsvExportHelper.EscapeCsvField(e.Student.StudentCode),
                    CsvExportHelper.EscapeCsvField(e.Student.FullName),
                    CsvExportHelper.EscapeCsvField(e.Student.Email),
                    cTotal > 0 ? cRate.ToString("0.0", CultureInfo.InvariantCulture) : "N/A",
                    e.AttendanceScore.HasValue ? e.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    cPresent.ToString(CultureInfo.InvariantCulture),
                    cLate.ToString(CultureInfo.InvariantCulture),
                    cExcused.ToString(CultureInfo.InvariantCulture),
                    cAbsent.ToString(CultureInfo.InvariantCulture),
                    CsvExportHelper.EscapeCsvField(eligibility)
                };

                foreach (var sNum in sessionNumbers)
                {
                    rowCols.Add(CsvExportHelper.EscapeCsvField(bySession.TryGetValue(sNum, out var st) ? st : "-"));
                }

                sb.AppendLine(string.Join(",", rowCols));
            }

            var content = CsvExportHelper.ToUtf8CsvBytes(sb.ToString());

            var safeCourseCode = string.Concat(course.CourseCode.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
            var fileName = $"SIMS_Attendance_{safeCourseCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

    }
}
