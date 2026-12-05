
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

            var (success, message) =
                await _adminService.CreateStudentAsync(input);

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

            var (success, message) =
                await _adminService.UpdateStudentAsync(
                    input,
                    User.Identity?.Name ?? "System Administrator");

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

            var (success, message) =
                await _adminService.UpdateFacultyAsync(
                    input,
                    User.Identity?.Name ?? "System Administrator");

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
            AdminDashboardViewModel model)
        {
            if (model?.NewFaculty == null ||
                string.IsNullOrWhiteSpace(model.NewFaculty.FacultyName) ||
                string.IsNullOrWhiteSpace(model.NewFaculty.Email))
            {
                TempData["ErrorMessage"] =
                    "Faculty Name and Institutional Email are required.";

                return RedirectToAction("Dashboard");
            }

            var (success, message) =
                await _adminService.CreateFacultyAsync(model.NewFaculty);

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
            var (success, message) =
                await _adminService.AssignCourseToFacultyAsync(input);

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
            var success =
                await _adminService.DeleteStudentAsync(id);

            if (success)
            {
                TempData["SuccessMessage"] =
                    "Student record has been archived.";
            }

            return RedirectToAction("Dashboard");
        }
    }
}
