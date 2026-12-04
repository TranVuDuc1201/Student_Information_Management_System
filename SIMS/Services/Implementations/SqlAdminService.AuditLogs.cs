
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        // Member 3 - Task 3.2: Audit Logs
        public async Task<AdminAuditLogsViewModel> GetAuditLogsAsync(
            string? role = null,
            string? severity = null,
            string? search = null)
        {
            var query = _context.AuditLogs
                .AsNoTracking()
                .AsQueryable();

            // Filter by role
            if (!string.IsNullOrWhiteSpace(role) &&
                !string.Equals(role.Trim(), "All",
                    StringComparison.OrdinalIgnoreCase))
            {
                var selectedRole = role.Trim().ToLowerInvariant();

                query = query.Where(a =>
                    a.Role.ToLower() == selectedRole);
            }

            // Filter by severity
            if (!string.IsNullOrWhiteSpace(severity) &&
                !string.Equals(severity.Trim(), "All",
                    StringComparison.OrdinalIgnoreCase))
            {
                var selectedSeverity = severity.Trim().ToLowerInvariant();

                query = query.Where(a =>
                    a.Severity.ToLower() == selectedSeverity);
            }

            // Search audit logs
            if (!string.IsNullOrWhiteSpace(search))
            {
                var keyword = search.Trim().ToLowerInvariant();

                query = query.Where(a =>
                    (a.Action ?? "").ToLower().Contains(keyword) ||
                    (a.PerformedBy ?? "").ToLower().Contains(keyword) ||
                    (a.TargetEntity ?? "").ToLower().Contains(keyword) ||
                    (a.Role ?? "").ToLower().Contains(keyword) ||
                    (a.Severity ?? "").ToLower().Contains(keyword));
            }

            // Retrieve all matching audit logs
            var logs = await query
                .OrderByDescending(a => a.Timestamp)
                .Select(a => new SystemAuditLogViewModel
                {
                    Id = a.Id,
                    Action = a.Action,
                    PerformedBy = a.PerformedBy,
                    Role = a.Role,
                    TargetEntity = a.TargetEntity,
                    Timestamp = a.Timestamp,
                    Severity = a.Severity
                })
                .ToListAsync();

            // Return audit logs and statistics
            return new AdminAuditLogsViewModel
            {
                SearchQuery = search?.Trim() ?? string.Empty,

                SelectedRole = string.IsNullOrWhiteSpace(role)
                    ? "All"
                    : role.Trim(),

                SelectedSeverity = string.IsNullOrWhiteSpace(severity)
                    ? "All"
                    : severity.Trim(),

                TotalLogs = logs.Count,

                InfoCount = logs.Count(a =>
                    string.Equals(a.Severity, "Info",
                        StringComparison.OrdinalIgnoreCase)),

                WarningCount = logs.Count(a =>
                    string.Equals(a.Severity, "Warning",
                        StringComparison.OrdinalIgnoreCase)),

                CriticalCount = logs.Count(a =>
                    string.Equals(a.Severity, "Critical",
                        StringComparison.OrdinalIgnoreCase)),

                AuditLogs = logs
            };
        }
    }
}
