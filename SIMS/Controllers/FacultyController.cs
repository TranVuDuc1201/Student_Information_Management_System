using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Controllers
{
    [Authorize(Roles = "Faculty")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public partial class FacultyController : Controller
    {
        private readonly IFacultyService _facultyService;

        public FacultyController(IFacultyService facultyService)
        {
            _facultyService = facultyService ?? throw new ArgumentNullException(nameof(facultyService));
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? courseId = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetGradebookAsync(facultyEmail, courseId);
                return View("Portal", data);
            }
            catch (KeyNotFoundException)
            {
                return await SignOutMissingFacultyAsync();
            }
        }

        [HttpGet]
        public Task<IActionResult> Portal(Guid? courseId = null)
        {
            return Index(courseId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveGrades(SaveGradebookInputModel input)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "One or more grade entries are out of valid bounds.";
                return RedirectToAction(nameof(Index), new { courseId = input?.CourseId });
            }

            var (success, message) = await _facultyService.SaveGradesAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Index), new { courseId = input?.CourseId });
        }

        [HttpGet]
        public async Task<IActionResult> ExportCsv(Guid courseId)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _facultyService.ExportCourseGradebookCsvAsync(facultyEmail, courseId);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (UnauthorizedAccessException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (KeyNotFoundException)
            {
                return await SignOutMissingFacultyAsync();
            }
        }

        [HttpGet]
        public async Task<IActionResult> Courses(string? search = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetAssignedCoursesAsync(facultyEmail, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                return await SignOutMissingFacultyAsync();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateCourseLogistics(UpdateCourseLogisticsInputModel input)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please enter a valid schedule time and room location.";
                return RedirectToAction(nameof(Courses));
            }

            var (success, message) = await _facultyService.UpdateCourseLogisticsAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Courses));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendAnnouncement(SendCourseAnnouncementInputModel input)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please complete all required announcement fields.";
                return RedirectToAction(nameof(Courses));
            }

            var (success, message) = await _facultyService.SendCourseAnnouncementAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Courses));
        }



        private async Task<IActionResult> SignOutMissingFacultyAsync()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
            return RedirectToAction("Login", "Auth");
        }

        private string? GetFacultyIdentifier()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? User.Identity?.Name;
        }
    }
}
