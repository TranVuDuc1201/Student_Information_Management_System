
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Controllers
{
    [Authorize(Roles = "SystemAdmin")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public partial class AdminController : Controller
    {
        private readonly IAdminService _adminService;

        public AdminController(IAdminService adminService)
        {
            _adminService = adminService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search = null,
            string? program = null,
            string? status = null)
        {
            var data = await _adminService.GetDashboardDataAsync(
                search, program, status);

            if (!string.IsNullOrWhiteSpace(User.Identity?.Name))
            {
                data.AdminName = User.Identity.Name;
            }

            return View("Dashboard", data);
        }

        [HttpGet]
        public async Task<IActionResult> Dashboard(
            string? search = null,
            string? program = null,
            string? status = null)
        {
            var data = await _adminService.GetDashboardDataAsync(
                search, program, status);

            if (!string.IsNullOrWhiteSpace(User.Identity?.Name))
            {
                data.AdminName = User.Identity.Name;
            }

            return View(data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateStudent(
            [Bind(Prefix = "NewStudent")] CreateStudentInputModel input)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = UserInputError();

                return RedirectToAction("Dashboard");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.CreateStudentAsync(input, performedBy);

            TempData[success ? "SuccessMessage" : "ErrorMessage"] =
                message;

            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStudent(
            UpdateStudentInputModel input)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = UserInputError();

                return RedirectToAction("Dashboard");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.UpdateStudentAsync(input, performedBy);

            TempData[success ? "SuccessMessage" : "ErrorMessage"] =
                message;

            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFaculty(
            UpdateFacultyInputModel input)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = UserInputError();

                return RedirectToAction("Dashboard");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.UpdateFacultyAsync(input, performedBy);

            TempData[success ? "SuccessMessage" : "ErrorMessage"] =
                message;

            return RedirectToAction("Dashboard");
        }

        private string UserInputError()
        {
            return string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage)
                    ? "Invalid input."
                    : e.ErrorMessage));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateFaculty(
            [Bind(Prefix = "NewFaculty")] CreateFacultyInputModel input)
        {
            if (input == null || !ModelState.IsValid)
            {
                TempData["ErrorMessage"] = UserInputError();
                return RedirectToAction("Dashboard");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.CreateFacultyAsync(input, performedBy);

            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignCourse(
            AssignCourseInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.AssignCourseToFacultyAsync(input, performedBy);

            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteStudent(Guid id)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var success =
                await _adminService.DeleteStudentAsync(id, performedBy);

            if (success)
            {
                TempData["SuccessMessage"] =
                    "Student record has been archived (academic history preserved and login disabled).";
            }
            else
            {
                TempData["ErrorMessage"] =
                    "Student record could not be found or archived.";
            }

            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("AuthPolicy")]
        public async Task<IActionResult> ResetStudentPassword(Guid id, string newPassword, string confirmPassword)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (string.IsNullOrEmpty(newPassword) || !string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                TempData["ErrorMessage"] = "New password and confirmation password must match.";
                return RedirectToAction("Dashboard");
            }

            var (success, message) = await _adminService.ResetStudentPasswordAsync(id, newPassword, performedBy);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("AuthPolicy")]
        public async Task<IActionResult> ResetFacultyPassword(Guid facultyId, string newPassword, string confirmPassword)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (string.IsNullOrEmpty(newPassword) || !string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                TempData["ErrorMessage"] = "New password and confirmation password must match.";
                return RedirectToAction("Dashboard");
            }

            var (success, message) = await _adminService.ResetFacultyPasswordAsync(facultyId, newPassword, performedBy);
            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;
            return RedirectToAction("Dashboard");
        }
    }
}
