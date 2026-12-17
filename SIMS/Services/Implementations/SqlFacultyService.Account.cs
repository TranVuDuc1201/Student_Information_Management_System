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
        public async Task<FacultyAccountSettingsViewModel> GetAccountSettingsAsync(string facultyEmail, string activeTab = "profile")
        {
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                throw new KeyNotFoundException("Authenticated faculty identity is missing.");
            }

            var trimmed = facultyEmail.Trim();
            IQueryable<Faculty> facultyQuery = _context.Faculties
                .AsNoTracking()
                .AsSplitQuery()
                .Include(f => f.AssignedCourses)
                    .ThenInclude(c => c.Enrollments);

            Faculty? faculty;
            if (Guid.TryParse(trimmed, out var facultyId))
            {
                faculty = await facultyQuery.FirstOrDefaultAsync(f => f.FacultyId == facultyId);
            }
            else
            {
                var normalized = trimmed.ToLowerInvariant();
                faculty = await facultyQuery.FirstOrDefaultAsync(f => f.Email.ToLower() == normalized);
            }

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

            var facultyIdRef = faculty.FacultyId;
            var facultyNameLower = faculty.FacultyName.ToLowerInvariant();
            var facultyEmailLower = faculty.Email.ToLowerInvariant();
            var exactTargetEmail = $"faculty: {facultyEmailLower}";

            var recentLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a =>
                    a.ActorUserId == facultyIdRef ||
                    a.TargetUserId == facultyIdRef ||
                    (a.ActorUserId == null && a.TargetUserId == null && a.Role == "Faculty" &&
                     (a.PerformedBy.ToLower() == facultyNameLower ||
                      a.PerformedBy.ToLower() == facultyEmailLower ||
                      a.TargetEntity.ToLower() == exactTargetEmail)))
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

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "Faculty Profile Updated",
                faculty.FacultyName,
                "Faculty",
                $"Faculty: {faculty.Email}",
                actorUserId: faculty.FacultyId,
                targetUserId: faculty.FacultyId));

            await _context.SaveChangesAsync();

            return (true, "Your faculty profile and institutional email have been updated.", faculty.Email, faculty.FacultyName);
        }

        public async Task<(bool Success, string Message, string? NewSecurityStamp)> ChangeFacultyPasswordAsync(
            string facultyEmail,
            ChangeFacultyPasswordInputModel input)
        {
            if (input == null || string.IsNullOrWhiteSpace(input.CurrentPassword) || string.IsNullOrWhiteSpace(input.NewPassword))
            {
                return (false, "Please provide your current and new passwords.", null);
            }

            Faculty faculty;
            try
            {
                faculty = await ResolveFacultyAsync(facultyEmail, asNoTracking: false);
            }
            catch (KeyNotFoundException)
            {
                return (false, "Authenticated faculty profile could not be verified.", null);
            }

            if (!PasswordPolicyHelper.Verify(input.CurrentPassword, faculty.PasswordHash))
            {
                return (false, "Your current password is incorrect.", null);
            }

            if (string.Equals(input.CurrentPassword, input.NewPassword, StringComparison.Ordinal))
            {
                return (false, "New password must be different from your current password.", null);
            }

            var (isValidPassword, passwordError) = PasswordPolicyHelper.Validate(input.NewPassword);
            if (!isValidPassword)
            {
                return (false, passwordError, null);
            }

            faculty.PasswordHash = PasswordPolicyHelper.Hash(input.NewPassword);
            faculty.SecurityStamp = Guid.NewGuid().ToString("N");

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateWarning(
                "Faculty Password Changed",
                faculty.FacultyName,
                "Faculty",
                $"Faculty: {faculty.Email}",
                actorUserId: faculty.FacultyId,
                targetUserId: faculty.FacultyId));

            await _context.SaveChangesAsync();

            return (true, "Your password has been updated securely using BCrypt work-factor 11.", faculty.SecurityStamp);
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

    }
}
