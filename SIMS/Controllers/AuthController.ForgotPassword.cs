
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Data;
using SIMS.Models.Entities;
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
        public async Task<IActionResult> ForgotPassword(
            ForgotPasswordViewModel model,
            [FromServices] SimsDbContext context)
        {
            // Validate user input
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var identifier = model.Identifier.Trim();

            if (string.IsNullOrWhiteSpace(identifier))
            {
                ModelState.AddModelError(
                    nameof(model.Identifier),
                    "Please enter your account identifier.");

                return View(model);
            }

            // Record password recovery request
            // Do not disclose whether the account exists
            var audit = new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Password Reset Requested",
                PerformedBy = "Anonymous",
                Role = "Anonymous",
                TargetEntity = identifier,
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            };

            await context.AuditLogs.AddAsync(audit);
            await context.SaveChangesAsync();

            // Generic response to prevent account enumeration
            TempData["PasswordResetMessage"] =
                "Your recovery request has been recorded. " +
                "If you have an account, please contact the system " +
                "administrator to verify your identity and recover access.";

            return RedirectToAction(nameof(ForgotPassword));
        }
    }
}
