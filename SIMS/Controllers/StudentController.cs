using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Controllers
{
    [Authorize(Roles = "Student")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public class StudentController : Controller
    {
        private readonly IStudentService _studentService;

        public StudentController(IStudentService studentService)
        {
            _studentService = studentService ?? throw new ArgumentNullException(nameof(studentService));
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetDashboardDataAsync(userIdentifier);
                return View("Dashboard", data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetDashboardDataAsync(userIdentifier);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Courses(string? search)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentCoursesAsync(userIdentifier, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EnrollCourse(Guid courseId)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            var (success, message) = await _studentService.EnrollCourseAsync(userIdentifier, courseId);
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
        public async Task<IActionResult> DropCourse(Guid enrollmentId)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            var (success, message) = await _studentService.DropCourseAsync(userIdentifier, enrollmentId);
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

        [HttpGet]
        public async Task<IActionResult> Grades(string? status, string? search)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentGradesAsync(userIdentifier, status, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Transcript()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentGradesAsync(userIdentifier, statusFilter: "All", searchQuery: null);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportGradesCsv()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _studentService.ExportGradesCsvAsync(userIdentifier);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Schedule()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentScheduleAsync(userIdentifier);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportScheduleIcs()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _studentService.ExportScheduleIcsAsync(userIdentifier);
                return File(content, "text/calendar; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Attendance(Guid? courseId, string? status, string? search)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentAttendanceAsync(userIdentifier, courseId, status, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportAttendanceCsv()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _studentService.ExportAttendanceCsvAsync(userIdentifier);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Settings(string tab = "profile")
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetAccountSettingsAsync(userIdentifier, tab);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(UpdateProfileInputModel input)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please check your profile details and try again.";
                return RedirectToAction(nameof(Settings), new { tab = "profile" });
            }

            var (success, message, updatedEmail, updatedFullName) = await _studentService.UpdateStudentProfileAsync(userIdentifier, input);
            if (success && !string.IsNullOrWhiteSpace(updatedEmail) && !string.IsNullOrWhiteSpace(updatedFullName))
            {
                var currentAuth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                bool isPersistent = currentAuth.Properties?.IsPersistent ?? false;

                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, updatedEmail),
                    new Claim(ClaimTypes.Email, updatedEmail),
                    new Claim(ClaimTypes.Name, updatedFullName),
                    new Claim(ClaimTypes.Role, "Student")
                };

                var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                var authProperties = new AuthenticationProperties
                {
                    IsPersistent = isPersistent,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(60)
                };

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(claimsIdentity),
                    authProperties);

                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Settings), new { tab = "profile" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordInputModel input)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please check your password fields and try again.";
                return RedirectToAction(nameof(Settings), new { tab = "security" });
            }

            var (success, message) = await _studentService.ChangeStudentPasswordAsync(userIdentifier, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Settings), new { tab = "security" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkNotificationsRead(bool returnToDashboard = false)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            var markedCount = await _studentService.MarkAllNotificationsReadAsync(userIdentifier);
            TempData["SuccessMessage"] = markedCount > 0
                ? $"Marked {markedCount} {(markedCount == 1 ? "notification" : "notifications")} as read."
                : "All notifications are already read.";

            if (returnToDashboard)
            {
                return RedirectToAction(nameof(Index));
            }

            return RedirectToAction(nameof(Settings), new { tab = "notifications" });
        }

        [HttpGet]
        public async Task<IActionResult> ExportPersonalData()
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _studentService.ExportPersonalDataJsonAsync(userIdentifier);
                return File(content, "application/json; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Help(string? status, string? search)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _studentService.GetStudentHelpAsync(userIdentifier, status, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTicket(CreateSupportTicketInputModel input)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                TempData["ErrorMessage"] = firstError ?? "Please check your request details and try again.";
                return RedirectToAction(nameof(Help));
            }

            var (success, message) = await _studentService.CreateSupportTicketAsync(userIdentifier, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Help));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CloseTicket(Guid ticketId)
        {
            var userIdentifier = GetUserIdentifier();
            if (string.IsNullOrEmpty(userIdentifier))
            {
                return RedirectToAction("Login", "Auth");
            }

            var (success, message) = await _studentService.CloseSupportTicketAsync(userIdentifier, ticketId);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Help));
        }

        private string? GetUserIdentifier()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? User.Identity?.Name;
        }
    }
}
