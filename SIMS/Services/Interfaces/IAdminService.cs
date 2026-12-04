
using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IAdminService
    {
        Task<AdminDashboardViewModel> GetDashboardDataAsync(
            string? searchQuery = null,
            string? programFilter = null,
            string? statusFilter = null);

        Task<bool> CreateStudentAsync(
            CreateStudentInputModel input);

        Task<(bool Success, string Message)> CreateFacultyAsync(
            CreateFacultyInputModel input);

        Task<(bool Success, string Message)> AssignCourseToFacultyAsync(
            AssignCourseInputModel input);

        Task<bool> DeleteStudentAsync(Guid id);

        // Member 3 - Audit Logs
        Task<AdminSettingsViewModel?> GetAdminSettingsAsync(
            string adminEmail);

        Task<(bool Success, string Message)> ChangeAdminPasswordAsync(
            string adminEmail,
            ChangeAdminPasswordInputModel input);

        Task<AdminAuditLogsViewModel> GetAuditLogsAsync(
            string? role = null,
            string? severity = null,
            string? search = null);

        // Member 3 - Create Course
        Task<(bool Success, string Message)> CreateCourseAsync(
            CreateCourseInputModel input,
            string performedBy);

        // Member 3 - Update Course
        Task<(bool Success, string Message)> UpdateCourseAsync(
            UpdateCourseInputModel input,
            string performedBy);
    }
}
