using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlFacultyServiceTests
    {
        [Fact]
        public async Task SaveGradesAsync_CrossFacultyIdorAttempt_RejectedWithZeroDbMutations()
        {
            using var context = TestDbContextFactory.CreateContext();
            var facultyA = TestDbContextFactory.CreateFaculty("Dr. Faculty A", "faculty.a@fpt.edu.vn");
            var facultyB = TestDbContextFactory.CreateFaculty("Dr. Faculty B", "faculty.b@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80001", gpa: 3.10);
            var courseB = TestDbContextFactory.CreateCourse("CS499", "Faculty B Course", 3, facultyB.FacultyId);
            var enrollmentB = TestDbContextFactory.CreateEnrollment(student.Id, courseB.CourseId, status: "In Progress");

            context.Faculties.AddRange(facultyA, facultyB);
            context.Students.Add(student);
            context.Courses.Add(courseB);
            context.Enrollments.Add(enrollmentB);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var result = await service.SaveGradesAsync(facultyA.Email, new SaveGradebookInputModel
            {
                CourseId = courseB.CourseId,
                Grades = new List<StudentGradeUpdateInput>
                {
                    new()
                    {
                        EnrollmentId = enrollmentB.EnrollmentId,
                        AttendanceScore = 10,
                        MidtermScore = 25,
                        AssignmentScore = 18,
                        FinalScore = 35
                    }
                }
            });

            Assert.False(result.Success);
            Assert.Contains("Access denied", result.Message, StringComparison.OrdinalIgnoreCase);

            var unchangedEnrollment = await context.Enrollments.AsNoTracking()
                .SingleAsync(e => e.EnrollmentId == enrollmentB.EnrollmentId);
            Assert.Null(unchangedEnrollment.TotalScore);
            Assert.Equal("In Progress", unchangedEnrollment.Status);
            Assert.Equal(0, await context.Notifications.CountAsync());
            Assert.Equal(0, await context.AuditLogs.CountAsync());
        }

        [Fact]
        public async Task SaveAttendanceSessionAsync_CrossFacultyIdorAttempt_RejectedWithZeroDbMutations()
        {
            using var context = TestDbContextFactory.CreateContext();
            var facultyA = TestDbContextFactory.CreateFaculty("Dr. Faculty A", "faculty.a@fpt.edu.vn");
            var facultyB = TestDbContextFactory.CreateFaculty("Dr. Faculty B", "faculty.b@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80002");
            var courseB = TestDbContextFactory.CreateCourse("SE499", "Faculty B Attendance Course", 3, facultyB.FacultyId);
            var enrollmentB = TestDbContextFactory.CreateEnrollment(student.Id, courseB.CourseId);

            context.Faculties.AddRange(facultyA, facultyB);
            context.Students.Add(student);
            context.Courses.Add(courseB);
            context.Enrollments.Add(enrollmentB);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var result = await service.SaveAttendanceSessionAsync(facultyA.Email, new SaveAttendanceSessionInputModel
            {
                CourseId = courseB.CourseId,
                SessionNumber = 1,
                SessionDate = new DateTime(2026, 10, 20),
                TimeSlot = "09:00 - 11:30",
                Room = "Lab 402",
                SyncAttendanceScoreToGradebook = true,
                Entries = new List<StudentAttendanceEntryInput>
                {
                    new()
                    {
                        EnrollmentId = enrollmentB.EnrollmentId,
                        Status = "Absent",
                        InstructorNote = "Tampered attendance"
                    }
                }
            });

            Assert.False(result.Success);
            Assert.Contains("Access denied", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await context.AttendanceRecords.CountAsync());
            Assert.Equal(0, await context.Notifications.CountAsync());
            Assert.Equal(0, await context.AuditLogs.CountAsync());
        }

        [Fact]
        public async Task SendDirectStudentMessageAsync_CrossFacultyIdorAttempt_RejectedWithZeroDbMutations()
        {
            using var context = TestDbContextFactory.CreateContext();
            var facultyA = TestDbContextFactory.CreateFaculty("Dr. Faculty A", "faculty.a@fpt.edu.vn");
            var facultyB = TestDbContextFactory.CreateFaculty("Dr. Faculty B", "faculty.b@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80003");
            var courseB = TestDbContextFactory.CreateCourse("AI499", "Faculty B AI Course", 3, facultyB.FacultyId);
            var enrollmentB = TestDbContextFactory.CreateEnrollment(student.Id, courseB.CourseId);

            context.Faculties.AddRange(facultyA, facultyB);
            context.Students.Add(student);
            context.Courses.Add(courseB);
            context.Enrollments.Add(enrollmentB);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var result = await service.SendDirectStudentMessageAsync(facultyA.Email, new SendStudentMessageInputModel
            {
                EnrollmentId = enrollmentB.EnrollmentId,
                Category = "Notice",
                Title = "Unauthorized Ping",
                Message = "Should never be delivered."
            });

            Assert.False(result.Success);
            Assert.Contains("Access denied", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await context.Notifications.CountAsync());
            Assert.Equal(0, await context.AuditLogs.CountAsync());
        }

        [Fact]
        public async Task RespondToAdvisingTicketAsync_CrossFacultyIdorAttempt_RejectedWithZeroDbMutations()
        {
            using var context = TestDbContextFactory.CreateContext();
            var facultyA = TestDbContextFactory.CreateFaculty("Dr. Faculty A", "faculty.a@fpt.edu.vn");
            var facultyB = TestDbContextFactory.CreateFaculty("Dr. Faculty B", "faculty.b@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80004");
            var ticketForB = TestDbContextFactory.CreateSupportTicket(
                student.Id,
                facultyB.FacultyId,
                ticketCode: "ADV-2026-999",
                status: "Open");

            context.Faculties.AddRange(facultyA, facultyB);
            context.Students.Add(student);
            context.SupportTickets.Add(ticketForB);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var result = await service.RespondToAdvisingTicketAsync(facultyA.Email, new RespondAdvisingTicketInputModel
            {
                TicketId = ticketForB.Id,
                Status = "Resolved",
                ResponseMessage = "Unauthorized advisor response attempt."
            });

            Assert.False(result.Success);
            Assert.Contains("Access denied", result.Message, StringComparison.OrdinalIgnoreCase);

            var unchangedTicket = await context.SupportTickets.AsNoTracking()
                .SingleAsync(t => t.Id == ticketForB.Id);
            Assert.Equal("Open", unchangedTicket.Status);
            Assert.Null(unchangedTicket.ResponseMessage);
            Assert.Equal(0, await context.Notifications.CountAsync());
            Assert.Equal(0, await context.AuditLogs.CountAsync());
        }

        [Fact]
        public async Task SaveGradesAsync_ValidTenThirtyTwentyFortyScores_UpdatesEnrollmentStudentGpaAndPersistsNotification()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Michael Vance", "vance@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80005", gpa: 2.00);
            var course1 = TestDbContextFactory.CreateCourse("APDP301", "Applied Programming", 4, faculty.FacultyId);
            var course2 = TestDbContextFactory.CreateCourse("CS402", "Cloud Architecture", 3, faculty.FacultyId);

            // Existing submitted course: 3 credits, 82.0 (A- -> 3.7)
            var existingEnrollment = TestDbContextFactory.CreateEnrollment(
                student.Id,
                course2.CourseId,
                status: "Submitted",
                totalScore: 82.0,
                letterGrade: "A-");
            // Target course to grade: 4 credits, 9.5 + 27.0 + 18.5 + 37.0 = 92.0 (A+ -> 4.0)
            var targetEnrollment = TestDbContextFactory.CreateEnrollment(student.Id, course1.CourseId, status: "In Progress");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.AddRange(course1, course2);
            context.Enrollments.AddRange(existingEnrollment, targetEnrollment);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var result = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course1.CourseId,
                Grades = new List<StudentGradeUpdateInput>
                {
                    new()
                    {
                        EnrollmentId = targetEnrollment.EnrollmentId,
                        AttendanceScore = 9.5,
                        MidtermScore = 27.0,
                        AssignmentScore = 18.5,
                        FinalScore = 37.0,
                        Note = "Excellent architecture project."
                    }
                }
            });

            Assert.True(result.Success);

            var updatedEnrollment = await context.Enrollments.AsNoTracking()
                .SingleAsync(e => e.EnrollmentId == targetEnrollment.EnrollmentId);
            Assert.Equal(92.0, updatedEnrollment.TotalScore);
            Assert.Equal("A+", updatedEnrollment.LetterGrade);
            Assert.Equal("Submitted", updatedEnrollment.Status);
            Assert.Equal("Excellent architecture project.", updatedEnrollment.Note);

            // Weighted GPA = (4*4.0 + 3*3.7) / 7 = 27.1 / 7 = 3.87
            var updatedStudent = await context.Students.AsNoTracking()
                .SingleAsync(s => s.Id == student.Id);
            Assert.Equal(3.87, updatedStudent.Gpa, precision: 2);

            var notification = await context.Notifications.AsNoTracking()
                .SingleAsync(n => n.StudentId == student.Id);
            Assert.Equal("Grade", notification.Category);
            Assert.Contains("APDP301", notification.Title);
            Assert.Contains("A+", notification.Message);

            var auditLog = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal("Faculty Grades Submitted", auditLog.Action);
            Assert.Equal("Faculty", auditLog.Role);
        }

        [Fact]
        public async Task SaveGradesAsync_DraftActionWithPartialScores_PreservesNullsAndDoesNotPublishOrAlterGpa()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Draft", "draft@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80010", gpa: 3.50);
            var course = TestDbContextFactory.CreateCourse("DRF101", "Draft Course", 3, faculty.FacultyId);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "In Progress");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);
            var result = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course.CourseId,
                SubmitAction = "draft",
                Grades = new List<StudentGradeUpdateInput>
                {
                    new()
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        AttendanceScore = 9.0,
                        MidtermScore = 24.0,
                        AssignmentScore = null,
                        FinalScore = null,
                        Note = "Midterm saved as draft"
                    }
                }
            });

            Assert.True(result.Success);

            var saved = await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrollment.EnrollmentId);
            Assert.Equal("Draft", saved.Status);
            Assert.Equal(9.0, saved.AttendanceScore);
            Assert.Equal(24.0, saved.MidtermScore);
            Assert.Null(saved.AssignmentScore);
            Assert.Null(saved.FinalScore);
            Assert.Null(saved.TotalScore);
            Assert.Equal("N/A", saved.LetterGrade);

            var reloadedStudent = await context.Students.AsNoTracking().SingleAsync(s => s.Id == student.Id);
            Assert.Equal(3.50, reloadedStudent.Gpa);
            Assert.Equal(0, await context.Notifications.CountAsync());
        }

        [Fact]
        public async Task SaveGradesAsync_PublishActionWithIncompleteScores_RejectsCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Pub", "pub@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80011", gpa: 0.00);
            var course = TestDbContextFactory.CreateCourse("PUB101", "Publish Course", 3, faculty.FacultyId);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "Draft");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);
            var result = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course.CourseId,
                SubmitAction = "publish",
                Grades = new List<StudentGradeUpdateInput>
                {
                    new()
                    {
                        EnrollmentId = enrollment.EnrollmentId,
                        AttendanceScore = 9.0,
                        MidtermScore = 24.0,
                        AssignmentScore = null,
                        FinalScore = null
                    }
                }
            });

            Assert.False(result.Success);
            Assert.Contains("all 4", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await context.Notifications.CountAsync());
        }
    }
}
