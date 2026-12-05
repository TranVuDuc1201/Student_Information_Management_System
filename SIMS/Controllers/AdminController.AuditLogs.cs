
using System;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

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
                    EscapeAuditCsvField(
                        log.Timestamp.ToString(
                            "yyyy-MM-dd HH:mm:ss",
                            CultureInfo.InvariantCulture)),
                    EscapeAuditCsvField(log.Action),
                    EscapeAuditCsvField(log.PerformedBy),
                    EscapeAuditCsvField(log.Role),
                    EscapeAuditCsvField(log.TargetEntity),
                    EscapeAuditCsvField(log.Severity)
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

        // Temporary CSV escaping for Audit Logs.
        // Replace with the shared CsvExportHelper after integration.
        private static string EscapeAuditCsvField(string? value)
        {
            value ??= string.Empty;

            var trimmed = value.TrimStart();

            // Prevent spreadsheet formula injection
            if (value.StartsWith("\t") ||
                value.StartsWith("\r") ||
                value.StartsWith("\n") ||
                trimmed.StartsWith("=") ||
                trimmed.StartsWith("+") ||
                trimmed.StartsWith("-") ||
                trimmed.StartsWith("@"))
            {
                value = "'" + value;
            }

            // Escape quotation marks and CSV delimiters
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
