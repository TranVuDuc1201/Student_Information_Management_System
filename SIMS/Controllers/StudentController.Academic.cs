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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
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
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                TempData["ErrorMessage"] = "Student profile could not be found in the system.";
                return RedirectToAction("Login", "Auth");
            }
        }

    }
}
