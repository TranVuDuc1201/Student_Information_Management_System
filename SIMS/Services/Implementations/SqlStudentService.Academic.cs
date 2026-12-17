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
        public async Task<StudentGradesViewModel> GetStudentGradesAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var student = await BuildStudentLookupQuery(userEmail, asNoTracking: true)
                .AsSplitQuery()
                .Include(s => s.GpaHistories)
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .FirstOrDefaultAsync();

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var distribution = new Dictionary<string, int>
            {
                ["A"] = 0,
                ["B"] = 0,
                ["C"] = 0,
                ["D"] = 0,
                ["F"] = 0,
                ["In Progress"] = 0
            };

            var allCourseGrades = new List<CourseGradeItemViewModel>();
            int totalEarnedCredits = 0;
            int totalAttemptedCredits = 0;
            int gradedCount = 0;
            int inProgressCount = 0;
            int passedCount = 0;
            int totalGradedCredits = 0;
            double totalGradedQualityPoints = 0;
            double totalScoreSum = 0;
            int scoredCount = 0;

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    bool isGraded = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase);

                    string letterGrade = !string.IsNullOrWhiteSpace(enrollment.LetterGrade) && !string.Equals(enrollment.LetterGrade, "N/A", StringComparison.OrdinalIgnoreCase)
                        ? enrollment.LetterGrade.Trim().ToUpperInvariant()
                        : (enrollment.TotalScore.HasValue ? GradingHelper.GetLetterGrade(enrollment.TotalScore.Value) : "N/A");

                    double? gradePoint = isGraded
                        ? GradingHelper.ComputeGradePoint4Scale(letterGrade, enrollment.TotalScore)
                        : null;

                    bool isPassed = isGraded && gradePoint.HasValue && gradePoint.Value >= 1.0;

                    totalAttemptedCredits += course.Credits;

                    if (isGraded)
                    {
                        gradedCount++;
                        totalGradedCredits += course.Credits;
                        totalGradedQualityPoints += (gradePoint ?? 0.0) * course.Credits;
                        if (isPassed)
                        {
                            passedCount++;
                            totalEarnedCredits += course.Credits;
                        }

                        if (enrollment.TotalScore.HasValue)
                        {
                            totalScoreSum += enrollment.TotalScore.Value;
                            scoredCount++;
                        }

                        var tier = GradingHelper.GetGradeTier(letterGrade, enrollment.TotalScore);
                        distribution[tier]++;
                    }
                    else
                    {
                        inProgressCount++;
                        distribution["In Progress"]++;
                    }

                    // Mask unpublished Draft component scores, totals, and faculty notes from students
                    allCourseGrades.Add(new CourseGradeItemViewModel
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        Credits = course.Credits,
                        InstructorName = course.Faculty?.FacultyName ?? "Assigned Faculty",
                        Department = course.Faculty?.Department ?? "General Studies",
                        AttendanceScore = isGraded ? enrollment.AttendanceScore : null,
                        MidtermScore = isGraded ? enrollment.MidtermScore : null,
                        AssignmentScore = isGraded ? enrollment.AssignmentScore : null,
                        FinalScore = isGraded ? enrollment.FinalScore : null,
                        TotalScore = isGraded ? enrollment.TotalScore : null,
                        GradePoint4Scale = gradePoint,
                        LetterGrade = isGraded ? letterGrade : "N/A",
                        Status = isGraded ? "Submitted" : "In Progress",
                        Note = isGraded ? enrollment.Note : null,
                        IsGraded = isGraded,
                        IsPassed = isPassed
                    });
                }
            }

            // Normalize filter values without mutating overall KPI metrics
            string normalizedStatus = string.IsNullOrWhiteSpace(statusFilter) ? "All" : statusFilter.Trim();
            if (!string.Equals(normalizedStatus, "Submitted", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(normalizedStatus, "In Progress", StringComparison.OrdinalIgnoreCase))
            {
                normalizedStatus = "All";
            }
            else if (string.Equals(normalizedStatus, "Submitted", StringComparison.OrdinalIgnoreCase))
            {
                normalizedStatus = "Submitted";
            }
            else
            {
                normalizedStatus = "In Progress";
            }

            string? trimmedSearch = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();

            var filteredGrades = allCourseGrades
                .Where(g => normalizedStatus == "All"
                    || (normalizedStatus == "Submitted" && g.IsGraded)
                    || (normalizedStatus == "In Progress" && !g.IsGraded))
                .Where(g => string.IsNullOrWhiteSpace(trimmedSearch)
                    || g.CourseCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || g.CourseName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || g.InstructorName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var semesterHistory = student.GpaHistories != null && student.GpaHistories.Any()
                ? student.GpaHistories
                    .OrderBy(h => h.Semester)
                    .Select(h => new SemesterGpaItemViewModel
                    {
                        Semester = h.Semester,
                        Gpa = Math.Round(h.Gpa, 2)
                    })
                    .ToList()
                : new List<SemesterGpaItemViewModel>();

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

            double passRate = gradedCount > 0
                ? Math.Round((double)passedCount / gradedCount * 100.0, 1)
                : 0.0;

            double? averageScore = scoredCount > 0
                ? Math.Round(totalScoreSum / scoredCount, 1)
                : null;

            return new StudentGradesViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                Email = student.Email,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AvatarUrl = DefaultAvatarUrl,
                EnrollmentDate = student.EnrollmentDate,
                AcademicStanding = GradingHelper.GetAcademicStanding(student.Gpa, gradedCount),
                CumulativeGpa = Math.Round(student.Gpa, 2, MidpointRounding.AwayFromZero),
                MaxGpa = 4.0,
                TotalEarnedCredits = totalEarnedCredits,
                TotalGradedCredits = totalGradedCredits,
                TotalGradedQualityPoints = Math.Round(totalGradedQualityPoints, 4, MidpointRounding.AwayFromZero),
                TotalAttemptedCredits = totalAttemptedCredits,
                RequiredCredits = 135,
                GradedCoursesCount = gradedCount,
                InProgressCoursesCount = inProgressCount,
                PassRatePercentage = passRate,
                AverageTotalScore = averageScore,
                EnrolledCoursesCount = allCourseGrades.Count,
                GeneratedAtUtc = DateTime.UtcNow,
                CourseGrades = filteredGrades,
                SemesterHistory = semesterHistory,
                GradeDistribution = distribution,
                Notifications = notifications,
                SearchQuery = trimmedSearch,
                StatusFilter = normalizedStatus
            };
        }

        public async Task<(byte[] Content, string FileName)> ExportGradesCsvAsync(string userEmail)
        {
            var data = await GetStudentGradesAsync(userEmail, statusFilter: "All", searchQuery: null);

            var builder = new CsvDocumentBuilder()
                .AddTitle("SIMS Official Academic Transcript Export")
                .AddMetadata("Student Name", data.FullName)
                .AddMetadata("Student Code", data.StudentCode)
                .AddMetadata("Email", data.Email)
                .AddMetadata("Program", data.MajorProgram)
                .AddMetadata("Cumulative GPA", $"{data.CumulativeGpa.ToString("0.00", CultureInfo.InvariantCulture)} / {data.MaxGpa.ToString("0.00", CultureInfo.InvariantCulture)}")
                .AddMetadata("Academic Standing", data.AcademicStanding)
                .AddMetadata("Earned Credits", $"{data.TotalEarnedCredits} / {data.RequiredCredits}")
                .AddMetadata("Generated (UTC)", $"{data.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss} UTC")
                .AddBlankLine()
                .WithHeaders(
                    "Course Code", "Course Name", "Credits", "Instructor", "Department",
                    "Attendance (/10)", "Midterm (/30)", "Assignment (/20)", "Final (/40)",
                    "Total (/100)", "4.0 Scale", "Letter Grade", "Status", "Faculty Note");

            foreach (var c in data.CourseGrades)
            {
                builder.AddRow(
                    c.CourseCode,
                    c.CourseName,
                    c.Credits.ToString(CultureInfo.InvariantCulture),
                    c.InstructorName,
                    c.Department,
                    c.AttendanceScore.HasValue ? c.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.MidtermScore.HasValue ? c.MidtermScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.AssignmentScore.HasValue ? c.AssignmentScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.FinalScore.HasValue ? c.FinalScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.TotalScore.HasValue ? c.TotalScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.GradePoint4Scale.HasValue ? c.GradePoint4Scale.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.LetterGrade,
                    c.Status,
                    c.Note ?? string.Empty);
            }

            var safeCode = CsvExportHelper.SanitizeFileNameSegment(data.StudentCode, "Student");
            var fileName = $"SIMS_Transcript_{safeCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (builder.BuildBytes(), fileName);
        }

        public async Task<StudentScheduleViewModel> GetStudentScheduleAsync(string userEmail)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var student = await BuildStudentLookupQuery(userEmail, asNoTracking: true)
                .AsSplitQuery()
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .FirstOrDefaultAsync();

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var now = DateTime.Now;
            var today = now.DayOfWeek;
            var colorVariants = new[] { "orange", "coral", "amber", "emerald", "sky" };
            int colorIndex = 0;

            var sessions = new List<ScheduleSessionItemViewModel>();
            var unscheduled = new List<UnscheduledCourseItemViewModel>();
            var sessionsByDay = new Dictionary<DayOfWeek, List<ScheduleSessionItemViewModel>>();
            foreach (var day in ScheduleParser.AcademicDays)
            {
                sessionsByDay[day] = new List<ScheduleSessionItemViewModel>();
            }

            int enrolledCount = 0;

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    enrolledCount++;

                    // Exclude already-completed (Submitted) courses from the active weekly timetable and .ics export
                    if (string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var variant = colorVariants[colorIndex % colorVariants.Length];
                    colorIndex++;

                    var instructorName = course.Faculty?.FacultyName ?? "Assigned Faculty";
                    var instructorEmail = course.Faculty?.Email ?? string.Empty;
                    var department = course.Faculty?.Department ?? "General Studies";
                    var room = string.IsNullOrWhiteSpace(course.Room) ? "TBA" : course.Room;
                    var status = string.IsNullOrWhiteSpace(enrollment.Status) ? "In Progress" : enrollment.Status;
                    var rawSchedule = string.IsNullOrWhiteSpace(course.ScheduleTime) ? "TBA" : course.ScheduleTime;

                    var parsed = ScheduleParser.Parse(course.ScheduleTime);
                    if (parsed.IsParsed && parsed.Slots.Any())
                    {
                        foreach (var slot in parsed.Slots)
                        {
                            var item = new ScheduleSessionItemViewModel
                            {
                                EnrollmentId = enrollment.EnrollmentId,
                                CourseId = course.CourseId,
                                CourseCode = course.CourseCode,
                                CourseName = course.CourseName,
                                Credits = course.Credits,
                                InstructorName = instructorName,
                                InstructorEmail = instructorEmail,
                                Department = department,
                                Room = room,
                                DayOfWeek = slot.DayOfWeek,
                                DayShortName = slot.DayShortName,
                                DayFullName = slot.DayFullName,
                                StartTime = slot.StartTime,
                                EndTime = slot.EndTime,
                                TimeRange = slot.TimeRange,
                                DurationHours = slot.DurationHours,
                                RawScheduleTime = rawSchedule,
                                Status = status,
                                ColorVariant = variant,
                                IsToday = slot.DayOfWeek == today,
                                HasConflict = false
                            };

                            sessions.Add(item);
                            if (sessionsByDay.TryGetValue(slot.DayOfWeek, out var dayList))
                            {
                                dayList.Add(item);
                            }
                        }
                    }
                    else
                    {
                        unscheduled.Add(new UnscheduledCourseItemViewModel
                        {
                            EnrollmentId = enrollment.EnrollmentId,
                            CourseId = course.CourseId,
                            CourseCode = course.CourseCode,
                            CourseName = course.CourseName,
                            Credits = course.Credits,
                            InstructorName = instructorName,
                            InstructorEmail = instructorEmail,
                            Department = department,
                            Room = room,
                            RawScheduleTime = rawSchedule,
                            Status = status,
                            ColorVariant = variant
                        });
                    }
                }
            }

            // Sort sessions chronologically per day and detect overlapping conflicts
            var conflictMessages = new List<string>();
            foreach (var day in ScheduleParser.AcademicDays)
            {
                var ordered = sessionsByDay[day]
                    .OrderBy(s => s.StartTime)
                    .ThenBy(s => s.EndTime)
                    .ThenBy(s => s.CourseCode)
                    .ToList();

                sessionsByDay[day] = ordered;

                for (int i = 0; i < ordered.Count; i++)
                {
                    for (int j = i + 1; j < ordered.Count; j++)
                    {
                        var first = ordered[i];
                        var second = ordered[j];

                        if (first.StartTime < second.EndTime && second.StartTime < first.EndTime)
                        {
                            first.HasConflict = true;
                            second.HasConflict = true;
                            conflictMessages.Add($"{ScheduleParser.GetDayFullName(day)}: {first.CourseCode} ({first.TimeRange}) overlaps with {second.CourseCode} ({second.TimeRange}).");
                        }
                    }
                }
            }

            var orderedAllSessions = sessions
                .OrderBy(s => Array.IndexOf(ScheduleParser.AcademicDays, s.DayOfWeek))
                .ThenBy(s => s.StartTime)
                .ThenBy(s => s.CourseCode)
                .ToList();

            // Determine Next Upcoming Class dynamically based on local DayOfWeek and TimeOfDay
            ScheduleSessionItemViewModel? nextUpcoming = null;
            if (orderedAllSessions.Any())
            {
                nextUpcoming = orderedAllSessions
                    .Select(s =>
                    {
                        int daysAhead = ((int)s.DayOfWeek - (int)today + 7) % 7;
                        if (daysAhead == 0 && s.EndTime <= now.TimeOfDay)
                        {
                            daysAhead = 7;
                        }
                        return new { Session = s, DaysAhead = daysAhead };
                    })
                    .OrderBy(x => x.DaysAhead)
                    .ThenBy(x => x.Session.StartTime)
                    .Select(x => x.Session)
                    .FirstOrDefault();
            }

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

            return new StudentScheduleViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AcademicYear = $"Academic Year {currentYear} - {currentYear + 1}",
                AvatarUrl = DefaultAvatarUrl,
                EnrolledCoursesCount = enrolledCount,
                TodayClassesCount = orderedAllSessions.Count(s => s.IsToday),
                TotalWeeklySessions = orderedAllSessions.Count,
                TotalWeeklyHours = Math.Round(orderedAllSessions.Sum(s => s.DurationHours), 1),
                CurrentDayOfWeek = today,
                CurrentDayName = today.ToString(),
                HasScheduleConflicts = conflictMessages.Any(),
                ConflictMessages = conflictMessages,
                NextUpcomingClass = nextUpcoming,
                Sessions = orderedAllSessions,
                SessionsByDay = sessionsByDay,
                UnscheduledCourses = unscheduled,
                Notifications = notifications
            };
        }

        public async Task<(byte[] Content, string FileName)> ExportScheduleIcsAsync(string userEmail)
        {
            var schedule = await GetStudentScheduleAsync(userEmail);
            var safeCode = CsvExportHelper.SanitizeFileNameSegment(schedule.StudentCode, "Student");
            var dtStamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            var todayDate = DateTime.Today;

            var sb = new StringBuilder();
            sb.Append("BEGIN:VCALENDAR\r\n");
            sb.Append("VERSION:2.0\r\n");
            sb.Append("PRODID:-//SIMS//Student Class Schedule//EN\r\n");
            sb.Append("CALSCALE:GREGORIAN\r\n");
            sb.Append("METHOD:PUBLISH\r\n");
            sb.Append($"X-WR-CALNAME:{EscapeIcsText($"SIMS Class Schedule ({safeCode})")}\r\n");

            // Group sessions by course + time window so multi-day courses emit a single clean weekly RRULE event
            var groupedEvents = schedule.Sessions
                .GroupBy(s => new { s.CourseId, s.StartTime, s.EndTime })
                .ToList();

            foreach (var group in groupedEvents)
            {
                var first = group.First();
                var days = group
                    .Select(g => g.DayOfWeek)
                    .Distinct()
                    .OrderBy(d => Array.IndexOf(ScheduleParser.AcademicDays, d))
                    .ToList();

                var byDayList = string.Join(",", days.Select(ScheduleParser.GetIcsByDayCode));

                // Find the nearest upcoming occurrence date matching one of the course's days
                int minOffset = days
                    .Select(d => ((int)d - (int)todayDate.DayOfWeek + 7) % 7)
                    .Min();
                var firstDate = todayDate.AddDays(minOffset);
                var dtStart = firstDate.Add(first.StartTime).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
                var dtEnd = firstDate.Add(first.EndTime).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

                const int semesterWeeks = 15;
                int occurrenceCount = semesterWeeks * days.Count;

                var summary = $"{first.CourseCode} - {first.CourseName}";
                var descriptionLines = new List<string>
                {
                    $"Instructor: {EscapeIcsText(first.InstructorName)}",
                    $"Department: {EscapeIcsText(first.Department)}",
                    $"Credits: {first.Credits}",
                    $"Schedule: {EscapeIcsText(first.RawScheduleTime)}"
                };
                if (!string.IsNullOrWhiteSpace(first.InstructorEmail))
                {
                    descriptionLines.Add($"Email: {EscapeIcsText(first.InstructorEmail)}");
                }
                var escapedDescription = string.Join("\\n", descriptionLines);

                sb.Append("BEGIN:VEVENT\r\n");
                sb.Append($"UID:{first.CourseId:N}-{first.StartTime:hhmm}-{first.EndTime:hhmm}@sims.edu\r\n");
                sb.Append($"DTSTAMP:{dtStamp}\r\n");
                sb.Append($"DTSTART:{dtStart}\r\n");
                sb.Append($"DTEND:{dtEnd}\r\n");
                sb.Append($"RRULE:FREQ=WEEKLY;BYDAY={byDayList};COUNT={occurrenceCount}\r\n");
                sb.Append($"SUMMARY:{EscapeIcsText(summary)}\r\n");
                sb.Append($"LOCATION:{EscapeIcsText(first.Room)}\r\n");
                sb.Append($"DESCRIPTION:{escapedDescription}\r\n");
                sb.Append("STATUS:CONFIRMED\r\n");
                sb.Append("END:VEVENT\r\n");
            }

            sb.Append("END:VCALENDAR\r\n");

            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(sb.ToString());
            return (bytes, $"SIMS_Schedule_{safeCode}.ics");
        }

    }
}
