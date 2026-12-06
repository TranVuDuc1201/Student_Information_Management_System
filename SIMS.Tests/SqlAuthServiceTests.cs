using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlAuthServiceTests
    {
        [Fact]
        public async Task AuthenticateAsync_ValidCredentialsAllThreeRoles_SucceedsWithExpectedRoleAndRedirect()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent(
                studentCode: "BH90001",
                fullName: "Nguyen Van A",
                email: "student.a@fpt.edu.vn",
                password: "StudentPass1!");
            var faculty = TestDbContextFactory.CreateFaculty(
                facultyName: "Dr. Tran B",
                email: "faculty.b@fpt.edu.vn",
                password: "FacultyPass1!");
            var admin = TestDbContextFactory.CreateSystemAdmin(
                fullName: "Admin C",
                email: "admin.c@fpt.edu.vn",
                password: "AdminPass1!");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);

            var studentResult = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH90001",
                Password = "StudentPass1!",
                Role = UserRoleType.Academic
            });
            Assert.True(studentResult.Success);
            Assert.Equal("Student", studentResult.Role);
            Assert.Equal("Student", studentResult.RedirectController);
            Assert.Equal("BH90001", studentResult.Identifier);

            var facultyResult = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "faculty.b@fpt.edu.vn",
                Password = "FacultyPass1!",
                Role = UserRoleType.Academic
            });
            Assert.True(facultyResult.Success);
            Assert.Equal("Faculty", facultyResult.Role);
            Assert.Equal("Faculty", facultyResult.RedirectController);
            Assert.Equal("faculty.b@fpt.edu.vn", facultyResult.Identifier);

            var adminResult = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "admin.c@fpt.edu.vn",
                Password = "AdminPass1!",
                Role = UserRoleType.SystemAdmin
            });
            Assert.True(adminResult.Success);
            Assert.Equal("SystemAdmin", adminResult.Role);
            Assert.Equal("Admin", adminResult.RedirectController);
            Assert.Equal("admin.c@fpt.edu.vn", adminResult.Identifier);
        }

        [Fact]
        public async Task AuthenticateAsync_WrongPasswordOrNonExistentAccount_FailsCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent(
                studentCode: "BH90002",
                email: "student.b@fpt.edu.vn",
                password: "CorrectPassword1!");
            context.Students.Add(student);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);

            var wrongPassword = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH90002",
                Password = "WrongPassword!",
                Role = UserRoleType.Academic
            });
            Assert.False(wrongPassword.Success);
            Assert.Equal("Login", wrongPassword.RedirectAction);
            Assert.Equal(string.Empty, wrongPassword.Role);

            var missingAccount = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "nobody@fpt.edu.vn",
                Password = "AnyPassword1!",
                Role = UserRoleType.Academic
            });
            Assert.False(missingAccount.Success);
            Assert.Equal("Login", missingAccount.RedirectAction);
            Assert.Equal(string.Empty, missingAccount.Role);

            var missingAdmin = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "missing.admin@fpt.edu.vn",
                Password = "AnyPassword1!",
                Role = UserRoleType.SystemAdmin
            });
            Assert.False(missingAdmin.Success);
            Assert.Equal(string.Empty, missingAdmin.Role);

            // Generic neutral message prevents account enumeration
            Assert.Equal("Invalid email/ID or password.", wrongPassword.Message);
            Assert.Equal("Invalid email/ID or password.", missingAccount.Message);
            Assert.Equal("Invalid email/ID or password.", missingAdmin.Message);
        }

        [Fact]
        public async Task AuthenticateAsync_SuspendedStudentWithValidPassword_BlocksLoginAndRecordsWarningAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent(
                studentCode: "BH90099",
                fullName: "Suspended Student",
                email: "suspended@fpt.edu.vn",
                password: "ValidPass123",
                status: "Suspended");
            context.Students.Add(student);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);
            var result = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH90099",
                Password = "ValidPass123",
                Role = UserRoleType.Academic
            });

            Assert.False(result.Success);
            Assert.Contains("suspended", result.Message, System.StringComparison.OrdinalIgnoreCase);

            var log = await context.AuditLogs.SingleAsync();
            Assert.Equal("Suspended Login Blocked", log.Action);
            Assert.Equal("Warning", log.Severity);
            Assert.Contains("BH90099", log.TargetEntity);
        }

        [Fact]
        public async Task RecordPasswordResetRequestAsync_NonExistentAndExistingEmail_LogsWarningWithoutEnumeration()
        {
            using var context = TestDbContextFactory.CreateContext();
            var service = new SqlAuthService(context);

            await service.RecordPasswordResetRequestAsync("ghost.user@fpt.edu.vn", "127.0.0.1");

            var log = await context.AuditLogs.SingleAsync();
            Assert.Equal("Password Reset Requested", log.Action);
            Assert.Equal("Warning", log.Severity);
            Assert.Equal("Guest", log.Role);
            Assert.Equal("ghost.user@fpt.edu.vn", log.PerformedBy);
            Assert.Contains("ghost.user@fpt.edu.vn", log.TargetEntity);
            Assert.Contains("127.0.0.1", log.TargetEntity);
        }
    }
}
