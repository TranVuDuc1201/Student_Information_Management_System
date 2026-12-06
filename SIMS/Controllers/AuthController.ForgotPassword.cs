
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Models.ViewModels;

namespace SIMS.Controllers
{
    public partial class AuthController
    {
        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordViewModel());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("ForgotPasswordPolicy")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            // Validate user input
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim();

            if (string.IsNullOrWhiteSpace(email))
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "Please enter your email address.");

                return View(model);
            }

            // Record password recovery request via IAuthService (Severity = "Warning")
            // Do not disclose whether the account exists (anti-account enumeration)
            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            await _authService.RecordPasswordResetRequestAsync(email, clientIp);

            // Generic response to prevent account enumeration
            TempData["PasswordResetMessage"] =
                "Your recovery request has been recorded. " +
                "If you have an account, please contact the system " +
                "administrator to verify your identity and recover access.";

            return RedirectToAction(nameof(ForgotPassword));
        }
    }
}
