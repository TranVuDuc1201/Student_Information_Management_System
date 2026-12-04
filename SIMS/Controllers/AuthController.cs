using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Controllers
{
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public partial class AuthController : Controller
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            // If already authenticated, redirect to appropriate portal
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("SystemAdmin") || User.IsInRole("Admin")) return RedirectToAction("Index", "Admin");
                if (User.IsInRole("Faculty")) return RedirectToAction("Index", "Faculty");
                return RedirectToAction("Index", "Student");
            }

            var model = new LoginViewModel
            {
                ReturnUrl = returnUrl,
                Role = UserRoleType.Academic // Default selected role: Academic
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _authService.AuthenticateAsync(model);
            if (result.Success)
            {
                // Create Claims for Cookie Authentication
                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, result.Identifier),
                    new Claim(ClaimTypes.Name, result.FullName),
                    new Claim(ClaimTypes.Role, result.Role)
                };

                if (result.Identifier.Contains('@'))
                {
                    claims.Add(new Claim(ClaimTypes.Email, result.Identifier));
                }

                // Ensure SystemAdmin compatibility
                if (result.Role.Equals("Admin", StringComparison.OrdinalIgnoreCase) || result.Role.Equals("SystemAdmin", StringComparison.OrdinalIgnoreCase))
                {
                    if (!claims.Exists(c => c.Type == ClaimTypes.Role && c.Value == "SystemAdmin"))
                    {
                        claims.Add(new Claim(ClaimTypes.Role, "SystemAdmin"));
                    }
                }

                var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

                var authProperties = new AuthenticationProperties
                {
                    IsPersistent = model.RememberMe,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(60)
                };

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(claimsIdentity),
                    authProperties);

                TempData["SuccessMessage"] = result.Message;

                if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                {
                    return Redirect(model.ReturnUrl);
                }

                return RedirectToAction(result.RedirectAction, result.RedirectController);
            }

            model.ErrorMessage = result.Message;
            return View(model);
        }

        [HttpGet]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Student");
            }

            return View(new RegisterViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _authService.RegisterStudentAsync(model);
            if (result.Success)
            {
                TempData["SuccessMessage"] = result.Message;
                return RedirectToAction("Login", "Auth");
            }

            ModelState.AddModelError(string.Empty, result.Message);
            return View(model);
        }

        [HttpGet]
        [HttpPost]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Logout()
        {
            // Sign out from cookie authentication
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            // Delete the authentication cookie explicitly
            Response.Cookies.Delete(CookieAuthenticationDefaults.AuthenticationScheme);

            // Set anti-cache headers to prevent browser back-button caching
            Response.Headers.Append("Cache-Control", "no-cache, no-store, must-revalidate");
            Response.Headers.Append("Pragma", "no-cache");
            Response.Headers.Append("Expires", "0");

            TempData["SuccessMessage"] = "You have been signed out successfully.";
            return RedirectToAction("Login", "Auth");
        }
    }
}
