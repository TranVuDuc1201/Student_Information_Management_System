using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IFacultyGradebookService
    {
        Task<FacultyGradebookViewModel> GetGradebookAsync(string facultyEmail, Guid? courseId = null);
        Task<(bool Success, string Message)> SaveGradesAsync(string facultyEmail, SaveGradebookInputModel input);
        Task<(byte[] Content, string FileName)> ExportCourseGradebookCsvAsync(string facultyEmail, Guid courseId);
    }

    public interface IFacultyCoursesService
    {
        Task<FacultyCoursesViewModel> GetAssignedCoursesAsync(string facultyEmail, string? searchQuery = null);
        Task<(bool Success, string Message)> UpdateCourseLogisticsAsync(string facultyEmail, UpdateCourseLogisticsInputModel input);
        Task<(bool Success, string Message)> SendCourseAnnouncementAsync(string facultyEmail, SendCourseAnnouncementInputModel input);
    }

    public interface IFacultyAttendanceService
    {
        Task<FacultyAttendanceViewModel> GetAttendanceWorkspaceAsync(string facultyEmail, Guid? courseId = null, int? sessionNumber = null);
        Task<(bool Success, string Message)> SaveAttendanceSessionAsync(string facultyEmail, SaveAttendanceSessionInputModel input);
        Task<(byte[] Content, string FileName)> ExportCourseAttendanceCsvAsync(string facultyEmail, Guid courseId);
    }

    public interface IFacultyRosterService
    {
        Task<FacultyRosterViewModel> GetStudentRosterAsync(string facultyEmail, Guid? courseId = null, string? standingFilter = null, string? searchQuery = null);
        Task<(bool Success, string Message)> SendDirectStudentMessageAsync(string facultyEmail, SendStudentMessageInputModel input);
        Task<(byte[] Content, string FileName)> ExportRosterCsvAsync(string facultyEmail, Guid? courseId = null);
    }

    public interface IFacultyAdvisingService
    {
        Task<FacultyAdvisingViewModel> GetAdvisingRequestsAsync(string facultyEmail, string? statusFilter = null, string? priorityFilter = null, string? categoryFilter = null, string? searchQuery = null);
        Task<(bool Success, string Message)> RespondToAdvisingTicketAsync(string facultyEmail, RespondAdvisingTicketInputModel input);
        Task<(bool Success, string Message)> QuickUpdateTicketStatusAsync(string facultyEmail, UpdateAdvisingStatusInputModel input);
        Task<(byte[] Content, string FileName)> ExportAdvisingCsvAsync(string facultyEmail);
    }

    public interface IFacultyAccountService
    {
        Task<FacultyAccountSettingsViewModel> GetAccountSettingsAsync(string facultyEmail, string activeTab = "profile");
        Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFacultyName)> UpdateFacultyProfileAsync(string currentFacultyEmail, UpdateFacultyProfileInputModel input);
        Task<(bool Success, string Message, string? NewSecurityStamp)> ChangeFacultyPasswordAsync(string facultyEmail, ChangeFacultyPasswordInputModel input);
        Task<(byte[] Content, string FileName)> ExportFacultyAccountDataJsonAsync(string facultyEmail);
    }

    public interface IFacultyService :
        IFacultyGradebookService,
        IFacultyCoursesService,
        IFacultyAttendanceService,
        IFacultyRosterService,
        IFacultyAdvisingService,
        IFacultyAccountService
    {
    }
}
