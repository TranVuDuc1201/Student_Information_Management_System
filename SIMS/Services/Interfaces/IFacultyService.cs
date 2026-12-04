using System;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;

namespace SIMS.Services.Interfaces
{
    public interface IFacultyService
    {
        Task<FacultyGradebookViewModel> GetGradebookAsync(string facultyEmail, Guid? courseId = null);
        Task<(bool Success, string Message)> SaveGradesAsync(string facultyEmail, SaveGradebookInputModel input);
        Task<(byte[] Content, string FileName)> ExportCourseGradebookCsvAsync(string facultyEmail, Guid courseId);

        Task<FacultyCoursesViewModel> GetAssignedCoursesAsync(string facultyEmail, string? searchQuery = null);
        Task<(bool Success, string Message)> UpdateCourseLogisticsAsync(string facultyEmail, UpdateCourseLogisticsInputModel input);
        Task<(bool Success, string Message)> SendCourseAnnouncementAsync(string facultyEmail, SendCourseAnnouncementInputModel input);
    }
}
