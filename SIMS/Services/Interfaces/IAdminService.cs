
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IAdminEnrollmentService
    {
        Task<AdminEnrollmentViewModel> GetEnrollmentWorkspaceAsync(
            string? viewMode = null,
            Guid? courseId = null,
            Guid? studentId = null,
            string? program = null,
            string? search = null,
            string? semester = null);

        Task<AdminEnrollmentOperationResult> AssignStudentsToCourseAsync(
            Guid courseId,
            List<Guid> studentIds,
            string performedBy);

        Task<AdminEnrollmentOperationResult> AssignCoursesToStudentAsync(
            Guid studentId,
            List<Guid> courseIds,
            string performedBy);

        Task<AdminEnrollmentOperationResult> AssignCoursesToStudentsAsync(
            AssignCoursesToStudentsInputModel input,
            string performedBy);

        Task<(bool Success, string Message)> UnassignEnrollmentAsync(
            Guid enrollmentId,
            string performedBy);
    }

    public interface IAdminSupportService
    {
        Task<AdminSupportTicketsViewModel> GetGeneralSupportTicketsAsync(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null);

        Task<(bool Success, string Message)> RespondToGeneralSupportTicketAsync(
            AdminRespondSupportTicketInputModel input,
            string performedBy);

        Task<(bool Success, string Message)> UpdateGeneralSupportTicketStatusAsync(
            AdminUpdateSupportTicketStatusInputModel input,
            string performedBy);

        Task<(byte[] Content, string FileName)> ExportGeneralSupportTicketsCsvAsync(
            string? status = null,
            string? category = null,
            string? priority = null,
            string? search = null);
    }

    public interface IAdminService : IAdminEnrollmentService, IAdminSupportService
    {
        // Dashboard
        Task<AdminDashboardViewModel> GetDashboardDataAsync(
            string? searchQuery = null,
            string? programFilter = null,
            string? statusFilter = null);

        // Member 2 - Student Management
        Task<(bool Success, string Message)> CreateStudentAsync(
            CreateStudentInputModel input,
            string performedBy);

        Task<(bool Success, string Message)> UpdateStudentAsync(
            UpdateStudentInputModel input,
            string adminName);

        Task<bool> DeleteStudentAsync(Guid id, string performedBy);

        Task<(bool Success, string Message)> ResetStudentPasswordAsync(
            Guid studentId,
            string newPassword,
            string performedBy);

        // Member 2 - Faculty Management
        Task<(bool Success, string Message)> CreateFacultyAsync(
            CreateFacultyInputModel input,
            string performedBy);

        Task<(bool Success, string Message)> UpdateFacultyAsync(
            UpdateFacultyInputModel input,
            string adminName);

        Task<(bool Success, string Message)> ResetFacultyPasswordAsync(
            Guid facultyId,
            string newPassword,
            string performedBy);

        Task<(bool Success, string Message)> AssignCourseToFacultyAsync(
            AssignCourseInputModel input,
            string performedBy);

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

        Task<(bool Success, string Message, string? NewSecurityStamp)> ChangeAdminPasswordAsync(
            string adminEmail,
            ChangeAdminPasswordInputModel input);
    }
}
