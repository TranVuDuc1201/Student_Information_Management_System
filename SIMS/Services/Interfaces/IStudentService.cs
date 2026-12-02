using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IStudentService
    {
        Task<StudentDashboardViewModel> GetDashboardDataAsync(string userEmail);
        Task<StudentCoursesViewModel> GetStudentCoursesAsync(string userEmail, string? searchQuery = null);
        Task<(bool Success, string Message)> EnrollCourseAsync(string userEmail, Guid courseId);
        Task<(bool Success, string Message)> DropCourseAsync(string userEmail, Guid enrollmentId);
        Task<StudentGradesViewModel> GetStudentGradesAsync(string userEmail, string? statusFilter = null, string? searchQuery = null);
        Task<(byte[] Content, string FileName)> ExportGradesCsvAsync(string userEmail);
        Task<StudentScheduleViewModel> GetStudentScheduleAsync(string userEmail);
        Task<(byte[] Content, string FileName)> ExportScheduleIcsAsync(string userEmail);
        Task<StudentAttendanceViewModel> GetStudentAttendanceAsync(string userEmail, Guid? courseId = null, string? statusFilter = null, string? searchQuery = null);
        Task<(byte[] Content, string FileName)> ExportAttendanceCsvAsync(string userEmail);
        Task<StudentAccountSettingsViewModel> GetAccountSettingsAsync(string userEmail, string activeTab = "profile");
        Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFullName)> UpdateStudentProfileAsync(string currentUserEmail, UpdateProfileInputModel input);
        Task<(bool Success, string Message)> ChangeStudentPasswordAsync(string userEmail, ChangePasswordInputModel input);
        Task<int> MarkAllNotificationsReadAsync(string userEmail);
        Task<(byte[] Content, string FileName)> ExportPersonalDataJsonAsync(string userEmail);
        Task<StudentHelpViewModel> GetStudentHelpAsync(string userEmail, string? statusFilter = null, string? searchQuery = null);
        Task<(bool Success, string Message)> CreateSupportTicketAsync(string userEmail, CreateSupportTicketInputModel input);
        Task<(bool Success, string Message)> CloseSupportTicketAsync(string userEmail, Guid ticketId);
    }
}
