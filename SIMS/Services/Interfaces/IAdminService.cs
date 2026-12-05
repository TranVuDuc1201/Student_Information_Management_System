using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IAdminService
    {
        Task<AdminDashboardViewModel> GetDashboardDataAsync(string? searchQuery = null, string? programFilter = null, string? statusFilter = null);
        Task<(bool Success, string Message)> CreateStudentAsync(CreateStudentInputModel input);
        Task<(bool Success, string Message)> UpdateStudentAsync(UpdateStudentInputModel input, string adminName);
        Task<(bool Success, string Message)> UpdateFacultyAsync(UpdateFacultyInputModel input, string adminName);
        Task<(bool Success, string Message)> CreateFacultyAsync(CreateFacultyInputModel input);
        Task<(bool Success, string Message)> AssignCourseToFacultyAsync(AssignCourseInputModel input);
        Task<bool> DeleteStudentAsync(Guid id);
    }
}
