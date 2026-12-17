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
    public partial class StudentController
    {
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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

                var canonicalIdentifier = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? updatedEmail;
                var currentSecurityStamp = User.FindFirstValue(AuthCookieHelper.SecurityStampClaimType);

                await AuthCookieHelper.SignInAsync(
                    HttpContext,
                    canonicalIdentifier,
                    updatedFullName,
                    "Student",
                    isPersistent,
                    updatedEmail,
                    currentSecurityStamp);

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
        [EnableRateLimiting("AuthPolicy")]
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

            var (success, message, newSecurityStamp) = await _studentService.ChangeStudentPasswordAsync(userIdentifier, input);
            if (success)
            {
                if (!string.IsNullOrWhiteSpace(newSecurityStamp))
                {
                    var currentAuth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    bool isPersistent = currentAuth.Properties?.IsPersistent ?? false;

                    await AuthCookieHelper.SignInAsync(
                        HttpContext,
                        userIdentifier,
                        User.Identity?.Name ?? userIdentifier,
                        "Student",
                        isPersistent,
                        User.FindFirstValue(ClaimTypes.Email),
                        newSecurityStamp);
                }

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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
    }
}
