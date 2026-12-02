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
    public class SqlStudentService : IStudentService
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
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.GpaHistories)
                .Include(s => s.Notifications)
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

            var enrollment = new Enrollment
            {
                EnrollmentId = Guid.NewGuid(),
                StudentId = student.Id,
                CourseId = course.CourseId,
                Status = "In Progress",
                LetterGrade = "N/A"
            };

            var notification = new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Enrollment",
                Title = "Course Enrolled",
                Message = $"You have successfully enrolled in {course.CourseCode} - {course.CourseName} ({course.Credits} Credits).",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            };

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            var auditLog = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Student Course Enrollment",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Course: {course.CourseCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            };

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

            var enrollment = await _context.Enrollments
                .Include(e => e.Course)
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

            var courseCode = enrollment.Course?.CourseCode ?? "Course";
            var courseName = enrollment.Course?.CourseName ?? string.Empty;

            _context.Enrollments.Remove(enrollment);

            _context.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Enrollment",
                Title = "Course Dropped",
                Message = $"You have dropped {courseCode} - {courseName} from your active schedule.",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Student Course Drop",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Course: {courseCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Warning"
            });

            await _context.SaveChangesAsync();
            return (true, $"Successfully dropped {courseCode} — {courseName}.");
        }

        public async Task<StudentGradesViewModel> GetStudentGradesAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.GpaHistories)
                .Include(s => s.Notifications)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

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
            double totalScoreSum = 0;
            int scoredCount = 0;

            if (student.Enrollments != null && student.Enrollments.Any())
            {
                foreach (var enrollment in student.Enrollments.OrderBy(e => e.Course != null ? e.Course.CourseCode : string.Empty))
                {
                    var course = enrollment.Course;
                    if (course == null) continue;

                    bool isGraded = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                        || enrollment.TotalScore.HasValue;

                    string letterGrade = !string.IsNullOrWhiteSpace(enrollment.LetterGrade) && !string.Equals(enrollment.LetterGrade, "N/A", StringComparison.OrdinalIgnoreCase)
                        ? enrollment.LetterGrade.Trim().ToUpperInvariant()
                        : (enrollment.TotalScore.HasValue ? DeriveLetterGrade(enrollment.TotalScore.Value) : "N/A");

                    double? gradePoint = isGraded
                        ? ComputeGradePoint4Scale(letterGrade, enrollment.TotalScore)
                        : null;

                    bool isPassed = isGraded && gradePoint.HasValue && gradePoint.Value >= 1.0;

                    totalAttemptedCredits += course.Credits;

                    if (isGraded)
                    {
                        gradedCount++;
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

                        var tier = GetGradeTier(letterGrade, enrollment.TotalScore);
                        distribution[tier]++;
                    }
                    else
                    {
                        inProgressCount++;
                        distribution["In Progress"]++;
                    }

                    allCourseGrades.Add(new CourseGradeItemViewModel
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        CourseId = course.CourseId,
                        CourseCode = course.CourseCode,
                        CourseName = course.CourseName,
                        Credits = course.Credits,
                        InstructorName = course.Faculty?.FacultyName ?? "Assigned Faculty",
                        Department = course.Faculty?.Department ?? "General Studies",
                        AttendanceScore = enrollment.AttendanceScore,
                        MidtermScore = enrollment.MidtermScore,
                        AssignmentScore = enrollment.AssignmentScore,
                        FinalScore = enrollment.FinalScore,
                        TotalScore = enrollment.TotalScore,
                        GradePoint4Scale = gradePoint,
                        LetterGrade = isGraded ? letterGrade : "N/A",
                        Status = string.IsNullOrWhiteSpace(enrollment.Status) ? "In Progress" : enrollment.Status,
                        Note = enrollment.Note,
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
                AcademicStanding = GetAcademicStanding(student.Gpa),
                CumulativeGpa = Math.Round(student.Gpa, 2),
                MaxGpa = 4.0,
                TotalEarnedCredits = totalEarnedCredits,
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

            var sb = new StringBuilder();
            sb.AppendLine("SIMS Official Academic Transcript Export");
            sb.AppendLine($"Student Name,{EscapeCsvField(data.FullName)}");
            sb.AppendLine($"Student Code,{EscapeCsvField(data.StudentCode)}");
            sb.AppendLine($"Email,{EscapeCsvField(data.Email)}");
            sb.AppendLine($"Program,{EscapeCsvField(data.MajorProgram)}");
            sb.AppendLine($"Cumulative GPA,{data.CumulativeGpa.ToString("0.00", CultureInfo.InvariantCulture)} / {data.MaxGpa.ToString("0.00", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Academic Standing,{EscapeCsvField(data.AcademicStanding)}");
            sb.AppendLine($"Earned Credits,{data.TotalEarnedCredits} / {data.RequiredCredits}");
            sb.AppendLine($"Generated (UTC),{data.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss} UTC");
            sb.AppendLine();

            sb.AppendLine("Course Code,Course Name,Credits,Instructor,Department,Attendance (/10),Midterm (/30),Assignment (/20),Final (/40),Total (/100),4.0 Scale,Letter Grade,Status,Faculty Note");

            foreach (var c in data.CourseGrades)
            {
                sb.AppendLine(string.Join(",",
                    EscapeCsvField(c.CourseCode),
                    EscapeCsvField(c.CourseName),
                    c.Credits.ToString(CultureInfo.InvariantCulture),
                    EscapeCsvField(c.InstructorName),
                    EscapeCsvField(c.Department),
                    c.AttendanceScore.HasValue ? c.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.MidtermScore.HasValue ? c.MidtermScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.AssignmentScore.HasValue ? c.AssignmentScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.FinalScore.HasValue ? c.FinalScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.TotalScore.HasValue ? c.TotalScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.GradePoint4Scale.HasValue ? c.GradePoint4Scale.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    EscapeCsvField(c.LetterGrade),
                    EscapeCsvField(c.Status),
                    EscapeCsvField(c.Note ?? string.Empty)
                ));
            }

            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            var safeCode = string.IsNullOrWhiteSpace(data.StudentCode) ? "Student" : data.StudentCode.Trim();
            var fileName = $"SIMS_Transcript_{safeCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (encoding.GetBytes(sb.ToString()), fileName);
        }

        public async Task<StudentScheduleViewModel> GetStudentScheduleAsync(string userEmail)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.Notifications)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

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
            var safeCode = string.IsNullOrWhiteSpace(schedule.StudentCode) ? "Student" : schedule.StudentCode.Trim();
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

                var summary = $"{first.CourseCode} - {first.CourseName}";
                var description = $"Instructor: {first.InstructorName}\\nDepartment: {first.Department}\\nCredits: {first.Credits}\\nSchedule: {first.RawScheduleTime}";
                if (!string.IsNullOrWhiteSpace(first.InstructorEmail))
                {
                    description += $"\\nEmail: {first.InstructorEmail}";
                }

                sb.Append("BEGIN:VEVENT\r\n");
                sb.Append($"UID:{first.CourseId:N}-{first.StartTime:hhmm}@sims.edu\r\n");
                sb.Append($"DTSTAMP:{dtStamp}\r\n");
                sb.Append($"DTSTART:{dtStart}\r\n");
                sb.Append($"DTEND:{dtEnd}\r\n");
                sb.Append($"RRULE:FREQ=WEEKLY;BYDAY={byDayList};COUNT=30\r\n");
                sb.Append($"SUMMARY:{EscapeIcsText(summary)}\r\n");
                sb.Append($"LOCATION:{EscapeIcsText(first.Room)}\r\n");
                sb.Append($"DESCRIPTION:{EscapeIcsTextPreserveNewlines(description)}\r\n");
                sb.Append("STATUS:CONFIRMED\r\n");
                sb.Append("END:VEVENT\r\n");
            }

            sb.Append("END:VCALENDAR\r\n");

            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(sb.ToString());
            return (bytes, $"SIMS_Schedule_{safeCode}.ics");
        }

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

            const int plannedSessionsPerCourse = 20;
            const int maxAllowedAbsencesPerCourse = 4; // 20% of 20 sessions
            const double minRequiredRate = 80.0;

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.Notifications)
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

                    double cRate = cTotal > 0
                        ? Math.Round((double)(cPresent + cLate + cExcused) / cTotal * 100.0, 1)
                        : 0.0;

                    int remainingAbsences = Math.Max(0, maxAllowedAbsencesPerCourse - cAbsent);

                    string eligibility;
                    if (cTotal == 0)
                    {
                        eligibility = "Pending";
                    }
                    else if (cRate < minRequiredRate || cAbsent > maxAllowedAbsencesPerCourse)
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
                        PlannedCourseSessions = plannedSessionsPerCourse,
                        PresentCount = cPresent,
                        LateCount = cLate,
                        AbsentCount = cAbsent,
                        ExcusedCount = cExcused,
                        AttendanceRate = cRate,
                        AttendanceScore = enrollment.AttendanceScore,
                        MaxAllowedAbsences = maxAllowedAbsencesPerCourse,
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
            double overallRate = totalRecorded > 0
                ? Math.Round((double)(totalPresent + totalLate + totalExcused) / totalRecorded * 100.0, 1)
                : 0.0;

            string standing;
            if (totalRecorded == 0)
                standing = "Pending";
            else if (overallRate >= 90.0)
                standing = "Excellent (≥ 90%)";
            else if (overallRate >= minRequiredRate)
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
                MinimumRequiredRate = minRequiredRate,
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
            sb.AppendLine($"Student Name,{EscapeCsvField(data.FullName)}");
            sb.AppendLine($"Student Code,{EscapeCsvField(data.StudentCode)}");
            sb.AppendLine($"Program,{EscapeCsvField(data.MajorProgram)}");
            sb.AppendLine($"Overall Attendance Rate,{data.OverallAttendanceRate.ToString("0.0", CultureInfo.InvariantCulture)}%");
            sb.AppendLine($"Attendance Standing,{EscapeCsvField(data.AttendanceStanding)}");
            sb.AppendLine($"Policy,Present + Late + Excused count toward the 80% minimum exam eligibility requirement.");
            sb.AppendLine($"Generated (UTC),{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            sb.AppendLine();

            sb.AppendLine("Course Attendance Summary");
            sb.AppendLine("Course Code,Course Name,Instructor,Recorded Sessions,Present,Late,Excused,Absent,Attendance Rate (%),Attendance Score (/10),Remaining Allowed Absences,Eligibility Status");
            foreach (var c in data.CourseSummaries)
            {
                sb.AppendLine(string.Join(",",
                    EscapeCsvField(c.CourseCode),
                    EscapeCsvField(c.CourseName),
                    EscapeCsvField(c.InstructorName),
                    c.TotalRecordedSessions.ToString(CultureInfo.InvariantCulture),
                    c.PresentCount.ToString(CultureInfo.InvariantCulture),
                    c.LateCount.ToString(CultureInfo.InvariantCulture),
                    c.ExcusedCount.ToString(CultureInfo.InvariantCulture),
                    c.AbsentCount.ToString(CultureInfo.InvariantCulture),
                    c.AttendanceRate.ToString("0.0", CultureInfo.InvariantCulture),
                    c.AttendanceScore.HasValue ? c.AttendanceScore.Value.ToString("0.0", CultureInfo.InvariantCulture) : "",
                    c.RemainingAllowedAbsences.ToString(CultureInfo.InvariantCulture),
                    EscapeCsvField(c.EligibilityStatus)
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
                    EscapeCsvField(log.TimeSlot),
                    EscapeCsvField(log.CourseCode),
                    EscapeCsvField(log.CourseName),
                    EscapeCsvField(log.Room),
                    EscapeCsvField(log.Status),
                    EscapeCsvField(log.InstructorName),
                    EscapeCsvField(log.InstructorNote ?? string.Empty)
                ));
            }

            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            var fileName = $"SIMS_Attendance_{safeCode}_{DateTime.UtcNow:yyyyMMdd}.csv";
            return (encoding.GetBytes(sb.ToString()), fileName);
        }

        public async Task<StudentAccountSettingsViewModel> GetAccountSettingsAsync(string userEmail, string activeTab = "profile")
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.Enrollments)
                .Include(s => s.Notifications)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var studentEmailLower = student.Email.ToLower();
            var studentCodeLower = student.StudentCode.ToLower();
            var studentNameLower = student.FullName.ToLower();

            var auditLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a =>
                    a.PerformedBy.ToLower().Contains(studentCodeLower) ||
                    a.PerformedBy.ToLower().Contains(studentEmailLower) ||
                    a.PerformedBy.ToLower().Contains(studentNameLower) ||
                    a.TargetEntity.ToLower().Contains(studentCodeLower) ||
                    a.TargetEntity.ToLower().Contains(studentEmailLower))
                .OrderByDescending(a => a.Timestamp)
                .Take(20)
                .ToListAsync();

            var recentNotifications = student.Notifications?
                .OrderByDescending(n => n.Timestamp)
                .Take(30)
                .Select(n => new AccountNotificationItemViewModel
                {
                    Id = n.Id,
                    Title = n.Title,
                    Message = n.Message,
                    Category = string.IsNullOrWhiteSpace(n.Category) ? "General" : n.Category,
                    IsUnread = n.IsUnread,
                    Timestamp = n.Timestamp,
                    TimeAgo = CalculateTimeAgo(n.Timestamp)
                })
                .ToList() ?? new List<AccountNotificationItemViewModel>();

            var recentSecurityLogs = auditLogs
                .Select(a => new AccountActivityItemViewModel
                {
                    Id = a.Id,
                    Action = a.Action,
                    TargetEntity = a.TargetEntity,
                    Severity = string.IsNullOrWhiteSpace(a.Severity) ? "Info" : a.Severity,
                    Timestamp = a.Timestamp,
                    TimeAgo = CalculateTimeAgo(a.Timestamp)
                })
                .ToList();

            string normalizedTab = activeTab?.Trim().ToLowerInvariant() switch
            {
                "security" => "security",
                "notifications" => "notifications",
                "privacy" => "privacy",
                _ => "profile"
            };

            return new StudentAccountSettingsViewModel
            {
                StudentId = student.Id,
                StudentCode = student.StudentCode,
                FullName = student.FullName,
                Email = student.Email,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                EnrollmentDate = student.EnrollmentDate,
                Status = string.IsNullOrWhiteSpace(student.Status) ? "Active" : student.Status,
                CumulativeGpa = Math.Round(student.Gpa, 2),
                AvatarUrl = DefaultAvatarUrl,
                EnrolledCoursesCount = student.Enrollments?.Count ?? 0,
                UnreadNotificationsCount = recentNotifications.Count(n => n.IsUnread),
                ActiveTab = normalizedTab,
                ProfileInput = new UpdateProfileInputModel
                {
                    FullName = student.FullName,
                    Email = student.Email
                },
                RecentNotifications = recentNotifications,
                RecentSecurityLogs = recentSecurityLogs
            };
        }

        public async Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFullName)> UpdateStudentProfileAsync(
            string currentUserEmail,
            UpdateProfileInputModel input)
        {
            if (string.IsNullOrWhiteSpace(currentUserEmail))
            {
                return (false, "Unable to verify your session. Please sign in again.", null, null);
            }

            if (input == null)
            {
                return (false, "Invalid profile submission.", null, null);
            }

            var normalizedCurrent = currentUserEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalizedCurrent || s.StudentCode.ToLower() == normalizedCurrent);

            if (student == null)
            {
                return (false, "Student profile could not be found in the system.", null, null);
            }

            var trimmedName = input.FullName?.Trim() ?? string.Empty;
            var trimmedEmail = input.Email?.Trim() ?? string.Empty;
            var normalizedNewEmail = trimmedEmail.ToLower();

            if (trimmedName.Length < 2 || trimmedName.Length > 100)
            {
                return (false, "Full name must be between 2 and 100 characters.", null, null);
            }

            if (string.IsNullOrWhiteSpace(trimmedEmail) || trimmedEmail.Length > 100)
            {
                return (false, "Please provide a valid institutional email address.", null, null);
            }

            bool emailChanged = !string.Equals(student.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase);
            bool nameChanged = !string.Equals(student.FullName, trimmedName, StringComparison.Ordinal);

            if (!emailChanged && !nameChanged)
            {
                return (true, "No changes were detected in your profile information.", student.Email, student.FullName);
            }

            if (emailChanged)
            {
                bool existsInStudents = await _context.Students
                    .AsNoTracking()
                    .AnyAsync(s => s.Id != student.Id && s.Email.ToLower() == normalizedNewEmail);

                bool existsInFaculties = await _context.Faculties
                    .AsNoTracking()
                    .AnyAsync(f => f.Email.ToLower() == normalizedNewEmail);

                bool existsInAdmins = await _context.SystemAdmins
                    .AsNoTracking()
                    .AnyAsync(a => a.Email.ToLower() == normalizedNewEmail);

                if (existsInStudents || existsInFaculties || existsInAdmins)
                {
                    return (false, $"The email address '{trimmedEmail}' is already associated with another SIMS account.", null, null);
                }
            }

            // Strictly update only FullName and Email (prevent over-posting of GPA, Program, Code, Status)
            student.FullName = trimmedName;
            student.Email = trimmedEmail;

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Student Profile Updated",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Student: {student.StudentCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            _context.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Security",
                Title = "Profile Information Updated",
                Message = $"Your profile details ({student.FullName} • {student.Email}) were updated successfully.",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            return (true, "Your profile information has been updated and your session has been synchronized.", student.Email, student.FullName);
        }

        public async Task<(bool Success, string Message)> ChangeStudentPasswordAsync(string userEmail, ChangePasswordInputModel input)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return (false, "Unable to verify your session. Please sign in again.");
            }

            if (input == null || string.IsNullOrEmpty(input.CurrentPassword) || string.IsNullOrEmpty(input.NewPassword))
            {
                return (false, "All password fields are required.");
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student account could not be found.");
            }

            bool currentValid;
            try
            {
                currentValid = BCrypt.Net.BCrypt.Verify(input.CurrentPassword, student.PasswordHash);
            }
            catch
            {
                currentValid = false;
            }

            if (!currentValid)
            {
                return (false, "Your current password is incorrect.");
            }

            if (string.Equals(input.NewPassword, input.CurrentPassword, StringComparison.Ordinal))
            {
                return (false, "Your new password must be different from your current password.");
            }

            if (input.NewPassword.Length < 8 || !input.NewPassword.Any(char.IsLetter) || !input.NewPassword.Any(char.IsDigit))
            {
                return (false, "New password must be at least 8 characters and include at least one letter and one number.");
            }

            student.PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.NewPassword, 11);

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Password Changed",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Student: {student.StudentCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Warning"
            });

            _context.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Security",
                Title = "Password Changed Successfully",
                Message = "Your SIMS account password was changed. If you did not perform this action, contact System Administration immediately.",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            return (true, "Your password has been updated securely with BCrypt encryption.");
        }

        public async Task<int> MarkAllNotificationsReadAsync(string userEmail)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return 0;
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .Include(s => s.Notifications)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null || student.Notifications == null)
            {
                return 0;
            }

            var unread = student.Notifications.Where(n => n.IsUnread).ToList();
            if (!unread.Any())
            {
                return 0;
            }

            foreach (var note in unread)
            {
                note.IsUnread = false;
            }

            await _context.SaveChangesAsync();
            return unread.Count;
        }

        public async Task<(byte[] Content, string FileName)> ExportPersonalDataJsonAsync(string userEmail)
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
                .Include(s => s.GpaHistories)
                .Include(s => s.Notifications)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            // Strictly omit PasswordHash from exported payload
            var exportPayload = new
            {
                ExportedAtUtc = DateTime.UtcNow,
                System = "SIMS - Student Information Management System",
                Profile = new
                {
                    student.Id,
                    student.StudentCode,
                    student.FullName,
                    student.Email,
                    student.Program,
                    student.EnrollmentDate,
                    student.Status,
                    CumulativeGpa = Math.Round(student.Gpa, 2)
                },
                EnrolledCourses = student.Enrollments
                    .Where(e => e.Course != null)
                    .OrderBy(e => e.Course.CourseCode)
                    .Select(e => new
                    {
                        e.Course.CourseCode,
                        e.Course.CourseName,
                        e.Course.Credits,
                        Instructor = e.Course.Faculty?.FacultyName ?? "Assigned Faculty",
                        e.Course.ScheduleTime,
                        e.Course.Room,
                        e.Status,
                        Scores = new
                        {
                            e.AttendanceScore,
                            e.MidtermScore,
                            e.AssignmentScore,
                            e.FinalScore,
                            e.TotalScore,
                            e.LetterGrade
                        },
                        e.Note
                    })
                    .ToList(),
                SemesterGpaHistory = student.GpaHistories
                    .OrderBy(g => g.Semester)
                    .Select(g => new
                    {
                        g.Semester,
                        Gpa = Math.Round(g.Gpa, 2)
                    })
                    .ToList(),
                Notifications = student.Notifications
                    .OrderByDescending(n => n.Timestamp)
                    .Select(n => new
                    {
                        n.Title,
                        n.Message,
                        n.Category,
                        n.IsUnread,
                        n.Timestamp
                    })
                    .ToList()
            };

            var json = JsonSerializer.Serialize(exportPayload, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            var safeCode = string.IsNullOrWhiteSpace(student.StudentCode) ? "Student" : student.StudentCode.Trim();
            var fileName = $"SIMS_PersonalData_{safeCode}_{DateTime.UtcNow:yyyyMMdd}.json";
            return (Encoding.UTF8.GetBytes(json), fileName);
        }

        private static readonly HashSet<string> AllowedTicketCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Academic Advising",
            "Grade Inquiry",
            "Course Registration",
            "Attendance Appeal",
            "Technical Support"
        };

        private static readonly HashSet<string> AllowedTicketPriorities = new(StringComparer.OrdinalIgnoreCase)
        {
            "Normal",
            "High",
            "Urgent"
        };

        public async Task<StudentHelpViewModel> GetStudentHelpAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .Include(s => s.Notifications)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.SupportTickets)
                    .ThenInclude(t => t.TargetFaculty)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var currentInstructorIds = student.Enrollments
                .Where(e => e.Course?.FacultyId != null)
                .Select(e => e.Course!.FacultyId!.Value)
                .ToHashSet();

            var allFaculties = await _context.Faculties
                .AsNoTracking()
                .Include(f => f.AssignedCourses)
                .OrderBy(f => f.FacultyName)
                .ToListAsync();

            var advisors = allFaculties
                .Select(f => new FacultyAdvisorCardViewModel
                {
                    FacultyId = f.FacultyId,
                    FacultyName = f.FacultyName,
                    Email = f.Email,
                    Department = string.IsNullOrWhiteSpace(f.Department) ? "Academic Faculty" : f.Department,
                    CoursesTaught = f.AssignedCourses?
                        .OrderBy(c => c.CourseCode)
                        .Select(c => c.CourseCode)
                        .ToList() ?? new List<string>(),
                    IsCurrentInstructor = currentInstructorIds.Contains(f.FacultyId)
                })
                .OrderByDescending(a => a.IsCurrentInstructor)
                .ThenBy(a => a.FacultyName)
                .ToList();

            var allTickets = (student.SupportTickets ?? new List<SupportTicket>())
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new SupportTicketItemViewModel
                {
                    Id = t.Id,
                    TicketCode = t.TicketCode,
                    Category = t.Category,
                    Subject = t.Subject,
                    Message = t.Message,
                    Priority = t.Priority,
                    Status = t.Status,
                    TargetFacultyName = t.TargetFaculty?.FacultyName ?? "General Support",
                    TargetFacultyEmail = t.TargetFaculty?.Email,
                    PreferredMeetingDate = t.PreferredMeetingDate,
                    ResponseMessage = t.ResponseMessage,
                    CreatedAt = t.CreatedAt,
                    UpdatedAt = t.UpdatedAt,
                    CanClose = string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase)
                })
                .ToList();

            int openCount = allTickets.Count(t =>
                string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Status, "In Review", StringComparison.OrdinalIgnoreCase));
            int resolvedCount = allTickets.Count(t =>
                string.Equals(t.Status, "Resolved", StringComparison.OrdinalIgnoreCase));

            string normalizedStatus = "All";
            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                var cand = statusFilter.Trim();
                if (string.Equals(cand, "Open", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Open";
                else if (string.Equals(cand, "In Review", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "In Review";
                else if (string.Equals(cand, "Resolved", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Resolved";
                else if (string.Equals(cand, "Closed", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Closed";
            }

            string? trimmedSearch = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();

            var filteredTickets = allTickets
                .Where(t => normalizedStatus == "All" || string.Equals(t.Status, normalizedStatus, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(trimmedSearch)
                    || t.TicketCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.Subject.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.Category.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.TargetFacultyName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase))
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

            return new StudentHelpViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                Email = student.Email,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AvatarUrl = DefaultAvatarUrl,
                EnrolledCoursesCount = student.Enrollments?.Count ?? 0,
                OpenTicketsCount = openCount,
                ResolvedTicketsCount = resolvedCount,
                TotalTicketsCount = allTickets.Count,
                AdvisorsCount = advisors.Count,
                Advisors = advisors,
                Tickets = filteredTickets,
                Faqs = BuildSimsFaqs(),
                Notifications = notifications,
                StatusFilter = normalizedStatus,
                SearchQuery = trimmedSearch
            };
        }

        public async Task<(bool Success, string Message)> CreateSupportTicketAsync(string userEmail, CreateSupportTicketInputModel input)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return (false, "Unable to verify your session. Please sign in again.");
            }

            if (input == null)
            {
                return (false, "Invalid request submission.");
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found in the system.");
            }

            var category = input.Category?.Trim() ?? string.Empty;
            var priority = input.Priority?.Trim() ?? string.Empty;
            var subject = input.Subject?.Trim() ?? string.Empty;
            var message = input.Message?.Trim() ?? string.Empty;

            if (!AllowedTicketCategories.Contains(category))
            {
                return (false, "Please select a valid request category.");
            }

            if (!AllowedTicketPriorities.Contains(priority))
            {
                return (false, "Please select a valid priority level.");
            }

            if (subject.Length < 5 || subject.Length > 150)
            {
                return (false, "Subject must be between 5 and 150 characters.");
            }

            if (message.Length < 10 || message.Length > 1500)
            {
                return (false, "Message must be between 10 and 1500 characters.");
            }

            // Normalize to canonical casing
            category = AllowedTicketCategories.First(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
            priority = AllowedTicketPriorities.First(p => string.Equals(p, priority, StringComparison.OrdinalIgnoreCase));

            if (input.TargetFacultyId.HasValue)
            {
                bool facultyExists = await _context.Faculties
                    .AsNoTracking()
                    .AnyAsync(f => f.FacultyId == input.TargetFacultyId.Value);

                if (!facultyExists)
                {
                    return (false, "The selected faculty advisor could not be found.");
                }
            }

            var year = DateTime.UtcNow.Year;
            var randomSuffix = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
            var ticketCode = $"ADV-{year}-{randomSuffix}";

            DateTime? preferredMeetingUtc = input.PreferredMeetingDate.HasValue
                ? DateTime.SpecifyKind(input.PreferredMeetingDate.Value, DateTimeKind.Utc)
                : null;

            var ticket = new SupportTicket
            {
                Id = Guid.NewGuid(),
                TicketCode = ticketCode,
                StudentId = student.Id,
                TargetFacultyId = input.TargetFacultyId,
                Category = category,
                Subject = subject,
                Message = message,
                Priority = priority,
                Status = "Open",
                PreferredMeetingDate = preferredMeetingUtc,
                CreatedAt = DateTime.UtcNow
            };

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.SupportTickets.Add(ticket);

            _context.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Notice",
                Title = "Advising Request Submitted",
                Message = $"Your request {ticketCode} ({category}) has been received and queued for review.",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Support Ticket Created",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Ticket: {ticketCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();
            return (true, $"Your request {ticketCode} has been submitted successfully.");
        }

        public async Task<(bool Success, string Message)> CloseSupportTicketAsync(string userEmail, Guid ticketId)
        {
            if (string.IsNullOrWhiteSpace(userEmail) || ticketId == Guid.Empty)
            {
                return (false, "Invalid request parameters.");
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found.");
            }

            // IDOR protection: scope strictly by StudentId
            var ticket = await _context.SupportTickets
                .FirstOrDefaultAsync(t => t.Id == ticketId && t.StudentId == student.Id);

            if (ticket == null)
            {
                return (false, "Support ticket was not found or you do not have permission to modify it.");
            }

            if (!string.Equals(ticket.Status, "Open", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Ticket {ticket.TicketCode} cannot be closed because its current status is '{ticket.Status}'.");
            }

            ticket.Status = "Closed";
            ticket.UpdatedAt = DateTime.UtcNow;

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Support Ticket Closed",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Ticket: {ticket.TicketCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();
            return (true, $"Request {ticket.TicketCode} has been withdrawn and closed.");
        }

        private static List<FaqItemViewModel> BuildSimsFaqs() => new()
        {
            new FaqItemViewModel
            {
                Id = "faq-grading-formula",
                Category = "Grades & GPA",
                Question = "How is my final course score and 4.0 GPA calculated in SIMS?",
                Answer = "SIMS uses the standard 10-30-20-40 weighted formula: Attendance (10%), Midterm Exam (30%), Course Assignments (20%), and Final Exam (40%) totaling 100 points. Letter grades map to the 4.0 scale as A+/A (4.0), A- (3.7), B+ (3.3), B (3.0), C+ (2.3), C (2.0), D (1.0), and F (0.0)."
            },
            new FaqItemViewModel
            {
                Id = "faq-transcript-pdf",
                Category = "Grades & GPA",
                Question = "How do I download or print my Official Academic Transcript (.PDF)?",
                Answer = "Navigate to Grades & Transcript and click 'Official Transcript (PDF)'. Use the Print / Save as PDF button on the A4 print-optimized view to save a clean PDF copy, or click 'Export CSV' for a spreadsheet breakdown."
            },
            new FaqItemViewModel
            {
                Id = "faq-credit-limit",
                Category = "Courses",
                Question = "What is the maximum credit limit per term and can I drop a graded course?",
                Answer = "Students may enroll in up to 24 credits per academic term subject to class seat capacity (40 seats). Courses with status 'In Progress' can be dropped directly from My Courses, while courses whose grades have been finalized ('Submitted') are locked and cannot be dropped."
            },
            new FaqItemViewModel
            {
                Id = "faq-ics-sync",
                Category = "Courses",
                Question = "Can I sync my SIMS Class Schedule with Google Calendar, Outlook, or Apple Calendar?",
                Answer = "Yes! Open Class Schedule and click 'Export Calendar (.ICS)'. Import the downloaded RFC 5545 .ics file into Google Calendar, Outlook, or Apple Calendar to add all your weekly recurring lectures and rooms automatically."
            },
            new FaqItemViewModel
            {
                Id = "faq-attendance-policy",
                Category = "Attendance",
                Question = "What is the minimum attendance requirement for final exam eligibility?",
                Answer = "Students must maintain at least 80% attendance in each course (maximum 4 unexcused absences out of 20 planned sessions). Present, Late, and approved Excused sessions count toward your standing. If you need an excused absence, submit an 'Attendance Appeal' ticket above."
            },
            new FaqItemViewModel
            {
                Id = "faq-account-security",
                Category = "Account",
                Question = "How do I update my institutional email, change my password, or export my data?",
                Answer = "Go to Account Settings to update your display name or email (your session cookie refreshes automatically), change your password (hashed with BCrypt work-factor 11), or download a complete JSON archive of your academic record with password hashes excluded."
            }
        };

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

        private static string DeriveLetterGrade(double totalScore)
        {
            if (totalScore >= 90) return "A+";
            if (totalScore >= 85) return "A-";
            if (totalScore >= 80) return "B+";
            if (totalScore >= 75) return "B";
            if (totalScore >= 70) return "C+";
            if (totalScore >= 65) return "C";
            if (totalScore >= 50) return "D";
            return "F";
        }

        private static double ComputeGradePoint4Scale(string letterGrade, double? totalScore)
        {
            return letterGrade.Trim().ToUpperInvariant() switch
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
                _ => totalScore.HasValue ? ComputeGradePoint4Scale(DeriveLetterGrade(totalScore.Value), null) : 0.0
            };
        }

        private static string GetGradeTier(string letterGrade, double? totalScore)
        {
            var resolved = !string.IsNullOrWhiteSpace(letterGrade) && letterGrade != "N/A"
                ? letterGrade.Trim().ToUpperInvariant()
                : (totalScore.HasValue ? DeriveLetterGrade(totalScore.Value) : "F");

            if (resolved.StartsWith("A")) return "A";
            if (resolved.StartsWith("B")) return "B";
            if (resolved.StartsWith("C")) return "C";
            if (resolved.StartsWith("D")) return "D";
            return "F";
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
