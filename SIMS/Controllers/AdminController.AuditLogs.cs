using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        // Member 3 - Audit Logs page (paginated)
        [HttpGet]
        public async Task<IActionResult> AuditLogs(
            string? role = null,
            string? severity = null,
            string? search = null,
            int page = 1)
        {
            var model = await _adminService.GetAuditLogsAsync(
                role, severity, search, page, pageSize: 20);

            model.AdminName = User.Identity?.Name
                ?? "System Administrator";

            return View("AuditLogs", model);
        }

        // Member 3 - Export ALL matching filtered audit logs
        [HttpGet]
        public async Task<IActionResult> ExportAuditCsv(
            string? role = null,
            string? severity = null,
            string? search = null)
        {
            var (bytes, fileName) = await _adminService.ExportAuditLogsCsvAsync(
                role, severity, search);

            return File(
                bytes,
                "text/csv; charset=utf-8",
                fileName);
        }
    }
}
