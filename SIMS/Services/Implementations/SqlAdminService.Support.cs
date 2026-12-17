using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Exporters;
using SIMS.Services.Factories;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        private static readonly HashSet<string> AllowedSupportTargetStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "In Review",
            "Resolved",
            "Closed"
        };

        private static readonly string[] StandardSupportCategories =
        {
            "Course Registration",
            "Academic Advising",
            "Grade Inquiry",
            "Attendance Appeal",
            "Technical Support"
        };

        public async Task<AdminSupportTicketsViewModel> GetGeneralSupportTicketsAsync(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null)
        {
            // Scope strictly to unassigned General Support Desk tickets (TargetFacultyId == null)
            var rawTickets = await _context.SupportTickets
                .AsNoTracking()
                .Where(t => t.TargetFacultyId == null)
                .Include(t => t.Student)
                .ToListAsync();

            var allMapped = rawTickets
                .Where(t => t.Student != null)
                .Select(t => new AdminSupportTicketItemViewModel
                {
                    Id = t.Id,
                    TicketCode = t.TicketCode,
                    Category = string.IsNullOrWhiteSpace(t.Category) ? "Course Registration" : t.Category,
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
                    StudentEmail = t.Student.Email,
                    StudentProgram = string.IsNullOrWhiteSpace(t.Student.Program) ? "General Studies" : t.Student.Program,
                    StudentStatus = string.IsNullOrWhiteSpace(t.Student.Status) ? "Active" : t.Student.Status
                })
                .ToList();

            int openCount = allMapped.Count(t => string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase));
            int inReviewCount = allMapped.Count(t => string.Equals(t.Status, "In Review", StringComparison.OrdinalIgnoreCase));
            int resolvedCount = allMapped.Count(t => string.Equals(t.Status, "Resolved", StringComparison.OrdinalIgnoreCase));
            int closedCount = allMapped.Count(t => string.Equals(t.Status, "Closed", StringComparison.OrdinalIgnoreCase));
            int urgentActiveCount = allMapped.Count(t => t.IsActionable && string.Equals(t.Priority, "Urgent", StringComparison.OrdinalIgnoreCase));

            var availableCategories = StandardSupportCategories
                .Concat(allMapped.Select(t => t.Category))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            string normalizedStatus = (status ?? "All").Trim() switch
            {
                var s when s.Equals("Open", StringComparison.OrdinalIgnoreCase) => "Open",
                var s when s.Equals("In Review", StringComparison.OrdinalIgnoreCase) => "In Review",
                var s when s.Equals("Resolved", StringComparison.OrdinalIgnoreCase) => "Resolved",
                var s when s.Equals("Closed", StringComparison.OrdinalIgnoreCase) => "Closed",
                _ => "All"
            };

            string normalizedPriority = (priority ?? "All").Trim() switch
            {
                var p when p.Equals("Urgent", StringComparison.OrdinalIgnoreCase) => "Urgent",
                var p when p.Equals("High", StringComparison.OrdinalIgnoreCase) => "High",
                var p when p.Equals("Normal", StringComparison.OrdinalIgnoreCase) => "Normal",
                _ => "All"
            };

            string normalizedCategory = string.IsNullOrWhiteSpace(category) || category.Equals("All", StringComparison.OrdinalIgnoreCase)
                ? "All"
                : category.Trim();

            string trimmedSearch = search?.Trim() ?? string.Empty;

            IEnumerable<AdminSupportTicketItemViewModel> filtered = allMapped;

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
            if (!string.IsNullOrWhiteSpace(trimmedSearch))
            {
                var q = trimmedSearch.ToLowerInvariant();
                filtered = filtered.Where(t =>
                    t.TicketCode.ToLowerInvariant().Contains(q)
                    || t.Subject.ToLowerInvariant().Contains(q)
                    || t.Message.ToLowerInvariant().Contains(q)
                    || t.StudentFullName.ToLowerInvariant().Contains(q)
                    || t.StudentCode.ToLowerInvariant().Contains(q)
                    || t.Category.ToLowerInvariant().Contains(q));
            }

            var sortedTickets = filtered
                .OrderBy(t => GetSupportTicketStatusOrder(t.Status))
                .ThenBy(t => GetSupportTicketPriorityOrder(t.Priority))
                .ThenByDescending(t => t.CreatedAt)
                .ToList();

            var totalStudents = await _context.Students.AsNoTracking().CountAsync();
            var totalFaculty = await _context.Faculties.AsNoTracking().CountAsync();
            var activeCourses = await _context.Courses.AsNoTracking().CountAsync();
            var totalEnrollments = await _context.Enrollments.AsNoTracking().CountAsync();

            return new AdminSupportTicketsViewModel
            {
                TotalStudents = totalStudents,
                TotalFaculty = totalFaculty,
                ActiveCourses = activeCourses,
                TotalEnrollments = totalEnrollments,
                TotalCount = allMapped.Count,
                OpenCount = openCount,
                InReviewCount = inReviewCount,
                ResolvedCount = resolvedCount,
                ClosedCount = closedCount,
                UrgentActiveCount = urgentActiveCount,
                StatusFilter = normalizedStatus,
                CategoryFilter = normalizedCategory,
                PriorityFilter = normalizedPriority,
                SearchQuery = trimmedSearch,
                AvailableCategories = availableCategories,
                Tickets = sortedTickets
            };
        }

        public async Task<(bool Success, string Message)> RespondToGeneralSupportTicketAsync(
            AdminRespondSupportTicketInputModel input,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return (false, "Authenticated administrator identity is required.");
            }

            var actor = performedBy.Trim();

            if (input == null || input.TicketId == Guid.Empty)
            {
                return (false, "Invalid support ticket response submission.");
            }

            var statusCandidate = (input.Status ?? string.Empty).Trim();
            if (!AllowedSupportTargetStatuses.Contains(statusCandidate))
            {
                return (false, "Invalid status. Allowed values are In Review, Resolved, or Closed.");
            }

            var normalizedStatus = AllowedSupportTargetStatuses.First(s =>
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

            // Scope strictly to General Support Desk tickets (TargetFacultyId == null)
            var ticket = await _context.SupportTickets
                .Include(t => t.Student)
                .FirstOrDefaultAsync(t => t.Id == input.TicketId && t.TargetFacultyId == null);

            if (ticket == null || ticket.Student == null)
            {
                return (false, "General support ticket was not found or is assigned to a specific faculty advisor.");
            }

            if (string.Equals(ticket.Status, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Ticket {ticket.TicketCode} is already Closed and archived, and can no longer be modified.");
            }

            var nowUtc = DateTime.UtcNow;
            ticket.ResponseMessage = trimmedResponse;
            ticket.Status = normalizedStatus;
            ticket.UpdatedAt = nowUtc;

            var snippet = trimmedResponse.Length > 160 ? trimmedResponse.Substring(0, 160) + "..." : trimmedResponse;
            await _context.Notifications.AddAsync(NotificationFactory.DirectMessage(
                ticket.StudentId,
                "Advising",
                $"Support Desk Replied: {ticket.TicketCode} ({ticket.Status})",
                $"Academic Administration ({actor}) updated your request \"{ticket.Subject}\": {snippet}"));

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "General Support Ticket Responded",
                actor,
                "Admin",
                $"Ticket: {ticket.TicketCode} ({ticket.Student.StudentCode}) -> {ticket.Status}",
                targetUserId: ticket.StudentId));

            await _context.SaveChangesAsync();

            return (true, $"Response sent for {ticket.TicketCode} — status updated to {ticket.Status} and {ticket.Student.FullName} notified.");
        }

        public async Task<(bool Success, string Message)> UpdateGeneralSupportTicketStatusAsync(
            AdminUpdateSupportTicketStatusInputModel input,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return (false, "Authenticated administrator identity is required.");
            }

            var actor = performedBy.Trim();

            if (input == null || input.TicketId == Guid.Empty)
            {
                return (false, "Invalid status update request.");
            }

            var statusCandidate = (input.Status ?? string.Empty).Trim();
            if (!AllowedSupportTargetStatuses.Contains(statusCandidate))
            {
                return (false, "Invalid status. Allowed values are In Review, Resolved, or Closed.");
            }

            var normalizedStatus = AllowedSupportTargetStatuses.First(s =>
                s.Equals(statusCandidate, StringComparison.OrdinalIgnoreCase));

            var ticket = await _context.SupportTickets
                .Include(t => t.Student)
                .FirstOrDefaultAsync(t => t.Id == input.TicketId && t.TargetFacultyId == null);

            if (ticket == null || ticket.Student == null)
            {
                return (false, "General support ticket was not found or is assigned to a specific faculty advisor.");
            }

            if (string.Equals(ticket.Status, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Ticket {ticket.TicketCode} is already Closed and archived, and can no longer be modified.");
            }

            var nowUtc = DateTime.UtcNow;
            ticket.Status = normalizedStatus;
            ticket.UpdatedAt = nowUtc;

            await _context.Notifications.AddAsync(NotificationFactory.TicketReplied(
                ticket.StudentId,
                ticket.TicketCode,
                ticket.Status,
                $"Academic Administration ({actor})"));

            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                $"General Support Ticket {ticket.Status}",
                actor,
                "Admin",
                $"Ticket: {ticket.TicketCode} ({ticket.Student.StudentCode})",
                targetUserId: ticket.StudentId));

            await _context.SaveChangesAsync();

            return (true, $"Ticket {ticket.TicketCode} marked as {ticket.Status} and {ticket.Student.FullName} notified.");
        }

        public async Task<(byte[] Content, string FileName)> ExportGeneralSupportTicketsCsvAsync(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null)
        {
            var data = await GetGeneralSupportTicketsAsync(status, category, priority, search);

            var builder = new CsvDocumentBuilder()
                .WithHeaders(
                    "Ticket Code",
                    "Status",
                    "Priority",
                    "Category",
                    "Student Code",
                    "Student Name",
                    "Student Email",
                    "Program",
                    "Subject",
                    "Message",
                    "Admin Response",
                    "Created (UTC)",
                    "Updated (UTC)");

            foreach (var t in data.Tickets)
            {
                builder.AddRow(
                    t.TicketCode,
                    t.Status,
                    t.Priority,
                    t.Category,
                    t.StudentCode,
                    t.StudentFullName,
                    t.StudentEmail,
                    t.StudentProgram,
                    t.Subject,
                    t.Message,
                    t.ResponseMessage ?? string.Empty,
                    t.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    t.UpdatedAt?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? string.Empty);
            }

            var bytes = builder.BuildBytes();
            var fileName = $"SIMS_GeneralSupportTickets_{DateTime.UtcNow:yyyyMMdd_HHmm}.csv";
            return (bytes, fileName);
        }

        private static int GetSupportTicketStatusOrder(string status) => status.Trim().ToLowerInvariant() switch
        {
            "open" => 0,
            "in review" => 1,
            "resolved" => 2,
            "closed" => 3,
            _ => 4
        };

        private static int GetSupportTicketPriorityOrder(string priority) => priority.Trim().ToLowerInvariant() switch
        {
            "urgent" => 0,
            "high" => 1,
            "normal" => 2,
            _ => 3
        };
    }
}
