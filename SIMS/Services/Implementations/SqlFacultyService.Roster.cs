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
        public async Task<FacultyRosterViewModel> GetStudentRosterAsync(
            string facultyEmail,
            Guid? courseId = null,
            string? standingFilter = null,
            string? searchQuery = null)
        {
            var faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: true);
            return await BuildStudentRosterViewModelAsync(
                faculty,
                courseId,
                standingFilter,
                searchQuery,
                includePendingAdvisingCount: true);
        }

        private async Task<FacultyRosterViewModel> BuildStudentRosterViewModelAsync(
            Faculty faculty,
            Guid? courseId,
            string? standingFilter,
            string? searchQuery,
            bool includePendingAdvisingCount)
        {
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

            var pendingAdvisingCount = includePendingAdvisingCount
                ? await _context.SupportTickets
                    .AsNoTracking()
                    .CountAsync(t => t.TargetFacultyId == faculty.FacultyId &&
                                     (t.Status == "Open" || t.Status == "In Review"))
                : 0;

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

                    double cRate = AttendancePolicyHelper.CalculateAttendanceRate(cPresent, cLate, cExcused, cTotal);

                    int remainingAbsences = AttendancePolicyHelper.CalculateRemainingAllowedAbsences(cAbsent);

                    bool isGraded = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase) &&
                                    enrollment.TotalScore.HasValue;
                    string gradeStatus = isGraded ? "Submitted" : "In Progress";
                    string letterGrade = isGraded
                        ? (!string.IsNullOrWhiteSpace(enrollment.LetterGrade) ? enrollment.LetterGrade : GradingHelper.GetLetterGrade(enrollment.TotalScore!.Value))
                        : "N/A";

                    bool attendanceRisk = AttendancePolicyHelper.IsAtRisk(cRate, cAbsent, cTotal);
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
                ? Math.Round(entriesWithAttendance.Average(r => r.AttendanceRate), 1, MidpointRounding.AwayFromZero)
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

            var notifTitle = $"[{enrollment.Course.CourseCode}] {input.Title.Trim()}";
            var notifMessage = $"{input.Message.Trim()} — {faculty.FacultyName}";

            await _context.Notifications.AddAsync(NotificationFactory.DirectMessage(
                enrollment.StudentId,
                normalizedCategory,
                notifTitle,
                notifMessage));

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "Faculty Direct Message Sent",
                faculty.FacultyName,
                "Faculty",
                $"Student: {enrollment.Student.StudentCode} ({enrollment.Course.CourseCode})",
                actorUserId: faculty.FacultyId,
                targetUserId: enrollment.StudentId));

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

            var roster = await BuildStudentRosterViewModelAsync(
                faculty,
                courseId,
                standingFilter: "All",
                searchQuery: null,
                includePendingAdvisingCount: false);

            var builder = new CsvDocumentBuilder()
                .WithHeaders(
                    "Student Code", "Full Name", "Email", "Program", "Course Code",
                    "Cumulative GPA", "Attendance Rate (%)", "Present", "Late", "Excused", "Absent",
                    "Course Score (/100)", "Letter Grade", "Grade Status", "Standing");

            foreach (var r in roster.RosterEntries)
            {
                string standingText = r.IsAtRisk
                    ? $"At Risk ({r.RiskReason})"
                    : "Good Standing";

                builder.AddRow(
                    r.StudentCode,
                    r.FullName,
                    r.Email,
                    r.Program,
                    r.CourseCode,
                    r.CumulativeGpa.ToString("0.00", CultureInfo.InvariantCulture),
                    r.RecordedSessionsCount > 0 ? r.AttendanceRate.ToString("0.0", CultureInfo.InvariantCulture) : "N/A",
                    r.PresentCount.ToString(CultureInfo.InvariantCulture),
                    r.LateCount.ToString(CultureInfo.InvariantCulture),
                    r.ExcusedCount.ToString(CultureInfo.InvariantCulture),
                    r.AbsentCount.ToString(CultureInfo.InvariantCulture),
                    r.TotalScore.HasValue ? r.TotalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    r.LetterGrade,
                    r.GradeStatus,
                    standingText);
            }

            var content = builder.BuildBytes();

            var scopeCode = roster.SelectedCourseId.HasValue
                ? roster.AssignedCourses.FirstOrDefault(c => c.CourseId == roster.SelectedCourseId.Value)?.CourseCode ?? "Course"
                : "AllCourses";
            var safeScope = CsvExportHelper.SanitizeFileNameSegment(scopeCode, "Roster");
            var fileName = $"SIMS_Roster_{safeScope}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

    }
}
