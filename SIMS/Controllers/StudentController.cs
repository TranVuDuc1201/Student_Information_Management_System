using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SIMS.Controllers
{
    [Authorize(Roles = "Student")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public partial class StudentController : Controller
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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



        private string? GetUserIdentifier()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? User.Identity?.Name;
        }
    }
}
