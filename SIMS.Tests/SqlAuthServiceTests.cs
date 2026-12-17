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
            Assert.Equal(student.Id.ToString("D"), studentResult.Identifier);
            Assert.Equal("student.a@fpt.edu.vn", studentResult.Email);

            var facultyResult = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "faculty.b@fpt.edu.vn",
                Password = "FacultyPass1!",
                Role = UserRoleType.Academic
            });
            Assert.True(facultyResult.Success);
            Assert.Equal("Faculty", facultyResult.Role);
            Assert.Equal("Faculty", facultyResult.RedirectController);
            Assert.Equal(faculty.FacultyId.ToString("D"), facultyResult.Identifier);
            Assert.Equal("faculty.b@fpt.edu.vn", facultyResult.Email);

            var adminResult = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "admin.c@fpt.edu.vn",
                Password = "AdminPass1!",
                Role = UserRoleType.SystemAdmin
            });
            Assert.True(adminResult.Success);
            Assert.Equal("SystemAdmin", adminResult.Role);
            Assert.Equal("Admin", adminResult.RedirectController);
            Assert.Equal(admin.Id.ToString("D"), adminResult.Identifier);
            Assert.Equal("admin.c@fpt.edu.vn", adminResult.Email);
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

        [Fact]
        public async Task RegisterStudentAsync_CrossTableEmailCollisionOrInvalidStudentCode_IsRejected()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Vance", "vance.reg@fpt.edu.vn");
            var admin = TestDbContextFactory.CreateSystemAdmin("Root Admin", "admin.reg@fpt.edu.vn");
            context.Faculties.Add(faculty);
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);

            // Reject student registering with Faculty email
            var facultyEmailCollision = await service.RegisterStudentAsync(new RegisterViewModel
            {
                StudentCode = "BH91001",
                FullName = "Imposter One",
                Email = "VANCE.REG@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "ValidPass123",
                ConfirmPassword = "ValidPass123"
            });
            Assert.False(facultyEmailCollision.Success);

            // Reject student registering with SystemAdmin email
            var adminEmailCollision = await service.RegisterStudentAsync(new RegisterViewModel
            {
                StudentCode = "BH91002",
                FullName = "Imposter Two",
                Email = "admin.reg@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "ValidPass123",
                ConfirmPassword = "ValidPass123"
            });
            Assert.False(adminEmailCollision.Success);

            // Reject StudentCode containing '@' (email-like collision attempt)
            var badCode = await service.RegisterStudentAsync(new RegisterViewModel
            {
                StudentCode = "an@fpt.edu.vn",
                FullName = "Bad Code Student",
                Email = "valid.unique@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "ValidPass123",
                ConfirmPassword = "ValidPass123"
            });
            Assert.False(badCode.Success);
            Assert.Equal(0, await context.Students.CountAsync());
        }

        [Fact]
        public async Task AuthenticateAsync_ArchivedStudentWithValidPassword_BlocksLoginAndRecordsWarningAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent(
                studentCode: "BH90100",
                fullName: "Archived Student",
                email: "archived.login@fpt.edu.vn",
                password: "ValidPass123",
                status: "Archived");
            context.Students.Add(student);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);
            var result = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH90100",
                Password = "ValidPass123",
                Role = UserRoleType.Academic
            });

            Assert.False(result.Success);
            Assert.Contains("archived", result.Message, System.StringComparison.OrdinalIgnoreCase);

            var log = await context.AuditLogs.SingleAsync();
            Assert.Equal("Archived Login Blocked", log.Action);
            Assert.Equal("Warning", log.Severity);
        }

        [Fact]
        public async Task AuthenticateAsync_FacultyNameLoginIsRejected_WhileFacultyEmailSucceeds()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty(
                facultyName: "Dr. Unique Name",
                email: "unique.faculty@fpt.edu.vn",
                password: "FacultyPass1!");
            context.Faculties.Add(faculty);
            await context.SaveChangesAsync();

            var service = new SqlAuthService(context);

            var byName = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "Dr. Unique Name",
                Password = "FacultyPass1!",
                Role = UserRoleType.Academic
            });
            Assert.False(byName.Success);

            var byEmail = await service.AuthenticateAsync(new LoginViewModel
            {
                Username = "UNIQUE.FACULTY@fpt.edu.vn",
                Password = "FacultyPass1!",
                Role = UserRoleType.Academic
            });
            Assert.True(byEmail.Success);
            Assert.Equal(faculty.FacultyId.ToString("D"), byEmail.Identifier);
            Assert.Equal("unique.faculty@fpt.edu.vn", byEmail.Email);
        }

        [Fact]
        public async Task PrimaryKeyIdentityResolution_WorksAcrossStudentFacultyAndAdminServices()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH92001", "PK Student", "pk.student@fpt.edu.vn", "StudentPass1!");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. PK Faculty", "pk.faculty@fpt.edu.vn", "FacultyPass1!");
            var admin = TestDbContextFactory.CreateSystemAdmin("PK Admin", "pk.admin@fpt.edu.vn", "AdminPass1!");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var studentService = new SqlStudentService(context);
            var facultyService = new SqlFacultyService(context);
            var adminService = new SqlAdminService(context);

            var studentDashboard = await studentService.GetDashboardDataAsync(student.Id.ToString("D"));
            Assert.Equal("BH92001", studentDashboard.StudentCode);

            var facultyPortal = await facultyService.GetGradebookAsync(faculty.FacultyId.ToString("D"));
            Assert.Equal("Dr. PK Faculty", facultyPortal.FacultyName);

            // FacultyName must no longer resolve in SqlFacultyService
            await Assert.ThrowsAsync<System.Collections.Generic.KeyNotFoundException>(() =>
                facultyService.GetGradebookAsync("Dr. PK Faculty"));

            var adminSettings = await adminService.GetAdminSettingsAsync(admin.Id.ToString("D"));
            Assert.NotNull(adminSettings);
            Assert.Equal("pk.admin@fpt.edu.vn", adminSettings!.Email);
        }
    }
}
