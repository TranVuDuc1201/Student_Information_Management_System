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

    }
}
