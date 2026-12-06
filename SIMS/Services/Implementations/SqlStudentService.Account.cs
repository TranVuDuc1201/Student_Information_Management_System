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

            var auditLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a =>
                    a.PerformedBy.ToLower().Contains(studentCodeLower) ||
                    a.PerformedBy.ToLower().Contains(studentEmailLower) ||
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

            if (!PasswordPolicyHelper.Verify(input.CurrentPassword, student.PasswordHash))
            {
                return (false, "Your current password is incorrect.");
            }

            if (string.Equals(input.NewPassword, input.CurrentPassword, StringComparison.Ordinal))
            {
                return (false, "Your new password must be different from your current password.");
            }

            var (isValidPassword, passwordError) = PasswordPolicyHelper.Validate(input.NewPassword);
            if (!isValidPassword)
            {
                return (false, passwordError);
            }

            student.PasswordHash = PasswordPolicyHelper.Hash(input.NewPassword);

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
            var studentId = await _context.Students
                .AsNoTracking()
                .Where(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync();

            if (!studentId.HasValue)
            {
                return 0;
            }

            if (_context.Database.IsRelational())
            {
                return await _context.Notifications
                    .Where(n => n.StudentId == studentId.Value && n.IsUnread)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.IsUnread, false));
            }

            var unread = await _context.Notifications
                .Where(n => n.StudentId == studentId.Value && n.IsUnread)
                .ToListAsync();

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

    }
}
