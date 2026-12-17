using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        [HttpGet]
        [Authorize(Roles = "SystemAdmin")]
        public async Task<IActionResult> SupportTickets(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null)
        {
            var model = await _adminService.GetGeneralSupportTicketsAsync(
                status, category, priority, search);

            model.AdminName = GetAuthenticatedAdminDisplayName();

            return View("SupportTickets", model);
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RespondSupportTicket(AdminRespondSupportTicketInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (input == null || !ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please enter a valid response message and status.";
                return RedirectToAction(nameof(SupportTickets), new
                {
                    status = input?.ReturnStatusFilter,
                    category = input?.ReturnCategoryFilter,
                    priority = input?.ReturnPriorityFilter,
                    search = input?.ReturnSearchQuery
                });
            }

            var (success, message) = await _adminService.RespondToGeneralSupportTicketAsync(input, performedBy);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;

            return RedirectToAction(nameof(SupportTickets), new
            {
                status = input.ReturnStatusFilter,
                category = input.ReturnCategoryFilter,
                priority = input.ReturnPriorityFilter,
                search = input.ReturnSearchQuery
            });
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSupportTicketStatus(AdminUpdateSupportTicketStatusInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (input == null || !ModelState.IsValid)
            {
                TempData["ErrorMessage"] = "Invalid status update request.";
                return RedirectToAction(nameof(SupportTickets), new
                {
                    status = input?.ReturnStatusFilter,
                    category = input?.ReturnCategoryFilter,
                    priority = input?.ReturnPriorityFilter,
                    search = input?.ReturnSearchQuery
                });
            }

            var (success, message) = await _adminService.UpdateGeneralSupportTicketStatusAsync(input, performedBy);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;

            return RedirectToAction(nameof(SupportTickets), new
            {
                status = input.ReturnStatusFilter,
                category = input.ReturnCategoryFilter,
                priority = input.ReturnPriorityFilter,
                search = input.ReturnSearchQuery
            });
        }

        [HttpGet]
        [Authorize(Roles = "SystemAdmin")]
        public async Task<IActionResult> ExportSupportTicketsCsv(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null)
        {
            var (bytes, fileName) = await _adminService.ExportGeneralSupportTicketsCsvAsync(
                status, category, priority, search);

            return File(bytes, "text/csv; charset=utf-8", fileName);
        }
    }
}
