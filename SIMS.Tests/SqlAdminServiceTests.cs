using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlAdminServiceTests
    {
        [Fact]
        public async Task UpdateStudentAndFacultyAsync_ThreeTableEmailUniquenessAndSelfUpdate_EnforcesRulesAndLogsAudit()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH60001", "Student One", "student1@fpt.edu.vn", status: "Active");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Faculty One", "faculty1@fpt.edu.vn");
            var admin = TestDbContextFactory.CreateSystemAdmin("Admin One", "admin1@fpt.edu.vn");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Reject student update using Faculty's email
            var dupFacultyEmail = await service.UpdateStudentAsync(new UpdateStudentInputModel
            {
                Id = student.Id,
                FullName = "Student One",
                Email = "FACULTY1@fpt.edu.vn",
                Program = "Software Engineering",
                Status = "Active"
            }, "Lead Admin");
            Assert.False(dupFacultyEmail.Success);

            // Reject faculty update using SystemAdmin's email
            var dupAdminEmail = await service.UpdateFacultyAsync(new UpdateFacultyInputModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = "Dr. Faculty One",
                Email = "admin1@fpt.edu.vn",
                Department = "Computer Science"
            }, "Lead Admin");
            Assert.False(dupAdminEmail.Success);

            // Allow student self-update keeping own email (status change -> Warning audit)
            var selfStudentUpdate = await service.UpdateStudentAsync(new UpdateStudentInputModel
            {
                Id = student.Id,
                FullName = "Student One Updated",
                Email = "student1@fpt.edu.vn",
                Program = "Data Science",
                Status = "Graduated"
            }, "Lead Admin");
            Assert.True(selfStudentUpdate.Success);

            // Allow faculty self-update keeping own email
            var selfFacultyUpdate = await service.UpdateFacultyAsync(new UpdateFacultyInputModel
            {
                FacultyId = faculty.FacultyId,
                FacultyName = "Dr. Faculty One",
                Email = "faculty1@fpt.edu.vn",
                Department = "AI & Cloud"
            }, "Lead Admin");
            Assert.True(selfFacultyUpdate.Success);

            var logs = await context.AuditLogs.AsNoTracking().ToListAsync();
            Assert.Equal(2, logs.Count);
            Assert.Contains(logs, l => l.Action == "Student Profile Updated by Admin" && l.Severity == "Warning");
            Assert.Contains(logs, l => l.Action == "Faculty Profile Updated by Admin" && l.Severity == "Info");
        }

        [Fact]
        public async Task CourseCrudAsync_DuplicateCodeBlockedAndSelfUpdateAllowedWithAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Course Owner", "owner@fpt.edu.vn");
            context.Faculties.Add(faculty);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Create course
            var createResult = await service.CreateCourseAsync(new CreateCourseInputModel
            {
                CourseCode = "qa501",
                CourseName = "Quality Assurance Engineering",
                Credits = 3,
                ScheduleTime = "Mon, Wed (09:00 - 11:00)",
                Room = "Room 301",
                FacultyId = faculty.FacultyId
            }, "Lead Admin");
            Assert.True(createResult.Success);

            var createdCourse = await context.Courses.AsNoTracking().SingleAsync();
            Assert.Equal("QA501", createdCourse.CourseCode);

            // Reject duplicate CourseCode (case-insensitive)
            var dupResult = await service.CreateCourseAsync(new CreateCourseInputModel
            {
                CourseCode = "QA501",
                CourseName = "Duplicate QA Course",
                Credits = 3,
                ScheduleTime = "Tue, Thu (10:00 - 12:00)",
                Room = "Room 302",
                FacultyId = faculty.FacultyId
            }, "Lead Admin");
            Assert.False(dupResult.Success);
            Assert.Contains("already exists", dupResult.Message, StringComparison.OrdinalIgnoreCase);

            // Allow updating course while keeping its own CourseCode
            var updateResult = await service.UpdateCourseAsync(new UpdateCourseInputModel
            {
                CourseId = createdCourse.CourseId,
                CourseCode = "qa501",
                CourseName = "Quality Assurance Engineering",
                Credits = 4,
                ScheduleTime = "Mon, Wed (13:00 - 15:00)",
                Room = "Lab 505",
                FacultyId = faculty.FacultyId
            }, "Lead Admin");
            Assert.True(updateResult.Success);

            var updatedCourse = await context.Courses.AsNoTracking().SingleAsync();
            Assert.Equal("Lab 505", updatedCourse.Room);
            Assert.Equal(4, updatedCourse.Credits);

            var logs = await context.AuditLogs.AsNoTracking().ToListAsync();
            Assert.Contains(logs, l => l.Action == "New Course Created" && l.TargetEntity == "Course: QA501");
            Assert.Contains(logs, l => l.Action == "Course Updated" && l.TargetEntity == "Course: QA501");
        }

        [Fact]
        public async Task ChangeAdminPasswordAsync_WrongCurrentRejectedAndValidChangeUpdatesBcryptHashAndLogsWarning()
        {
            using var context = TestDbContextFactory.CreateContext();
            var admin = TestDbContextFactory.CreateSystemAdmin("Lead Admin", "lead.admin@fpt.edu.vn", "OldPass123");
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Reject wrong current password
            var wrongCurrent = await service.ChangeAdminPasswordAsync(admin.Email, new ChangeAdminPasswordInputModel
            {
                CurrentPassword = "WrongOldPassword1",
                NewPassword = "NewSecurePass99",
                ConfirmPassword = "NewSecurePass99"
            });
            Assert.False(wrongCurrent.Success);
            Assert.Equal(0, await context.AuditLogs.CountAsync());

            // Valid change updates BCrypt hash and writes Warning AuditLog
            var validChange = await service.ChangeAdminPasswordAsync(admin.Email, new ChangeAdminPasswordInputModel
            {
                CurrentPassword = "OldPass123",
                NewPassword = "NewSecurePass99",
                ConfirmPassword = "NewSecurePass99"
            });
            Assert.True(validChange.Success);

            var updatedAdmin = await context.SystemAdmins.AsNoTracking().SingleAsync(a => a.Id == admin.Id);
            Assert.True(BCrypt.Net.BCrypt.Verify("NewSecurePass99", updatedAdmin.PasswordHash));
            Assert.False(BCrypt.Net.BCrypt.Verify("OldPass123", updatedAdmin.PasswordHash));

            var auditLog = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal("Admin Password Changed", auditLog.Action);
            Assert.Equal("Warning", auditLog.Severity);
            Assert.Equal("Admin", auditLog.Role);
        }

        [Fact]
        public async Task CreateStudentAsync_NewStudentHasZeroInitialGpaAndValidPasswordRequired()
        {
            using var context = TestDbContextFactory.CreateContext();
            var service = new SqlAdminService(context);

            var weakResult = await service.CreateStudentAsync(new CreateStudentInputModel
            {
                StudentCode = "BH60999",
                FullName = "Weak Password Student",
                Email = "weak@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "123"
            }, "Lead Admin (lead@fpt.edu.vn)");
            Assert.False(weakResult.Success);

            var validResult = await service.CreateStudentAsync(new CreateStudentInputModel
            {
                StudentCode = "BH60998",
                FullName = "New Zero GPA Student",
                Email = "zerogpa@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "ValidPass1"
            }, "Lead Admin (lead@fpt.edu.vn)");
            Assert.True(validResult.Success);

            var student = await context.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "BH60998");
            Assert.Equal(0.00, student.Gpa);

            var audit = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal("Lead Admin (lead@fpt.edu.vn)", audit.PerformedBy);
        }

        [Fact]
        public async Task CreateFacultyAsync_InvalidEmailFormat_IsRejected()
        {
            using var context = TestDbContextFactory.CreateContext();
            var service = new SqlAdminService(context);

            var result = await service.CreateFacultyAsync(new CreateFacultyInputModel
            {
                FacultyName = "Dr. Invalid Email",
                Email = "not-an-email",
                Department = "CS",
                Password = "ValidPass1"
            }, "Lead Admin (lead@fpt.edu.vn)");

            Assert.False(result.Success);
            Assert.Contains("email", result.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteStudentAsync_SoftArchivesStudentPreservingAcademicHistoryAndLogsRealAdminActor()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH60555", "Archive Target", "archive@fpt.edu.vn", status: "Active", gpa: 3.75);
            var course = TestDbContextFactory.CreateCourse("ARC101", "Archive History Course", credits: 4);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "Submitted", totalScore: 91.0, letterGrade: "A+");
            var attendance = TestDbContextFactory.CreateAttendanceRecord(enrollment.EnrollmentId, sessionNumber: 1, status: "Present");

            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            context.AttendanceRecords.Add(attendance);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var archived = await service.DeleteStudentAsync(student.Id, "Duc Tran (adminduc000@gmail.com)");

            Assert.True(archived);

            var reloaded = await context.Students.AsNoTracking().SingleAsync(s => s.Id == student.Id);
            Assert.Equal("Archived", reloaded.Status);
            Assert.True(await context.Enrollments.AnyAsync(e => e.EnrollmentId == enrollment.EnrollmentId));
            Assert.True(await context.AttendanceRecords.AnyAsync(a => a.Id == attendance.Id));

            var audit = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal("Student Record Archived", audit.Action);
            Assert.Equal("Duc Tran (adminduc000@gmail.com)", audit.PerformedBy);
            Assert.NotEqual("System Administrator", audit.PerformedBy);
            Assert.Equal("Warning", audit.Severity);
        }

        [Fact]
        public async Task GetAuditLogsAsync_PaginatesCorrectlyWhileExportAuditLogsCsvExportsAllMatchingRowsWithBom()
        {
            using var context = TestDbContextFactory.CreateContext();
            for (int i = 1; i <= 25; i++)
            {
                context.AuditLogs.Add(new SIMS.Models.Entities.AuditLog
                {
                    Id = Guid.NewGuid(),
                    Action = $"Action {i:00}",
                    PerformedBy = "Admin",
                    Role = "Admin",
                    TargetEntity = $"Entity {i:00}",
                    Timestamp = DateTime.UtcNow.AddMinutes(-i),
                    Severity = i % 2 == 0 ? "Warning" : "Info"
                });
            }
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            var page1 = await service.GetAuditLogsAsync(page: 1, pageSize: 20);
            Assert.Equal(25, page1.TotalLogs);
            Assert.Equal(20, page1.AuditLogs.Count);
            Assert.Equal(2, page1.PaginatedLogs.TotalPages);
            Assert.True(page1.PaginatedLogs.HasNextPage);

            var page2 = await service.GetAuditLogsAsync(page: 2, pageSize: 20);
            Assert.Equal(5, page2.AuditLogs.Count);
            Assert.False(page2.PaginatedLogs.HasNextPage);

            var (bytes, fileName) = await service.ExportAuditLogsCsvAsync();
            Assert.EndsWith(".csv", fileName);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);

            var csvText = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            var dataLines = csvText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(26, dataLines.Length); // 1 header + all 25 rows
        }
    }
}
