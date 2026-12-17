using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Exporters;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        private IQueryable<AuditLog> BuildFilteredAuditLogsQuery(
            string? role,
            string? severity,
            string? search)
        {
            var query = _context.AuditLogs
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(role) &&
                !string.Equals(role.Trim(), "All", StringComparison.OrdinalIgnoreCase))
            {
                var selectedRole = role.Trim().ToLowerInvariant();
                query = query.Where(a => a.Role.ToLower() == selectedRole);
            }

            if (!string.IsNullOrWhiteSpace(severity) &&
                !string.Equals(severity.Trim(), "All", StringComparison.OrdinalIgnoreCase))
            {
                var selectedSeverity = severity.Trim().ToLowerInvariant();
                query = query.Where(a => a.Severity.ToLower() == selectedSeverity);
            }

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

            return query;
        }

        // Member 3 - Task 3.2: Audit Logs (Paginated)
        public async Task<AdminAuditLogsViewModel> GetAuditLogsAsync(
            string? role = null,
            string? severity = null,
            string? search = null,
            int page = 1,
            int pageSize = 20)
        {
            var query = BuildFilteredAuditLogsQuery(role, severity, search);

            var severityCounts = await query
                .GroupBy(a => a.Severity)
                .Select(g => new { Severity = g.Key, Count = g.Count() })
                .ToListAsync();

            var totalLogs = severityCounts.Sum(x => x.Count);
            var infoCount = severityCounts
                .Where(x => string.Equals(x.Severity, "Info", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.Count);
            var warningCount = severityCounts
                .Where(x => string.Equals(x.Severity, "Warning", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.Count);
            var criticalCount = severityCounts
                .Where(x => string.Equals(x.Severity, "Critical", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.Count);

            var orderedProjected = query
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
                });

            var paginated = await PaginatedList<SystemAuditLogViewModel>.CreateAsync(
                orderedProjected,
                page,
                pageSize);

            return new AdminAuditLogsViewModel
            {
                SearchQuery = search?.Trim() ?? string.Empty,
                SelectedRole = string.IsNullOrWhiteSpace(role) ? "All" : role.Trim(),
                SelectedSeverity = string.IsNullOrWhiteSpace(severity) ? "All" : severity.Trim(),
                TotalLogs = totalLogs,
                InfoCount = infoCount,
                WarningCount = warningCount,
                CriticalCount = criticalCount,
                PaginatedLogs = paginated,
                AuditLogs = paginated.ToList()
            };
        }

        // Exports ALL matching filtered audit logs (not limited to current page) with UTF-8 BOM + OWASP CSV neutralization
        public async Task<(byte[] Content, string FileName)> ExportAuditLogsCsvAsync(
            string? role = null,
            string? severity = null,
            string? search = null)
        {
            var logs = await BuildFilteredAuditLogsQuery(role, severity, search)
                .OrderByDescending(a => a.Timestamp)
                .ToListAsync();

            var builder = new CsvDocumentBuilder()
                .WithHeaders("Timestamp", "Action", "Performed By", "Role", "Target Entity", "Severity");

            foreach (var log in logs)
            {
                builder.AddRow(
                    log.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    log.Action,
                    log.PerformedBy,
                    log.Role,
                    log.TargetEntity,
                    log.Severity);
            }

            var fileName = $"SIMS_AuditLogs_{DateTime.UtcNow:yyyyMMdd}.csv";
            return (builder.BuildBytes(), fileName);
        }
    }
}
