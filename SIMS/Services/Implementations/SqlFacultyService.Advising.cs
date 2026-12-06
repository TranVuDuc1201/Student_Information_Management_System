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
                    CsvExportHelper.EscapeCsvField(t.TicketCode),
                    CsvExportHelper.EscapeCsvField(t.Student.StudentCode),
                    CsvExportHelper.EscapeCsvField(t.Student.FullName),
                    CsvExportHelper.EscapeCsvField(t.Category),
                    CsvExportHelper.EscapeCsvField(t.Priority),
                    CsvExportHelper.EscapeCsvField(t.Status),
                    CsvExportHelper.EscapeCsvField(t.PreferredMeetingDate.HasValue ? t.PreferredMeetingDate.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : ""),
                    CsvExportHelper.EscapeCsvField(t.Subject),
                    CsvExportHelper.EscapeCsvField(t.Message),
                    CsvExportHelper.EscapeCsvField(t.ResponseMessage ?? ""),
                    CsvExportHelper.EscapeCsvField(t.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                    CsvExportHelper.EscapeCsvField(t.UpdatedAt.HasValue ? t.UpdatedAt.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "")));
            }

            var content = CsvExportHelper.ToUtf8CsvBytes(sb.ToString());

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

    }
}
