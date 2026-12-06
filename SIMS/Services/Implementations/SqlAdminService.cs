using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
   public partial class SqlAdminService : IAdminService
    {
        private readonly SimsDbContext _context;

        public SqlAdminService(SimsDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<AdminDashboardViewModel> GetDashboardDataAsync(string? searchQuery = null, string? programFilter = null, string? statusFilter = null)
        {
            var query = _context.Students.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                var q = searchQuery.Trim().ToLower();
                query = query.Where(s => s.FullName.ToLower().Contains(q) ||
                                         s.StudentCode.ToLower().Contains(q) ||
                                         s.Email.ToLower().Contains(q));
            }

            if (!string.IsNullOrWhiteSpace(programFilter) && programFilter != "All")
            {
                query = query.Where(s => s.Program == programFilter);
            }

            if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "All")
            {
                query = query.Where(s => s.Status == statusFilter);
            }

            var studentsList = await query
                .OrderBy(s => s.StudentCode)
                .Select(s => new StudentRecordItemViewModel
                {
                    Id = s.Id,
                    StudentCode = s.StudentCode,
                    FullName = s.FullName,
                    Email = s.Email,
                    Program = s.Program,
                    EnrollmentDate = s.EnrollmentDate,
                    Status = s.Status,
                    Gpa = s.Gpa
                })
                .ToListAsync();

            var facultiesList = await _context.Faculties.AsNoTracking()
                .Include(f => f.AssignedCourses)
                .OrderBy(f => f.FacultyName)
                .Select(f => new FacultyRecordItemViewModel
                {
                    FacultyId = f.FacultyId,
                    FacultyName = f.FacultyName,
                    Email = f.Email,
                    Department = f.Department,
                    AssignedCoursesCount = f.AssignedCourses.Count,
                    AssignedCourseCodes = f.AssignedCourses
                        .OrderBy(c => c.CourseCode)
                        .Select(c => c.CourseCode)
                        .ToList()
                })
                .ToListAsync();

            var coursesList = await _context.Courses.AsNoTracking()
                .Include(c => c.Faculty)
                .Include(c => c.Enrollments)
                .OrderBy(c => c.CourseCode)
                .Select(c => new AdminCourseOptionViewModel
                {
                    CourseId = c.CourseId,
                    CourseCode = c.CourseCode,
                    CourseName = c.CourseName,
                    Credits = c.Credits,
                    ScheduleTime = c.ScheduleTime,
                    Room = c.Room,
                    FacultyId = c.FacultyId,
                    AssignedFacultyName = c.Faculty != null ? c.Faculty.FacultyName : "Unassigned",
                    EnrolledCount = c.Enrollments.Count
                })
                .ToListAsync();

            var totalStudents = await _context.Students.CountAsync();
            var totalFaculty = facultiesList.Count;
            var activeCourses = coursesList.Count;
            var averageGpa = totalStudents > 0
                ? Math.Round(await _context.Students.AverageAsync(s => s.Gpa), 2)
                : 0.0;

            var rawAuditLogs = await _context.AuditLogs.AsNoTracking()
                .OrderByDescending(a => a.Timestamp)
                .Take(10)
                .ToListAsync();

            var auditLogs = rawAuditLogs
                .Select(a => new SystemAuditLogViewModel
                {
                    Id = a.Id,
                    Action = a.Action,
                    PerformedBy = a.PerformedBy,
                    Role = a.Role,
                    TargetEntity = a.TargetEntity,
                    Timestamp = a.Timestamp,
                    TimeAgo = CalculateTimeAgo(a.Timestamp),
                    Severity = a.Severity
                })
                .ToList();

            var viewModel = new AdminDashboardViewModel
            {
                AdminName = "System Administrator",
                TotalStudents = totalStudents,
                TotalFaculty = totalFaculty,
                ActiveCourses = activeCourses,
                AverageSystemGpa = averageGpa,
                SystemAlertsCount = 1,
                SearchQuery = searchQuery ?? string.Empty,
                SelectedProgramFilter = programFilter ?? "All",
                SelectedStatusFilter = statusFilter ?? "All",
                Students = studentsList,
                Faculties = facultiesList,
                Courses = coursesList,
                AuditLogs = auditLogs,
                NewStudent = new CreateStudentInputModel(),
                NewFaculty = new CreateFacultyInputModel()
            };

            return viewModel;
        }

        public async Task<(bool Success, string Message)> CreateStudentAsync(CreateStudentInputModel input)
        {
            if (input == null || !IsValidUserText(input.FullName) || !IsValidUserText(input.StudentCode, 20) || (!string.IsNullOrWhiteSpace(input.Program) && input.Program.Trim().Length > 100))
            {
                return (false, "Invalid Student Code, Full Name or Program.");
            }

            var code = input.StudentCode.Trim().ToUpperInvariant();
            var email = string.IsNullOrWhiteSpace(input.Email) ? $"{code.ToLowerInvariant()}@fpt.edu.vn" : input.Email.Trim();
            if (!IsValidUserEmail(email)) return (false, "Invalid student email address.");
            if (await _context.Students.AnyAsync(s => s.StudentCode.Trim().ToUpper() == code))
                return (false, "Student Code already exists.");
            if (await UserEmailExistsAsync(email))
                return (false, "Email is already registered to another SIMS account.");

            var rawPassword = string.IsNullOrWhiteSpace(input.Password) ? "password123" : input.Password;
            var hashedPassword = BCrypt.Net.BCrypt.HashPassword(rawPassword, 11);

            var student = new Student
            {
                Id = Guid.NewGuid(),
                StudentCode = code,
                FullName = input.FullName.Trim(),
                Email = email,
                PasswordHash = hashedPassword,
                Program = string.IsNullOrWhiteSpace(input.Program) ? "Software Engineering" : input.Program.Trim(),
                EnrollmentDate = input.EnrollmentDate,
                Status = "Active",
                Gpa = 3.50
            };

            await _context.Students.AddAsync(student);

            var audit = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "New Student Created",
                PerformedBy = "System Administrator",
                Role = "Admin",
                TargetEntity = $"Student: {student.StudentCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            };
            await _context.AuditLogs.AddAsync(audit);

            var result = await _context.SaveChangesAsync();
            return result > 0 ? (true, $"Student {student.StudentCode} registered successfully!") : (false, "Student could not be created.");
        }

        private async Task<bool> UserEmailExistsAsync(string email, Guid? studentId = null, Guid? facultyId = null)
        {
            var normalized = email.Trim().ToLowerInvariant();
            return await _context.Students.AnyAsync(s => (!studentId.HasValue || s.Id != studentId) && s.Email.Trim().ToLower() == normalized)
                || await _context.Faculties.AnyAsync(f => (!facultyId.HasValue || f.FacultyId != facultyId) && f.Email.Trim().ToLower() == normalized)
                || await _context.SystemAdmins.AnyAsync(a => a.Email.Trim().ToLower() == normalized);
        }

        private static bool IsValidUserEmail(string email) =>
            !string.IsNullOrWhiteSpace(email) && email.Length <= 100 &&
            new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email);

        private static bool IsValidUserText(string? text, int length = 100) =>
            !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= length;

        private void AddUserUpdateAudit(string action, string adminName, string target, string severity = "Info")
        {
            var actor = string.IsNullOrWhiteSpace(adminName) ? "System Administrator" : adminName.Trim();
            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(), Action = action,
                PerformedBy = actor.Length > 100 ? actor[..100] : actor,
                Role = "Admin", TargetEntity = target.Length > 100 ? target[..100] : target,
                Timestamp = DateTime.UtcNow, Severity = severity
            });
        }

        public async Task<(bool Success, string Message)> UpdateStudentAsync(UpdateStudentInputModel input, string adminName)
        {
            if (input == null || input.Id == Guid.Empty || !IsValidUserText(input.FullName) || !IsValidUserText(input.Program)
                || !IsValidUserEmail(input.Email?.Trim() ?? "") || input.Status is not ("Active" or "Graduated" or "Suspended"))
                return (false, "Invalid student details. Check name, email, program and status.");

            var student = await _context.Students.FindAsync(input.Id);
            if (student == null) return (false, "Student not found.");
            var code = student.StudentCode.Trim().ToUpperInvariant();
            if (await _context.Students.AnyAsync(s => s.Id != student.Id && s.StudentCode.Trim().ToUpper() == code))
                return (false, "Student Code already exists in another record. Contact the administrator to resolve duplicate legacy data.");
            var email = (input.Email ?? string.Empty).Trim();
            if (await UserEmailExistsAsync(email, studentId: student.Id))
                return (false, "Email is already registered to another SIMS account.");

            var previousStatus = student.Status;
            student.FullName = input.FullName.Trim();
            student.Email = email;
            student.Program = input.Program.Trim();
            student.Status = input.Status;
            AddUserUpdateAudit("Student Profile Updated by Admin", adminName,
                $"Student: {student.StudentCode} | {previousStatus} -> {student.Status}",
                previousStatus != student.Status ? "Warning" : "Info");
            await _context.SaveChangesAsync();
            return (true, $"Student {student.StudentCode} updated successfully.");
        }

        public async Task<(bool Success, string Message)> UpdateFacultyAsync(UpdateFacultyInputModel input, string adminName)
        {
            if (input == null || input.FacultyId == Guid.Empty || !IsValidUserText(input.FacultyName) || !IsValidUserText(input.Department)
                || !IsValidUserEmail(input.Email?.Trim() ?? ""))
                return (false, "Invalid faculty details. Check name, email and department.");
            var faculty = await _context.Faculties.FindAsync(input.FacultyId);
            if (faculty == null) return (false, "Faculty member not found.");
            var email = (input.Email ?? string.Empty).Trim();
            if (await UserEmailExistsAsync(email, facultyId: faculty.FacultyId))
                return (false, "Email is already registered to another SIMS account.");
            faculty.FacultyName = input.FacultyName.Trim();
            faculty.Email = email;
            faculty.Department = input.Department.Trim();
            AddUserUpdateAudit("Faculty Profile Updated by Admin", adminName, $"Faculty: {faculty.FacultyId} | {faculty.FacultyName}");
            await _context.SaveChangesAsync();
            return (true, "Faculty profile updated successfully.");
        }

        public async Task<(bool Success, string Message)> CreateFacultyAsync(CreateFacultyInputModel input)
        {
            if (input == null || string.IsNullOrWhiteSpace(input.FacultyName) || string.IsNullOrWhiteSpace(input.Email))
            {
                return (false, "Faculty Name and Institutional Email are required.");
            }

            if (string.IsNullOrWhiteSpace(input.Password) || input.Password.Length < 6)
            {
                return (false, "Password must be at least 6 characters long.");
            }

            var normalizedEmail = input.Email.Trim().ToLowerInvariant();

            // Check email uniqueness across Faculties, Students, and SystemAdmins
            var existsInFaculties = await _context.Faculties.AnyAsync(f => f.Email.ToLower() == normalizedEmail);
            var existsInStudents = await _context.Students.AnyAsync(s => s.Email.ToLower() == normalizedEmail);
            var existsInAdmins = await _context.SystemAdmins.AnyAsync(a => a.Email.ToLower() == normalizedEmail);

            if (existsInFaculties || existsInStudents || existsInAdmins)
            {
                return (false, $"The email '{input.Email.Trim()}' is already registered in SIMS.");
            }

            var hashedPassword = BCrypt.Net.BCrypt.HashPassword(input.Password, 11);

            var faculty = new Faculty
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = input.FacultyName.Trim(),
                Email = input.Email.Trim(),
                PasswordHash = hashedPassword,
                Department = string.IsNullOrWhiteSpace(input.Department)
                    ? "Department of Software Engineering & Architecture"
                    : input.Department.Trim()
            };

            await _context.Faculties.AddAsync(faculty);

            int assignedCount = 0;
            if (input.AssignedCourseIds != null && input.AssignedCourseIds.Any())
            {
                var coursesToAssign = await _context.Courses
                    .Where(c => input.AssignedCourseIds.Contains(c.CourseId))
                    .ToListAsync();

                foreach (var course in coursesToAssign)
                {
                    course.FacultyId = faculty.FacultyId;
                    assignedCount++;
                }
            }

            var audit = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "New Faculty Created",
                PerformedBy = "System Administrator",
                Role = "Admin",
                TargetEntity = assignedCount > 0
                    ? $"Faculty: {faculty.FacultyName} ({faculty.Email}) | {assignedCount} course(s) assigned"
                    : $"Faculty: {faculty.FacultyName} ({faculty.Email})",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            };
            await _context.AuditLogs.AddAsync(audit);

            await _context.SaveChangesAsync();

            var msg = assignedCount > 0
                ? $"Faculty account for {faculty.FacultyName} created with {assignedCount} assigned course(s)! They can now log in under Academic."
                : $"Faculty account for {faculty.FacultyName} created! They can now log in under Academic.";
            return (true, msg);
        }

        public async Task<(bool Success, string Message)> AssignCourseToFacultyAsync(AssignCourseInputModel input)
        {
            if (input == null || input.CourseId == Guid.Empty)
            {
                return (false, "Invalid course selection.");
            }

            var course = await _context.Courses.FindAsync(input.CourseId);
            if (course == null)
            {
                return (false, "Selected course could not be found.");
            }

            string targetFacultyName = "Unassigned";
            if (input.FacultyId.HasValue && input.FacultyId.Value != Guid.Empty)
            {
                var faculty = await _context.Faculties.AsNoTracking()
                    .FirstOrDefaultAsync(f => f.FacultyId == input.FacultyId.Value);
                if (faculty == null)
                {
                    return (false, "Selected faculty member could not be found.");
                }

                course.FacultyId = faculty.FacultyId;
                targetFacultyName = faculty.FacultyName;
            }
            else
            {
                course.FacultyId = null;
            }

            var audit = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Course Instructor Updated",
                PerformedBy = "System Administrator",
                Role = "Admin",
                TargetEntity = $"Course: {course.CourseCode} -> {targetFacultyName}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            };
            await _context.AuditLogs.AddAsync(audit);

            await _context.SaveChangesAsync();
            return (true, $"Course {course.CourseCode} ({course.CourseName}) assigned to {targetFacultyName}.");
        }

        public async Task<bool> DeleteStudentAsync(Guid id)
        {
            var student = await _context.Students.FindAsync(id);
            if (student == null)
            {
                return false;
            }

            _context.Students.Remove(student);

            var audit = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Student Record Archived/Deleted",
                PerformedBy = "System Administrator",
                Role = "Admin",
                TargetEntity = $"Student: {student.StudentCode} ({student.FullName})",
                Timestamp = DateTime.UtcNow,
                Severity = "Warning"
            };
            await _context.AuditLogs.AddAsync(audit);

            var result = await _context.SaveChangesAsync();
            return result > 0;
        }

        private static string CalculateTimeAgo(DateTime timestamp)
        {
            var utcTimestamp = timestamp.Kind switch
            {
                DateTimeKind.Utc => timestamp,
                DateTimeKind.Local => timestamp.ToUniversalTime(),
                _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
            };

            var elapsed = DateTime.UtcNow - utcTimestamp;
            if (elapsed.TotalSeconds < 60)
            {
                return "Just now";
            }

            if (elapsed.TotalMinutes < 60)
            {
                var minutes = (int)elapsed.TotalMinutes;
                return minutes == 1 ? "1 minute ago" : $"{minutes} minutes ago";
            }

            if (elapsed.TotalHours < 24)
            {
                var hours = (int)elapsed.TotalHours;
                return hours == 1 ? "1 hour ago" : $"{hours} hours ago";
            }

            if (elapsed.TotalDays < 7)
            {
                var days = (int)elapsed.TotalDays;
                return days == 1 ? "1 day ago" : $"{days} days ago";
            }

            return utcTimestamp.ToString("MMM dd, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
