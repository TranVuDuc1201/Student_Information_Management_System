using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;
using System;
using Microsoft.AspNetCore.RateLimiting;

using System.Threading.Tasks;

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
                return RedirectToAuthenticatedPortal();
            }

            var model = new LoginViewModel
            {
                ReturnUrl = returnUrl,
                Role = UserRoleType.Academic, // Default selected role: Academic
                ErrorMessage = TempData["ErrorMessage"] as string
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("AuthPolicy")]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _authService.AuthenticateAsync(model);
            if (result.Success)
            {
                await AuthCookieHelper.SignInAsync(
                    HttpContext,
                    result.Identifier,
                    result.FullName,
                    result.Role,
                    model.RememberMe,
                    result.Email,
                    result.SecurityStamp);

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
                return RedirectToAuthenticatedPortal();
            }

            return View(new RegisterViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("AuthPolicy")]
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

        [HttpGet("/Auth/Logout")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult LogoutMethodNotAllowed()
        {
            Response.Headers.Allow = "POST";
            return StatusCode(StatusCodes.Status405MethodNotAllowed);
        }

        [HttpPost("/Auth/Logout")]
        [ValidateAntiForgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Logout()
        {
            // Sign out from cookie authentication (expires the ASP.NET Core auth cookie)
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            // Set anti-cache headers to prevent browser back-button caching
            Response.Headers.Append("Cache-Control", "no-cache, no-store, must-revalidate");
            Response.Headers.Append("Pragma", "no-cache");
            Response.Headers.Append("Expires", "0");

            TempData["SuccessMessage"] = "You have been signed out successfully.";
            return RedirectToAction("Login", "Auth");
        }

        private IActionResult RedirectToAuthenticatedPortal()
        {
            if (User.IsInRole("SystemAdmin") || User.IsInRole("Admin")) return RedirectToAction("Index", "Admin");
            if (User.IsInRole("Faculty")) return RedirectToAction("Index", "Faculty");
            return RedirectToAction("Index", "Student");
        }
    }
}
