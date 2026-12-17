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
    public partial class FacultyController
    {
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
                return await SignOutMissingFacultyAsync();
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

            return RedirectToAction(nameof(Advising), new { status = input?.ReturnStatusFilter });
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

            return RedirectToAction(nameof(Advising), new { status = input?.ReturnStatusFilter });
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
                return await SignOutMissingFacultyAsync();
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
                return await SignOutMissingFacultyAsync();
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

                var persistentIdentifier = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? updatedEmail;
                var currentSecurityStamp = User.FindFirstValue(AuthCookieHelper.SecurityStampClaimType);
                await AuthCookieHelper.SignInAsync(
                    HttpContext,
                    persistentIdentifier,
                    updatedFacultyName,
                    "Faculty",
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

            var (success, message, newSecurityStamp) = await _facultyService.ChangeFacultyPasswordAsync(facultyEmail, input);
            if (success)
            {
                if (!string.IsNullOrWhiteSpace(newSecurityStamp))
                {
                    var currentAuth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    bool isPersistent = currentAuth.Properties?.IsPersistent ?? false;

                    await AuthCookieHelper.SignInAsync(
                        HttpContext,
                        facultyEmail,
                        User.Identity?.Name ?? facultyEmail,
                        "Faculty",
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
                return await SignOutMissingFacultyAsync();
            }
        }
    }
}
