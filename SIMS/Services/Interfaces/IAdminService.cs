
using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IAdminService
    {
        // Dashboard
        Task<AdminDashboardViewModel> GetDashboardDataAsync(
            string? searchQuery = null,
            string? programFilter = null,
            string? statusFilter = null);

        // Member 2 - Student Management
        Task<(bool Success, string Message)> CreateStudentAsync(
            CreateStudentInputModel input);

        Task<(bool Success, string Message)> UpdateStudentAsync(
            UpdateStudentInputModel input,
            string adminName);

        Task<bool> DeleteStudentAsync(Guid id);

        // Member 2 - Faculty Management
        Task<(bool Success, string Message)> CreateFacultyAsync(
            CreateFacultyInputModel input);

        Task<(bool Success, string Message)> UpdateFacultyAsync(
            UpdateFacultyInputModel input,
            string adminName);

        Task<(bool Success, string Message)> AssignCourseToFacultyAsync(
            AssignCourseInputModel input);

        // Member 3 - Task 3.1: Course Management
        Task<(bool Success, string Message)> CreateCourseAsync(
            CreateCourseInputModel input,
            string performedBy);

        Task<(bool Success, string Message)> UpdateCourseAsync(
            UpdateCourseInputModel input,
            string performedBy);

        // Member 3 - Task 3.2: Audit Logs
        Task<AdminAuditLogsViewModel> GetAuditLogsAsync(
            string? role = null,
            string? severity = null,
            string? search = null,
            int page = 1,
            int pageSize = 20);

        Task<(byte[] Content, string FileName)> ExportAuditLogsCsvAsync(
            string? role = null,
            string? severity = null,
            string? search = null);

        // Member 3 - Task 3.3: Admin Settings
        Task<AdminSettingsViewModel?> GetAdminSettingsAsync(
            string adminEmail);

        Task<(bool Success, string Message)> ChangeAdminPasswordAsync(
            string adminEmail,
            ChangeAdminPasswordInputModel input);
    }
}
