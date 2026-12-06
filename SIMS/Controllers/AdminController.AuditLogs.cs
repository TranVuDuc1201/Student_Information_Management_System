
using System;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using SIMS.Services.Helpers;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        // Member 3 - Audit Logs page
        [HttpGet]
        public async Task<IActionResult> AuditLogs(
            string? role = null,
            string? severity = null,
            string? search = null)
        {
            var model = await _adminService.GetAuditLogsAsync(
                role, severity, search);

            model.AdminName = User.Identity?.Name
                ?? "System Administrator";

            return View("AuditLogs", model);
        }

        // Member 3 - Export filtered audit logs
        [HttpGet]
        public async Task<IActionResult> ExportAuditCsv(
            string? role = null,
            string? severity = null,
            string? search = null)
        {
            var model = await _adminService.GetAuditLogsAsync(
                role, severity, search);

            var csv = new StringBuilder();

            csv.AppendLine(
                "Timestamp,Action,Performed By,Role,Target Entity,Severity");

            foreach (var log in model.AuditLogs)
            {
                csv.AppendLine(string.Join(",",
                    EscapeAuditField(
                        log.Timestamp.ToString(
                            "yyyy-MM-dd HH:mm:ss",
                            CultureInfo.InvariantCulture)),
                    EscapeAuditField(log.Action),
                    EscapeAuditField(log.PerformedBy),
                    EscapeAuditField(log.Role),
                    EscapeAuditField(log.TargetEntity),
                    EscapeAuditField(log.Severity)
                ));
            }

            // UTF-8 BOM for Microsoft Excel
            var encoding = new UTF8Encoding(true);

            var bytes = encoding.GetPreamble()
                .Concat(encoding.GetBytes(csv.ToString()))
                .ToArray();

            var fileName =
                $"SIMS_AuditLogs_{DateTime.UtcNow:yyyyMMdd}.csv";

            return File(
                bytes,
                "text/csv; charset=utf-8",
                fileName);
        }

        // Preserve additional protection for leading whitespace
        // and line feeds, then use the shared CSV helper.
        private static string EscapeAuditField(string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                var trimmed = value.TrimStart();

                if (value[0] == '\n' ||
                    (trimmed.Length > 0 &&
                     char.IsWhiteSpace(value[0]) &&
                     (trimmed[0] is '=' or '+' or '-' or '@')))
                {
                    value = "'" + value;
                }
            }

            return CsvExportHelper.EscapeCsvField(value);
        }
    }
}
