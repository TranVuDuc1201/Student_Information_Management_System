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
                            : GradingHelper.GetLetterGrade(totalScore.Value))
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
                vm.ClassAverageGpa = Math.Round(
                    gradedRows.Average(r =>
                        GradingHelper.ComputeGradePoint4Scale(r.LetterGrade, r.TotalScore)),
                    2);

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
            bool isDraft = string.Equals(input.SubmitAction?.Trim(), "draft", StringComparison.OrdinalIgnoreCase);
            int updatedCount = 0;
            int skippedLockedCount = 0;

            foreach (var entry in input.Grades)
            {
                if (!enrollmentMap.TryGetValue(entry.EnrollmentId, out var enrollment))
                {
                    continue; // Ignore any foreign enrollmentId (IDOR protection)
                }

                bool isAlreadySubmitted = string.Equals(enrollment.Status, "Submitted", StringComparison.OrdinalIgnoreCase);
                if (isAlreadySubmitted && !input.AllowOverwriteSubmitted)
                {
                    // Lock already-Submitted rows against accidental overwrite
                    skippedLockedCount++;
                    continue;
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

                if (isDraft)
                {
                    enrollment.AttendanceScore = entry.AttendanceScore.HasValue
                        ? Math.Round(entry.AttendanceScore.Value, 2, MidpointRounding.AwayFromZero)
                        : null;
                    enrollment.MidtermScore = entry.MidtermScore.HasValue
                        ? Math.Round(entry.MidtermScore.Value, 2, MidpointRounding.AwayFromZero)
                        : null;
                    enrollment.AssignmentScore = entry.AssignmentScore.HasValue
                        ? Math.Round(entry.AssignmentScore.Value, 2, MidpointRounding.AwayFromZero)
                        : null;
                    enrollment.FinalScore = entry.FinalScore.HasValue
                        ? Math.Round(entry.FinalScore.Value, 2, MidpointRounding.AwayFromZero)
                        : null;
                    enrollment.TotalScore = null;
                    enrollment.LetterGrade = "N/A";
                    enrollment.Status = "Draft";
                    enrollment.Note = trimmedNote;
                    updatedCount++;
                    continue;
                }

                // Publish mode requires all 4 component scores
                if (!entry.AttendanceScore.HasValue ||
                    !entry.MidtermScore.HasValue ||
                    !entry.AssignmentScore.HasValue ||
                    !entry.FinalScore.HasValue)
                {
                    var studentLabel = enrollment.Student?.StudentCode ?? "student";
                    return (false, $"All 4 component scores (Attendance, Midterm, Assignment, Final) are required to publish final grades for {studentLabel}. Use 'Save Draft' for partial scores.");
                }

                double att = Math.Round(entry.AttendanceScore.Value, 2, MidpointRounding.AwayFromZero);
                double mid = Math.Round(entry.MidtermScore.Value, 2, MidpointRounding.AwayFromZero);
                double asg = Math.Round(entry.AssignmentScore.Value, 2, MidpointRounding.AwayFromZero);
                double fin = Math.Round(entry.FinalScore.Value, 2, MidpointRounding.AwayFromZero);
                double total = Math.Round(att + mid + asg + fin, 2, MidpointRounding.AwayFromZero);
                string letter = GradingHelper.GetLetterGrade(total);

                enrollment.AttendanceScore = att;
                enrollment.MidtermScore = mid;
                enrollment.AssignmentScore = asg;
                enrollment.FinalScore = fin;
                enrollment.TotalScore = total;
                enrollment.LetterGrade = letter;
                enrollment.Status = "Submitted";
                enrollment.Note = trimmedNote;

                affectedStudentIds.Add(enrollment.StudentId);
                updatedCount++;

                // Notify student of published grade
                await _context.Notifications.AddAsync(NotificationFactory.GradePublished(
                    enrollment.StudentId, course.CourseCode, letter, total, faculty.FacultyName));
            }

            if (updatedCount == 0)
            {
                if (skippedLockedCount > 0)
                {
                    return (false, "All submitted grade rows are locked. Enable re-publish unlock if you intend to modify finalized grades.");
                }

                return (false, "Enter at least one component score before saving.");
            }

            if (isDraft)
            {
                await _context.AuditLogs.AddAsync(new AuditLog
                {
                    Id = Guid.NewGuid(),
                    Action = "Faculty Grades Draft Saved",
                    PerformedBy = faculty.FacultyName,
                    Role = "Faculty",
                    TargetEntity = $"Course: {course.CourseCode}",
                    Timestamp = DateTime.UtcNow,
                    Severity = "Info"
                });

                await _context.SaveChangesAsync();
                return (true, $"Saved {updatedCount} draft grade {(updatedCount == 1 ? "entry" : "entries")} for {course.CourseCode} (not yet published to students).");
            }

            // Recalculate cumulative credit-weighted 4.0 GPA for every affected student across all their Submitted enrollments
            var affectedStudents = await _context.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.GpaHistories)
                .Where(s => affectedStudentIds.Contains(s.Id))
                .ToListAsync();

            var currentTermLabel = $"Term {DateTime.UtcNow.Year}";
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
                    student.Gpa = Math.Round(weightedPoints / totalCredits, 2, MidpointRounding.AwayFromZero);

                    var existingTerm = student.GpaHistories
                        .FirstOrDefault(h => string.Equals(h.Semester, currentTermLabel, StringComparison.OrdinalIgnoreCase));
                    if (existingTerm != null)
                    {
                        existingTerm.Gpa = student.Gpa;
                    }
                    else
                    {
                        await _context.SemesterGpaHistories.AddAsync(new SemesterGpaHistory
                        {
                            Id = Guid.NewGuid(),
                            StudentId = student.Id,
                            Semester = currentTermLabel,
                            Gpa = student.Gpa
                        });
                    }
                }
            }

            // Audit Log
            await _context.AuditLogs.AddAsync(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = input.AllowOverwriteSubmitted ? "Faculty Grades Re-Published" : "Faculty Grades Submitted",
                PerformedBy = faculty.FacultyName,
                Role = "Faculty",
                TargetEntity = $"Course: {course.CourseCode}",
                Timestamp = DateTime.UtcNow,
                Severity = input.AllowOverwriteSubmitted ? "Warning" : "Info"
            });

            // Single atomic transaction
            await _context.SaveChangesAsync();

            return (true, $"Published {updatedCount} final grade {(updatedCount == 1 ? "entry" : "entries")} for {course.CourseCode} — cumulative GPAs recalculated and students notified.");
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

            var builder = new CsvDocumentBuilder()
                .WithHeaders(
                    "Student Code", "Student Name", "Email",
                    "Attendance (/10)", "Midterm (/30)", "Assignment (/20)", "Final (/40)",
                    "Total (/100)", "Letter Grade", "Status", "Faculty Note");

            foreach (var e in course.Enrollments.Where(x => x.Student != null).OrderBy(x => x.Student.StudentCode))
            {
                builder.AddRow(
                    e.Student.StudentCode,
                    e.Student.FullName,
                    e.Student.Email,
                    e.AttendanceScore.HasValue ? e.AttendanceScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.MidtermScore.HasValue ? e.MidtermScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.AssignmentScore.HasValue ? e.AssignmentScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.FinalScore.HasValue ? e.FinalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.TotalScore.HasValue ? e.TotalScore.Value.ToString("0.##", CultureInfo.InvariantCulture) : "",
                    e.TotalScore.HasValue ? e.LetterGrade : "N/A",
                    e.Status,
                    e.Note);
            }

            var content = builder.BuildBytes();

            var safeCourseCode = string.Concat(course.CourseCode.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
            var fileName = $"SIMS_Gradebook_{safeCourseCode}_{DateTime.UtcNow:yyyyMMdd}.csv";

            return (content, fileName);
        }

    }
}
