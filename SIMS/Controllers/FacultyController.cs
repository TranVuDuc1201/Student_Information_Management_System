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
    [Authorize(Roles = "Faculty")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public class FacultyController : Controller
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
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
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

            return RedirectToAction(nameof(Index), new { courseId = input.CourseId });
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
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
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
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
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

        [HttpGet]
        public async Task<IActionResult> Attendance(Guid? courseId = null, int? sessionNumber = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetAttendanceWorkspaceAsync(facultyEmail, courseId, sessionNumber);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAttendance(SaveAttendanceSessionInputModel input)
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

                TempData["ErrorMessage"] = firstError ?? "Please check the session details and attendance entries.";
                return RedirectToAction(nameof(Attendance), new { courseId = input?.CourseId, sessionNumber = input?.SessionNumber });
            }

            var (success, message) = await _facultyService.SaveAttendanceSessionAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Attendance), new { courseId = input.CourseId, sessionNumber = input.SessionNumber });
        }

        [HttpGet]
        public async Task<IActionResult> ExportAttendanceCsv(Guid courseId)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _facultyService.ExportCourseAttendanceCsvAsync(facultyEmail, courseId);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (UnauthorizedAccessException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Attendance));
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Rosters(Guid? courseId = null, string? standing = null, string? search = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetStudentRosterAsync(facultyEmail, courseId, standing, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendStudentMessage(SendStudentMessageInputModel input)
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

                TempData["ErrorMessage"] = firstError ?? "Please complete all required message fields.";
                return RedirectToAction(nameof(Rosters), new { courseId = input?.ReturnCourseId });
            }

            var (success, message) = await _facultyService.SendDirectStudentMessageAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Rosters), new { courseId = input.ReturnCourseId });
        }

        [HttpGet]
        public async Task<IActionResult> ExportRosterCsv(Guid? courseId = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _facultyService.ExportRosterCsvAsync(facultyEmail, courseId);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (UnauthorizedAccessException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Rosters));
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Advising(string? status = null, string? priority = null, string? category = null, string? search = null)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetAdvisingRequestsAsync(facultyEmail, status, priority, category, search);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RespondAdvising(RespondAdvisingTicketInputModel input)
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

                TempData["ErrorMessage"] = firstError ?? "Please complete your response message and select a valid status.";
                return RedirectToAction(nameof(Advising), new { status = input?.ReturnStatusFilter });
            }

            var (success, message) = await _facultyService.RespondToAdvisingTicketAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Advising), new { status = input.ReturnStatusFilter });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTicketStatus(UpdateAdvisingStatusInputModel input)
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = "Invalid status update request.";
                return RedirectToAction(nameof(Advising), new { status = input?.ReturnStatusFilter });
            }

            var (success, message) = await _facultyService.QuickUpdateTicketStatusAsync(facultyEmail, input);
            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(nameof(Advising), new { status = input.ReturnStatusFilter });
        }

        [HttpGet]
        public async Task<IActionResult> ExportAdvisingCsv()
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _facultyService.ExportAdvisingCsvAsync(facultyEmail);
                return File(content, "text/csv; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Settings(string tab = "profile")
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var data = await _facultyService.GetAccountSettingsAsync(facultyEmail, tab);
                return View(data);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(UpdateFacultyProfileInputModel input)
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

                TempData["ErrorMessage"] = firstError ?? "Please check your profile details and try again.";
                return RedirectToAction(nameof(Settings), new { tab = "profile" });
            }

            var (success, message, updatedEmail, updatedFacultyName) = await _facultyService.UpdateFacultyProfileAsync(facultyEmail, input);
            if (success && !string.IsNullOrWhiteSpace(updatedEmail) && !string.IsNullOrWhiteSpace(updatedFacultyName))
            {
                // Re-issue ASP.NET Core authentication cookie with refreshed Faculty claims
                var currentAuth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                bool isPersistent = currentAuth.Properties?.IsPersistent ?? false;

                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, updatedEmail),
                    new Claim(ClaimTypes.Email, updatedEmail),
                    new Claim(ClaimTypes.Name, updatedFacultyName),
                    new Claim(ClaimTypes.Role, "Faculty")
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
        public async Task<IActionResult> ChangePassword(ChangeFacultyPasswordInputModel input)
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

                TempData["ErrorMessage"] = firstError ?? "Please check your password fields and try again.";
                return RedirectToAction(nameof(Settings), new { tab = "security" });
            }

            var (success, message) = await _facultyService.ChangeFacultyPasswordAsync(facultyEmail, input);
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

        [HttpGet]
        public async Task<IActionResult> ExportAccountData()
        {
            var facultyEmail = GetFacultyIdentifier();
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                return RedirectToAction("Login", "Auth");
            }

            try
            {
                var (content, fileName) = await _facultyService.ExportFacultyAccountDataJsonAsync(facultyEmail);
                return File(content, "application/json; charset=utf-8", fileName);
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Faculty profile could not be found in the system.";
                return RedirectToAction("Logout", "Auth");
            }
        }

        private string? GetFacultyIdentifier()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? User.Identity?.Name;
        }
    }
}
