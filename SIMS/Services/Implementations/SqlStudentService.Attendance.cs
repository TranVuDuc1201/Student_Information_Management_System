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
        public async Task<StudentAttendanceViewModel> GetStudentAttendanceAsync(
            string userEmail,
            Guid? courseId = null,
            string? statusFilter = null,
            string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .AsSplitQuery()
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.AttendanceRecords)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var courseSummaries = new List<CourseAttendanceSummaryViewModel>();
            var courseOptions = new List<CourseFilterOptionViewModel>();
            var allLogs = new List<AttendanceLogItemViewModel>();

            int totalPresent = 0;
            int totalLate = 0;
            int totalAbsent = 0;
            int totalExcused = 0;
            int coursesAtRisk = 0;
            int coursesWarning = 0;

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    var instructorName = course.Faculty?.FacultyName ?? "Assigned Faculty";
                    var scheduleTime = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime;
                    var room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room;

                    courseOptions.Add(new CourseFilterOptionViewModel
                    {
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName
                    });

                    var records = enrollment.AttendanceRecords ?? new List<AttendanceRecord>();
                    int cPresent = records.Count(r => string.Equals(r.Status, "Present", StringComparison.OrdinalIgnoreCase));
                    int cLate = records.Count(r => string.Equals(r.Status, "Late", StringComparison.OrdinalIgnoreCase));
                    int cAbsent = records.Count(r => string.Equals(r.Status, "Absent", StringComparison.OrdinalIgnoreCase));
                    int cExcused = records.Count(r => string.Equals(r.Status, "Excused", StringComparison.OrdinalIgnoreCase));
                    int cTotal = records.Count;

                    totalPresent += cPresent;
                    totalLate += cLate;
                    totalAbsent += cAbsent;
                    totalExcused += cExcused;

                    double cRate = AttendancePolicyHelper.CalculateAttendanceRate(cPresent, cLate, cExcused, cTotal);

                    int remainingAbsences = AttendancePolicyHelper.CalculateRemainingAllowedAbsences(cAbsent);

                    string eligibility;
                    if (cTotal == 0)
                    {
                        eligibility = "Pending";
                    }
                    else if (AttendancePolicyHelper.IsAtRisk(cRate, cAbsent, cTotal))
                    {
                        eligibility = "At Risk";
                        coursesAtRisk++;
                    }
                    else if (remainingAbsences <= 1 || cRate < 85.0)
                    {
                        eligibility = "Warning";
                        coursesWarning++;
                    }
                    else
                    {
                        eligibility = "Eligible";
                    }

                    courseSummaries.Add(new CourseAttendanceSummaryViewModel
                    {
                        CourseId = course.CourseId,
                        EnrollmentId = enrollment.EnrollmentId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        InstructorName = instructorName,
                        ScheduleTime = scheduleTime,
                        Room = room,
                        TotalRecordedSessions = cTotal,
                        PlannedCourseSessions = AttendancePolicyHelper.DefaultTotalSessions,
                        PresentCount = cPresent,
                        LateCount = cLate,
                        AbsentCount = cAbsent,
                        ExcusedCount = cExcused,
                        AttendanceRate = cRate,
                        AttendanceScore = enrollment.AttendanceScore,
                        MaxAllowedAbsences = AttendancePolicyHelper.MaximumAllowedAbsences,
                        RemainingAllowedAbsences = remainingAbsences,
                        EligibilityStatus = eligibility
                    });

                    foreach (var rec in records)
                    {
                        allLogs.Add(new AttendanceLogItemViewModel
                        {
                            Id = rec.Id,
                            CourseId = course.CourseId,
                            CourseCode = course.CourseCode,
                            CourseName = course.CourseName,
                            SessionNumber = rec.SessionNumber,
                            SessionDate = rec.SessionDate,
                            TimeSlot = string.IsNullOrWhiteSpace(rec.TimeSlot) ? scheduleTime : rec.TimeSlot,
                            Room = string.IsNullOrWhiteSpace(rec.Room) ? room : rec.Room,
                            Status = string.IsNullOrWhiteSpace(rec.Status) ? "Present" : rec.Status,
                            InstructorName = instructorName,
                            InstructorNote = rec.InstructorNote,
                            RecordedAt = rec.RecordedAt
                        });
                    }
                }
            }

            int totalRecorded = totalPresent + totalLate + totalAbsent + totalExcused;
            double overallRate = AttendancePolicyHelper.CalculateAttendanceRate(totalPresent, totalLate, totalExcused, totalRecorded);

            string standing;
            if (totalRecorded == 0)
                standing = "Pending";
            else if (overallRate >= 90.0)
                standing = "Excellent (≥ 90%)";
            else if (overallRate >= AttendancePolicyHelper.MinimumAttendancePercentage)
                standing = "Good Standing (≥ 80%)";
            else
                standing = "At Risk (< 80%)";

            // Normalize status filter without altering overall KPI totals
            string normalizedStatus = "All";
            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                var candidate = statusFilter.Trim();
                if (string.Equals(candidate, "Present", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Present";
                else if (string.Equals(candidate, "Late", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Late";
                else if (string.Equals(candidate, "Absent", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Absent";
                else if (string.Equals(candidate, "Excused", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Excused";
            }

            string? trimmedSearch = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();

            var filteredLogs = allLogs
                .Where(l => !courseId.HasValue || l.CourseId == courseId.Value)
                .Where(l => normalizedStatus == "All" || string.Equals(l.Status, normalizedStatus, StringComparison.OrdinalIgnoreCase))
                .Where(l => string.IsNullOrWhiteSpace(trimmedSearch)
                    || l.CourseCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || l.CourseName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || l.Room.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(l.InstructorNote) && l.InstructorNote.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(l => l.SessionDate)
                .ThenByDescending(l => l.SessionNumber)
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

            var currentYear = DateTime.UtcNow.Year;

            return new StudentAttendanceViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AcademicYear = $"Academic Year {currentYear} - {currentYear + 1}",
                AvatarUrl = DefaultAvatarUrl,
                EnrolledCoursesCount = courseSummaries.Count,
                OverallAttendanceRate = overallRate,
                TotalSessionsRecorded = totalRecorded,
                PresentCount = totalPresent,
                LateCount = totalLate,
                AbsentCount = totalAbsent,
                ExcusedCount = totalExcused,
                AttendanceStanding = standing,
                CoursesAtRiskCount = coursesAtRisk,
                CoursesWarningCount = coursesWarning,
                MinimumRequiredRate = AttendancePolicyHelper.MinimumAttendancePercentage,
                CourseSummaries = courseSummaries,
                AttendanceLogs = filteredLogs,
                EnrolledCourseOptions = courseOptions,
                Notifications = notifications,
                SelectedCourseId = courseId,
                StatusFilter = normalizedStatus,
                SearchQuery = trimmedSearch
            };
        }

        public async Task<(byte[] Content, string FileName)> ExportAttendanceCsvAsync(string userEmail)
        {
            var data = await GetStudentAttendanceAsync(userEmail);
            var safeCode = string.IsNullOrWhiteSpace(data.StudentCode) ? "Student" : data.StudentCode.Trim();

            var sb = new StringBuilder();
            sb.AppendLine("SIMS Official Attendance Log Report");
            sb.AppendLine($"Student Name,{CsvExportHelper.EscapeCsvField(data.FullName)}");
            sb.AppendLine($"Student Code,{CsvExportHelper.EscapeCsvField(data.StudentCode)}");
            sb.AppendLine($"Program,{CsvExportHelper.EscapeCsvField(data.MajorProgram)}");
            sb.AppendLine($"Overall Attendance Rate,{data.OverallAttendanceRate.ToString("0.0", CultureInfo.InvariantCulture)}%");
            sb.AppendLine($"Attendance Standing,{CsvExportHelper.EscapeCsvField(data.AttendanceStanding)}");
            sb.AppendLine($"Policy,Present + Late + Excused count toward the 80% minimum exam eligibility requirement.");
            sb.AppendLine($"Generated (UTC),{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            sb.AppendLine();

            sb.AppendLine("Course Attendance Summary");
            sb.AppendLine("Course Code,Course Name,Instructor,Recorded Sessions,Present,Late,Excused,Absent,Attendance Rate (%),Attendance Score (/10),Remaining Allowed Absences,Eligibility Status");
            foreach (var c in data.CourseSummaries)
            {
                sb.AppendLine(string.Join(",",
                    CsvExportHelper.EscapeCsvField(c.CourseCode),
                    CsvExportHelper.EscapeCsvField(c.CourseName),
                    CsvExportHelper.EscapeCsvField(c.InstructorName),
                    c.TotalRecordedSessions.ToString(CultureInfo.InvariantCulture),
                    c.PresentCount.ToString(CultureInfo.InvariantCulture),
                    c.LateCount.ToString(CultureInfo.InvariantCulture),
                    c.ExcusedCount.ToString(CultureInfo.InvariantCulture),
                    c.AbsentCount.ToString(CultureInfo.InvariantCulture),
                    c.AttendanceRate.ToString("0.0", CultureInfo.InvariantCulture),
                    c.AttendanceScore.HasValue ? c.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.RemainingAllowedAbsences.ToString(CultureInfo.InvariantCulture),
                    CsvExportHelper.EscapeCsvField(c.EligibilityStatus)
                ));
            }

            sb.AppendLine();
            sb.AppendLine("Session-by-Session Attendance Log");
            sb.AppendLine("Session #,Date,Time Slot,Course Code,Course Name,Room,Status,Instructor,Remarks");
            foreach (var log in data.AttendanceLogs)
            {
                sb.AppendLine(string.Join(",",
                    log.SessionNumber.ToString(CultureInfo.InvariantCulture),
                    log.SessionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    CsvExportHelper.EscapeCsvField(log.TimeSlot),
                    CsvExportHelper.EscapeCsvField(log.CourseCode),
                    CsvExportHelper.EscapeCsvField(log.CourseName),
                    CsvExportHelper.EscapeCsvField(log.Room),
                    CsvExportHelper.EscapeCsvField(log.Status),
                    CsvExportHelper.EscapeCsvField(log.InstructorName),
                    CsvExportHelper.EscapeCsvField(log.InstructorNote ?? string.Empty)
                ));
            }

            var fileName = $"SIMS_Attendance_{safeCode}_{DateTime.UtcNow:yyyyMMdd}.csv";
            return (CsvExportHelper.ToUtf8CsvBytes(sb.ToString()), fileName);
        }

    }
}
