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

        public Task<FacultyAttendanceViewModel> GetAttendanceWorkspaceAsync(string facultyEmail, Guid? courseId = null, int? sessionNumber = null)
        {
            return Task.FromResult(new FacultyAttendanceViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture"
            });
        }

        public Task<(bool Success, string Message)> SaveAttendanceSessionAsync(string facultyEmail, SaveAttendanceSessionInputModel input)
        {
            return Task.FromResult((true, "Attendance session saved."));
        }

        public Task<(byte[] Content, string FileName)> ExportCourseAttendanceCsvAsync(string facultyEmail, Guid courseId)
        {
            var bytes = Encoding.UTF8.GetBytes("Student Code,Student Name,Attendance Rate (%)\n");
            return Task.FromResult((bytes, $"SIMS_Attendance_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<FacultyRosterViewModel> GetStudentRosterAsync(string facultyEmail, Guid? courseId = null, string? standingFilter = null, string? searchQuery = null)
        {
            return Task.FromResult(new FacultyRosterViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture",
                StandingFilter = standingFilter ?? "All",
                SearchQuery = searchQuery ?? string.Empty
            });
        }

        public Task<(bool Success, string Message)> SendDirectStudentMessageAsync(string facultyEmail, SendStudentMessageInputModel input)
        {
            return Task.FromResult((true, "Message sent."));
        }

        public Task<(byte[] Content, string FileName)> ExportRosterCsvAsync(string facultyEmail, Guid? courseId = null)
        {
            var bytes = Encoding.UTF8.GetBytes("Student Code,Full Name,Course Code\n");
            return Task.FromResult((bytes, $"SIMS_Roster_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<FacultyAdvisingViewModel> GetAdvisingRequestsAsync(string facultyEmail, string? statusFilter = null, string? priorityFilter = null, string? categoryFilter = null, string? searchQuery = null)
        {
            return Task.FromResult(new FacultyAdvisingViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture"
            });
        }

        public Task<(bool Success, string Message)> RespondToAdvisingTicketAsync(string facultyEmail, RespondAdvisingTicketInputModel input)
        {
            return Task.FromResult((true, "Response sent."));
        }

        public Task<(bool Success, string Message)> QuickUpdateTicketStatusAsync(string facultyEmail, UpdateAdvisingStatusInputModel input)
        {
            return Task.FromResult((true, "Ticket status updated."));
        }

        public Task<(byte[] Content, string FileName)> ExportAdvisingCsvAsync(string facultyEmail)
        {
            var bytes = Encoding.UTF8.GetBytes("TicketCode,StudentCode,Status\n");
            return Task.FromResult((bytes, $"SIMS_Advising_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<FacultyAccountSettingsViewModel> GetAccountSettingsAsync(string facultyEmail, string activeTab = "profile")
        {
            return Task.FromResult(new FacultyAccountSettingsViewModel
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = "Faculty Member",
                Initials = "FM",
                Email = facultyEmail,
                Department = "Department of Software Engineering & Architecture",
                ActiveTab = activeTab
            });
        }

        public Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFacultyName)> UpdateFacultyProfileAsync(string currentFacultyEmail, UpdateFacultyProfileInputModel input)
        {
            return Task.FromResult<(bool, string, string?, string?)>((true, "Profile updated.", input.Email, input.FacultyName));
        }

        public Task<(bool Success, string Message)> ChangeFacultyPasswordAsync(string facultyEmail, ChangeFacultyPasswordInputModel input)
        {
            return Task.FromResult((true, "Password changed."));
        }

        public Task<(byte[] Content, string FileName)> ExportFacultyAccountDataJsonAsync(string facultyEmail)
        {
            var bytes = Encoding.UTF8.GetBytes("{}");
            return Task.FromResult((bytes, $"SIMS_FacultyData_{DateTime.UtcNow:yyyyMMdd}.json"));
        }
    }
}
