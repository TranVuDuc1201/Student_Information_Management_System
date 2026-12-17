using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Helpers;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class Phase3HardeningTests
    {
        [Fact]
        public async Task SecurityStamp_RotatesOnAllSelfPasswordChangesAndAdminPasswordResets()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH93001", "Stamp Student", "stamp.student@fpt.edu.vn", "StudentInit1!");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Stamp", "stamp.faculty@fpt.edu.vn", "FacultyInit1!");
            var admin = TestDbContextFactory.CreateSystemAdmin("Stamp Admin", "stamp.admin@fpt.edu.vn", "AdminInit1!");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SystemAdmins.Add(admin);
            await context.SaveChangesAsync();

            var initialStudentStamp = student.SecurityStamp;
            var initialFacultyStamp = faculty.SecurityStamp;
            var initialAdminStamp = admin.SecurityStamp;

            Assert.False(string.IsNullOrWhiteSpace(initialStudentStamp));
            Assert.False(string.IsNullOrWhiteSpace(initialFacultyStamp));
            Assert.False(string.IsNullOrWhiteSpace(initialAdminStamp));

            var authService = new SqlAuthService(context);
            var studentService = new SqlStudentService(context);
            var facultyService = new SqlFacultyService(context);
            var adminService = new SqlAdminService(context);

            // 1. Student ChangePassword rotates SecurityStamp and returns the new stamp
            var studentChange = await studentService.ChangeStudentPasswordAsync(student.Id.ToString("D"), new ChangePasswordInputModel
            {
                CurrentPassword = "StudentInit1!",
                NewPassword = "StudentNext2!",
                ConfirmNewPassword = "StudentNext2!"
            });
            Assert.True(studentChange.Success);
            Assert.False(string.IsNullOrWhiteSpace(studentChange.NewSecurityStamp));
            Assert.NotEqual(initialStudentStamp, studentChange.NewSecurityStamp);

            var studentLogin = await authService.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH93001",
                Password = "StudentNext2!",
                Role = UserRoleType.Academic
            });
            Assert.True(studentLogin.Success);
            Assert.Equal(studentChange.NewSecurityStamp, studentLogin.SecurityStamp);

            // 2. Faculty ChangePassword rotates SecurityStamp
            var facultyChange = await facultyService.ChangeFacultyPasswordAsync(faculty.FacultyId.ToString("D"), new ChangeFacultyPasswordInputModel
            {
                CurrentPassword = "FacultyInit1!",
                NewPassword = "FacultyNext2!",
                ConfirmNewPassword = "FacultyNext2!"
            });
            Assert.True(facultyChange.Success);
            Assert.False(string.IsNullOrWhiteSpace(facultyChange.NewSecurityStamp));
            Assert.NotEqual(initialFacultyStamp, facultyChange.NewSecurityStamp);

            // 3. Admin ChangePassword rotates SecurityStamp
            var adminChange = await adminService.ChangeAdminPasswordAsync(admin.Id.ToString("D"), new ChangeAdminPasswordInputModel
            {
                CurrentPassword = "AdminInit1!",
                NewPassword = "AdminNext2!",
                ConfirmPassword = "AdminNext2!"
            });
            Assert.True(adminChange.Success);
            Assert.False(string.IsNullOrWhiteSpace(adminChange.NewSecurityStamp));
            Assert.NotEqual(initialAdminStamp, adminChange.NewSecurityStamp);

            // 4. Admin ResetStudentPasswordAsync rotates Student SecurityStamp again
            var studentStampBeforeReset = studentChange.NewSecurityStamp;
            var studentReset = await adminService.ResetStudentPasswordAsync(student.Id, "StudentAdminReset3!", "Stamp Admin (stamp.admin@fpt.edu.vn)");
            Assert.True(studentReset.Success);
            var reloadedStudent = await context.Students.AsNoTracking().SingleAsync(s => s.Id == student.Id);
            Assert.NotEqual(studentStampBeforeReset, reloadedStudent.SecurityStamp);

            // 5. Admin ResetFacultyPasswordAsync rotates Faculty SecurityStamp again
            var facultyStampBeforeReset = facultyChange.NewSecurityStamp;
            var facultyReset = await adminService.ResetFacultyPasswordAsync(faculty.FacultyId, "FacultyAdminReset3!", "Stamp Admin (stamp.admin@fpt.edu.vn)");
            Assert.True(facultyReset.Success);
            var reloadedFaculty = await context.Faculties.AsNoTracking().SingleAsync(f => f.FacultyId == faculty.FacultyId);
            Assert.NotEqual(facultyStampBeforeReset, reloadedFaculty.SecurityStamp);
        }

        [Fact]
        public async Task StudentActivityFeed_IsolatesByUserIdWithoutPrefixLeakageAndSurvivesEmailRename()
        {
            using var context = TestDbContextFactory.CreateContext();
            var shortCodeStudent = TestDbContextFactory.CreateStudent("BH1", "Short Code", "bh1@fpt.edu.vn", "StudentPass1!");
            var longerCodeStudent = TestDbContextFactory.CreateStudent("BH100", "Longer Code", "bh100@fpt.edu.vn", "StudentPass1!");
            context.Students.AddRange(shortCodeStudent, longerCodeStudent);
            await context.SaveChangesAsync();

            var studentService = new SqlStudentService(context);

            // Longer-code student updates profile and creates ticket
            await studentService.UpdateStudentProfileAsync(longerCodeStudent.Id.ToString("D"), new UpdateProfileInputModel
            {
                FullName = "Longer Code Renamed",
                Email = "bh100.new@fpt.edu.vn"
            });

            // Short-code student creates ticket, then changes name & email
            await studentService.CreateSupportTicketAsync(shortCodeStudent.Id.ToString("D"), new CreateSupportTicketInputModel
            {
                Category = "Academic Advising",
                Priority = "Normal",
                Subject = "Degree roadmap check",
                Message = "Please confirm my credit roadmap for next semester."
            });
            await studentService.UpdateStudentProfileAsync(shortCodeStudent.Id.ToString("D"), new UpdateProfileInputModel
            {
                FullName = "Short Code Renamed",
                Email = "bh1.renamed@fpt.edu.vn"
            });

            var settings = await studentService.GetAccountSettingsAsync(shortCodeStudent.Id.ToString("D"), "security");

            // Must include both of BH1's own actions even after rename, and ZERO logs belonging to BH100
            Assert.Equal(2, settings.RecentSecurityLogs.Count);
            Assert.Contains(settings.RecentSecurityLogs, l => l.Action == "Support Ticket Created");
            Assert.Contains(settings.RecentSecurityLogs, l => l.Action == "Student Profile Updated");
            Assert.DoesNotContain(settings.RecentSecurityLogs, l => l.TargetEntity.Contains("BH100", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task FacultyActivityFeed_IsolatesByFacultyIdAndSurvivesFacultyRename()
        {
            using var context = TestDbContextFactory.CreateContext();
            var facultyA = TestDbContextFactory.CreateFaculty("Dr. Lee", "lee@fpt.edu.vn", "FacultyPass1!");
            var facultyB = TestDbContextFactory.CreateFaculty("Dr. Lee Senior", "lee.senior@fpt.edu.vn", "FacultyPass1!");
            var courseA = TestDbContextFactory.CreateCourse("FAC101", "Course A", 3, facultyA.FacultyId);
            var courseB = TestDbContextFactory.CreateCourse("FAC102", "Course B", 3, facultyB.FacultyId);

            context.Faculties.AddRange(facultyA, facultyB);
            context.Courses.AddRange(courseA, courseB);
            await context.SaveChangesAsync();

            var facultyService = new SqlFacultyService(context);

            // Both faculty perform actions
            await facultyService.UpdateCourseLogisticsAsync(facultyA.FacultyId.ToString("D"), new UpdateCourseLogisticsInputModel
            {
                CourseId = courseA.CourseId,
                ScheduleTime = "Mon, Wed (10:00 - 12:00)",
                Room = "Room A1"
            });
            await facultyService.UpdateCourseLogisticsAsync(facultyB.FacultyId.ToString("D"), new UpdateCourseLogisticsInputModel
            {
                CourseId = courseB.CourseId,
                ScheduleTime = "Tue, Thu (10:00 - 12:00)",
                Room = "Room B1"
            });

            // Faculty A changes both name and email
            await facultyService.UpdateFacultyProfileAsync(facultyA.FacultyId.ToString("D"), new UpdateFacultyProfileInputModel
            {
                FacultyName = "Prof. Completely Renamed",
                Email = "renamed.prof@fpt.edu.vn"
            });

            var settingsA = await facultyService.GetAccountSettingsAsync(facultyA.FacultyId.ToString("D"), "activity");

            // Prior Course Logistics Updated log is preserved after rename, and Faculty B's log is strictly excluded
            Assert.Equal(2, settingsA.RecentSecurityLogs.Count);
            Assert.Contains(settingsA.RecentSecurityLogs, l => l.TargetEntity.Contains("FAC101"));
            Assert.Contains(settingsA.RecentSecurityLogs, l => l.Action == "Faculty Profile Updated");
            Assert.DoesNotContain(settingsA.RecentSecurityLogs, l => l.TargetEntity.Contains("FAC102"));
        }

        [Fact]
        public async Task UpdateCourseAsync_ChangingCreditsRecalculatesSubmittedStudentsGpaAndHistory()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH94001", "Credit Sync Student", "credit.sync@fpt.edu.vn", gpa: 3.67);
            var courseA = TestDbContextFactory.CreateCourse("CRD101", "Core Architecture", credits: 4);
            var courseB = TestDbContextFactory.CreateCourse("CRD102", "Elective Systems", credits: 2);

            var enrA = TestDbContextFactory.CreateEnrollment(student.Id, courseA.CourseId, status: "Submitted", totalScore: 95.0, letterGrade: "A+");
            var enrB = TestDbContextFactory.CreateEnrollment(student.Id, courseB.CourseId, status: "Submitted", totalScore: 72.0, letterGrade: "B");

            context.Students.Add(student);
            context.Courses.AddRange(courseA, courseB);
            context.Enrollments.AddRange(enrA, enrB);
            await context.SaveChangesAsync();

            var adminService = new SqlAdminService(context);

            // Change Course B from 2 credits -> 4 credits:
            // New GPA = (4*4.0 + 4*3.0) / 8 = 28 / 8 = 3.50
            var updateResult = await adminService.UpdateCourseAsync(new UpdateCourseInputModel
            {
                CourseId = courseB.CourseId,
                CourseCode = courseB.CourseCode,
                CourseName = courseB.CourseName,
                Credits = 4,
                ScheduleTime = courseB.ScheduleTime,
                Room = courseB.Room,
                FacultyId = null
            }, "Registrar Admin");

            Assert.True(updateResult.Success);

            var updatedStudent = await context.Students
                .AsNoTracking()
                .Include(s => s.GpaHistories)
                .SingleAsync(s => s.Id == student.Id);

            Assert.Equal(3.50, updatedStudent.Gpa);
            var termHistory = Assert.Single(updatedStudent.GpaHistories);
            Assert.Equal(3.50, termHistory.Gpa);
        }

        [Fact]
        public async Task NewStudentStanding_IsConsistentAcrossDashboardAndGrades_AndExportFilenamesAreSanitized()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH../95;01", "Brand New Student", "brand.new@fpt.edu.vn", gpa: 0.0);
            var course = TestDbContextFactory.CreateCourse("NEW101", "Intro Seminar", credits: 3);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "In Progress", totalScore: null, letterGrade: "N/A");

            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            await context.SaveChangesAsync();

            var studentService = new SqlStudentService(context);

            var dashboard = await studentService.GetDashboardDataAsync(student.Id.ToString("D"));
            var grades = await studentService.GetStudentGradesAsync(student.Id.ToString("D"));

            Assert.Equal("New Student", dashboard.AcademicStanding);
            Assert.Equal("New Student", grades.AcademicStanding);

            var (_, transcriptFileName) = await studentService.ExportGradesCsvAsync(student.Id.ToString("D"));
            var (_, attendanceFileName) = await studentService.ExportAttendanceCsvAsync(student.Id.ToString("D"));
            var (_, icsFileName) = await studentService.ExportScheduleIcsAsync(student.Id.ToString("D"));
            var (_, jsonFileName) = await studentService.ExportPersonalDataJsonAsync(student.Id.ToString("D"));

            foreach (var fileName in new[] { transcriptFileName, attendanceFileName, icsFileName, jsonFileName })
            {
                Assert.DoesNotContain("..", fileName);
                Assert.DoesNotContain("/", fileName);
                Assert.DoesNotContain("\\", fileName);
                Assert.DoesNotContain(";", fileName);
                Assert.Contains("BH9501", fileName);
            }

            Assert.Equal("Fallback", CsvExportHelper.SanitizeFileNameSegment("../../\\;*", "Fallback"));
        }
    }
}
