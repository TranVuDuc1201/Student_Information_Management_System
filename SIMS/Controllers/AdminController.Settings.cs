
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        // Member 3 - Task 3.3: Admin Settings
        [HttpGet]
        public async Task<IActionResult> Settings()
        {
            var adminEmail = GetAuthenticatedAdminEmail();

            if (string.IsNullOrWhiteSpace(adminEmail))
            {
                return Challenge();
            }

            var model = await _adminService
                .GetAdminSettingsAsync(adminEmail);

            if (model == null)
            {
                return NotFound();
            }

            ViewData["ActiveMenu"] = "Settings";

            return View("Settings", model);
        }

        // Change administrator password
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("AuthPolicy")]
        public async Task<IActionResult> ChangePassword(
            ChangeAdminPasswordInputModel input)
        {
            var adminEmail = GetAuthenticatedAdminEmail();

            if (string.IsNullOrWhiteSpace(adminEmail))
            {
                return Challenge();
            }

            // Validate password input
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .Where(e => !string.IsNullOrWhiteSpace(e));

                TempData["ErrorMessage"] =
                    string.Join(" ", errors);

                return RedirectToAction(nameof(Settings));
            }

            // Update password using Admin Service
            var result = await _adminService
                .ChangeAdminPasswordAsync(adminEmail, input);

            if (result.Success)
            {
                if (!string.IsNullOrWhiteSpace(result.NewSecurityStamp))
                {
                    var currentAuth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    bool isPersistent = currentAuth.Properties?.IsPersistent ?? false;

                    await AuthCookieHelper.SignInAsync(
                        HttpContext,
                        adminEmail,
                        User.Identity?.Name ?? adminEmail,
                        "SystemAdmin",
                        isPersistent,
                        User.FindFirstValue(ClaimTypes.Email),
                        result.NewSecurityStamp);
                }

                TempData["SuccessMessage"] = result.Message;
            }
            else
            {
                TempData["ErrorMessage"] = result.Message;
            }

            return RedirectToAction(nameof(Settings));
        }

        // Resolve the authenticated administrator
        private string GetAuthenticatedAdminEmail()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? string.Empty;
        }
    }
}
