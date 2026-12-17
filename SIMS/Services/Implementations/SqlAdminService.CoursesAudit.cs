
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        // Create a new course
        public async Task<(bool Success, string Message)> CreateCourseAsync(
            CreateCourseInputModel input, string performedBy)
        {
            return await SaveCourseAsync(input, null, performedBy);
        }

        // Update an existing course
        public async Task<(bool Success, string Message)> UpdateCourseAsync(
            UpdateCourseInputModel input, string performedBy)
        {
            if (input.CourseId == Guid.Empty)
            {
                return (false, "Invalid course ID.");
            }

            return await SaveCourseAsync(
                input, input.CourseId, performedBy);
        }

        // Shared validation and persistence logic
        private async Task<(bool Success, string Message)> SaveCourseAsync(
            CreateCourseInputModel input,
            Guid? courseId,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(input.CourseCode) ||
                string.IsNullOrWhiteSpace(input.CourseName))
            {
                return (false, "Course code and name are required.");
            }

            if (string.IsNullOrWhiteSpace(input.ScheduleTime))
            {
                return (false, "Schedule time is required.");
            }

            if (string.IsNullOrWhiteSpace(input.Room))
            {
                return (false, "Room is required.");
            }

            var courseCode = input.CourseCode.Trim().ToUpperInvariant();
            var courseName = input.CourseName.Trim();
            var semester = string.IsNullOrWhiteSpace(input.Semester) ? "Semester 1" : input.Semester.Trim();
            var scheduleTime = input.ScheduleTime.Trim();
            var room = input.Room.Trim();

            if (courseCode.Length < 2 || courseCode.Length > 20)
            {
                return (false, "Course code must be between 2 and 20 characters.");
            }

            if (courseName.Length > 200 ||
                semester.Length > 50 ||
                scheduleTime.Length > 100 ||
                room.Length > 100)
            {
                return (false, "Course information exceeds the allowed length.");
            }

            if (input.Credits < 1 || input.Credits > 6)
            {
                return (false, "Credits must be between 1 and 6.");
            }

            if (!ScheduleParser.Parse(scheduleTime).IsParsed)
            {
                return (false, "Invalid schedule format. Please use a format like 'Mon, Wed (09:00 - 11:30)'.");
            }

            // Check duplicate course code
            var exists = await _context.Courses.AnyAsync(c =>
                c.CourseCode.ToUpper() == courseCode &&
                (!courseId.HasValue || c.CourseId != courseId.Value));

            if (exists)
            {
                return (false, $"Course code {courseCode} already exists.");
            }

            // Validate faculty assignment
            if (input.FacultyId.HasValue)
            {
                var facultyExists = await _context.Faculties.AnyAsync(
                    f => f.FacultyId == input.FacultyId.Value);

                if (!facultyExists)
                {
                    return (false, "Selected faculty member was not found.");
                }
            }

            Course course;
            bool isNew = !courseId.HasValue;

            if (isNew)
            {
                course = new Course
                {
                    CourseId = Guid.NewGuid()
                };
            }
            else
            {
                var existingCourse = await _context.Courses.FindAsync(
                    courseId!.Value);

                if (existingCourse == null)
                {
                    return (false, "Course not found.");
                }

                course = existingCourse;
            }

            bool creditsChanged = !isNew && course.Credits != input.Credits;

            course.CourseCode = courseCode;
            course.CourseName = courseName;
            course.Semester = semester;
            course.Credits = input.Credits;
            course.ScheduleTime = scheduleTime;
            course.Room = room;
            course.FacultyId = input.FacultyId;

            if (isNew)
            {
                await _context.Courses.AddAsync(course);
            }
            else if (creditsChanged)
            {
                // Recalculate GPA and SemesterGpaHistories for all students with Submitted enrollments in this course
                var affectedStudentIds = await _context.Enrollments
                    .AsNoTracking()
                    .Where(e => e.CourseId == course.CourseId
                        && e.Status == "Submitted"
                        && e.TotalScore != null)
                    .Select(e => e.StudentId)
                    .Distinct()
                    .ToListAsync();

                if (affectedStudentIds.Count > 0)
                {
                    await GpaRecalculationHelper.RecalculateStudentGpaAndHistoryAsync(_context, affectedStudentIds);
                }
            }

            // Record administrative activity
            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                isNew ? "New Course Created" : "Course Updated",
                string.IsNullOrWhiteSpace(performedBy) ? "System Administrator" : performedBy,
                "Admin",
                $"Course: {course.CourseCode}",
                targetUserId: course.FacultyId));
            await _context.SaveChangesAsync();

            return (true, isNew
                ? $"Course {courseCode} created successfully!"
                : $"Course {courseCode} updated successfully!");
        }
    }
}
