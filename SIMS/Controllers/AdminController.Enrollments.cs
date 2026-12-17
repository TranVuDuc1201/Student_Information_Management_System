using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        [HttpGet]
        [Authorize(Roles = "SystemAdmin")]
        public async Task<IActionResult> Enrollments(
            string? viewMode = null,
            Guid? courseId = null,
            Guid? studentId = null,
            string? program = null,
            string? search = null,
            string? semester = null)
        {
            var model = await _adminService.GetEnrollmentWorkspaceAsync(
                viewMode, courseId, studentId, program, search, semester);

            model.AdminName = GetAuthenticatedAdminDisplayName();

            return View("Enrollments", model);
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignStudentCourses(AssignCoursesToStudentsInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (input == null)
            {
                TempData["ErrorMessage"] = "Invalid course assignment request.";
                return RedirectToAction(nameof(Enrollments), new { viewMode = "by-semester" });
            }

            var result = await _adminService.AssignCoursesToStudentsAsync(input, performedBy);
            ApplyAssignmentTempData(result);

            return RedirectToAction(nameof(Enrollments), new
            {
                viewMode = "by-semester",
                semester = input.SelectedSemester,
                studentId = input.FocusStudentId ?? (input.StudentIds?.Count == 1 ? input.StudentIds[0] : (Guid?)null),
                program = input.Program,
                search = input.Search
            });
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignStudentsToCourse(AdminAssignCoursesInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (input == null || !input.CourseId.HasValue || input.CourseId.Value == Guid.Empty)
            {
                TempData["ErrorMessage"] = "Invalid course selection.";
                return RedirectToAction(nameof(Enrollments), new { viewMode = "by-course" });
            }

            var result = await _adminService.AssignStudentsToCourseAsync(
                input.CourseId.Value,
                input.StudentIds ?? new List<Guid>(),
                performedBy);

            ApplyAssignmentTempData(result);

            return RedirectToAction(nameof(Enrollments), new
            {
                viewMode = "by-course",
                courseId = input.CourseId,
                semester = input.Semester,
                program = input.Program,
                search = input.Search
            });
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignCoursesToStudent(AdminAssignCoursesInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            if (input == null || !input.StudentId.HasValue || input.StudentId.Value == Guid.Empty)
            {
                TempData["ErrorMessage"] = "Invalid student selection.";
                return RedirectToAction(nameof(Enrollments), new { viewMode = "by-student" });
            }

            var result = await _adminService.AssignCoursesToStudentAsync(
                input.StudentId.Value,
                input.CourseIds ?? new List<Guid>(),
                performedBy);

            ApplyAssignmentTempData(result);

            return RedirectToAction(nameof(Enrollments), new
            {
                viewMode = "by-student",
                studentId = input.StudentId,
                semester = input.Semester,
                search = input.Search
            });
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UnassignStudentCourse(AdminUnassignEnrollmentInputModel input)
        {
            return UnassignEnrollment(input);
        }

        [HttpPost]
        [Authorize(Roles = "SystemAdmin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UnassignEnrollment(AdminUnassignEnrollmentInputModel input)
        {
            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var targetViewMode = string.Equals(input?.ViewMode, "by-student", StringComparison.OrdinalIgnoreCase)
                ? "by-student"
                : string.Equals(input?.ViewMode, "by-course", StringComparison.OrdinalIgnoreCase)
                    ? "by-course"
                    : "by-semester";

            if (input == null || !ModelState.IsValid || input.EnrollmentId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "Invalid enrollment record selected for removal.";
                return RedirectToAction(nameof(Enrollments), new
                {
                    viewMode = targetViewMode,
                    courseId = input?.CourseId,
                    studentId = input?.StudentId,
                    semester = input?.Semester,
                    program = input?.Program,
                    search = input?.Search
                });
            }

            var (success, message) = await _adminService.UnassignEnrollmentAsync(
                input.EnrollmentId,
                performedBy);

            TempData[success ? "SuccessMessage" : "ErrorMessage"] = message;

            return RedirectToAction(nameof(Enrollments), new
            {
                viewMode = targetViewMode,
                courseId = input.CourseId,
                studentId = input.StudentId,
                semester = input.Semester,
                program = input.Program,
                search = input.Search
            });
        }

        private void ApplyAssignmentTempData(AdminEnrollmentOperationResult result)
        {
            if (result.Success && result.HasSkipped)
            {
                var skippedSummary = string.Join(" | ", result.SkippedItems
                    .Take(5)
                    .Select(s => $"{s.TargetLabel}: {s.Reason}"));
                var moreSuffix = result.SkippedItems.Count > 5
                    ? $" (+{result.SkippedItems.Count - 5} more)"
                    : string.Empty;

                TempData["SuccessMessage"] = result.Message;
                TempData["WarningMessage"] = $"Skipped ({result.SkippedItems.Count}): {skippedSummary}{moreSuffix}";
            }
            else if (result.Success)
            {
                TempData["SuccessMessage"] = result.Message;
            }
            else
            {
                if (result.HasSkipped && result.SkippedItems.Count > 1)
                {
                    var skippedSummary = string.Join(" | ", result.SkippedItems
                        .Take(5)
                        .Select(s => $"{s.TargetLabel}: {s.Reason}"));
                    TempData["ErrorMessage"] = $"{result.Message} Details: {skippedSummary}";
                }
                else
                {
                    TempData["ErrorMessage"] = result.Message;
                }
            }
        }

        private string GetAuthenticatedAdminActor()
        {
            var name = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name;
            var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(email)
                && !string.Equals(name.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return $"{name.Trim()} ({email.Trim()})";
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                return name.Trim();
            }

            if (!string.IsNullOrWhiteSpace(email))
            {
                return email.Trim();
            }

            return string.Empty;
        }

        private string GetAuthenticatedAdminDisplayName()
        {
            return User.FindFirstValue(ClaimTypes.Name)
                ?? User.Identity?.Name
                ?? User.FindFirstValue(ClaimTypes.Email)
                ?? User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? string.Empty;
        }
    }
}
