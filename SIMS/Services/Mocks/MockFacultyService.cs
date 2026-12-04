using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Mocks
{
    public class MockFacultyService : IFacultyService
    {
        public Task<FacultyGradebookViewModel> GetGradebookAsync(string facultyEmail, Guid? courseId = null)
        {
            var vm = new FacultyGradebookViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture",
                AssignedCoursesCount = 0,
                PendingAdvisingCount = 0,
                AssignedCourses = new List<FacultyCourseOptionViewModel>(),
                StudentGrades = new List<FacultyStudentGradeRowViewModel>()
            };

            return Task.FromResult(vm);
        }

        public Task<(bool Success, string Message)> SaveGradesAsync(string facultyEmail, SaveGradebookInputModel input)
        {
            return Task.FromResult((true, "Grades saved successfully."));
        }

        public Task<(byte[] Content, string FileName)> ExportCourseGradebookCsvAsync(string facultyEmail, Guid courseId)
        {
            var bytes = Encoding.UTF8.GetBytes("Student Code,Student Name,Total,Letter Grade\n");
            return Task.FromResult((bytes, $"SIMS_Gradebook_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<FacultyCoursesViewModel> GetAssignedCoursesAsync(string facultyEmail, string? searchQuery = null)
        {
            return Task.FromResult(new FacultyCoursesViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture",
                SearchQuery = searchQuery ?? string.Empty
            });
        }

        public Task<(bool Success, string Message)> UpdateCourseLogisticsAsync(string facultyEmail, UpdateCourseLogisticsInputModel input)
        {
            return Task.FromResult((true, "Course logistics updated."));
        }

        public Task<(bool Success, string Message)> SendCourseAnnouncementAsync(string facultyEmail, SendCourseAnnouncementInputModel input)
        {
            return Task.FromResult((true, "Announcement broadcast."));
        }
    }
}
