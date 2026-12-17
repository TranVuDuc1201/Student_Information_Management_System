
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models.ViewModels;

namespace SIMS.Controllers
{
    public partial class AdminController
    {
        // Member 3 - Create a new course
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCourse(
            CreateCourseInputModel input)
        {
            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = string.Join(" ",
                    ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage));

                return RedirectToAction(
                    nameof(Dashboard), null, "courseAssignments");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.CreateCourseAsync(
                    input, performedBy);

            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(
                nameof(Dashboard), null, "courseAssignments");
        }

        // Member 3 - Update an existing course
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateCourse(
            UpdateCourseInputModel input)
        {
            if (!ModelState.IsValid || input.CourseId == Guid.Empty)
            {
                TempData["ErrorMessage"] =
                    "Invalid course information. Please check your input.";

                return RedirectToAction(
                    nameof(Dashboard), null, "courseAssignments");
            }

            var performedBy = GetAuthenticatedAdminActor();
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return Challenge();
            }

            var (success, message) =
                await _adminService.UpdateCourseAsync(
                    input, performedBy);

            if (success)
            {
                TempData["SuccessMessage"] = message;
            }
            else
            {
                TempData["ErrorMessage"] = message;
            }

            return RedirectToAction(
                nameof(Dashboard), null, "courseAssignments");
        }
    }
}
