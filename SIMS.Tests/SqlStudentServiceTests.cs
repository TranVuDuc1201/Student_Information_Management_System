using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlStudentServiceTests
    {
        [Fact]
        public async Task EnrollCourseAsync_ExceedsTwentyFourCreditCap_RejectsCleanlyWithoutPersisting()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70001", email: "cap.student@fpt.edu.vn");
            context.Students.Add(student);

            // Seed 6 courses x 4 credits = 24 credits (at cap)
            for (int i = 1; i <= 6; i++)
            {
                var c = TestDbContextFactory.CreateCourse($"CAP10{i}", $"Course {i}", credits: 4);
                context.Courses.Add(c);
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(student.Id, c.CourseId));
            }

            var extraCourse = TestDbContextFactory.CreateCourse("CAP201", "Overflow Course", credits: 3);
            context.Courses.Add(extraCourse);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            var result = await service.EnrollCourseAsync(student.Email, extraCourse.CourseId);

            Assert.False(result.Success);
            Assert.Contains("24-credit", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(6, await context.Enrollments.CountAsync(e => e.StudentId == student.Id));
        }

        [Fact]
        public async Task EnrollCourseAsync_AlreadyEnrolledCourse_RejectsDuplicateCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70002", email: "dup.student@fpt.edu.vn");
            var course = TestDbContextFactory.CreateCourse("DUP101", "Duplicate Guard Course", credits: 3);
            var existing = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId);

            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(existing);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            var result = await service.EnrollCourseAsync(student.Email, course.CourseId);

            Assert.False(result.Success);
            Assert.Contains("already enrolled", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await context.Enrollments.CountAsync(e => e.StudentId == student.Id));
        }

        [Fact]
        public async Task EnrollAndDropCourseAsync_ValidEnrollSucceedsAndGradedCourseDropIsBlocked()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70003", email: "flow.student@fpt.edu.vn");
            var openCourse = TestDbContextFactory.CreateCourse("NEW101", "New Elective", credits: 3);
            var gradedCourse = TestDbContextFactory.CreateCourse("GRD101", "Graded Core", credits: 4);
            var gradedEnrollment = TestDbContextFactory.CreateEnrollment(
                student.Id,
                gradedCourse.CourseId,
                status: "Submitted",
                totalScore: 88.0,
                letterGrade: "A");

            context.Students.Add(student);
            context.Courses.AddRange(openCourse, gradedCourse);
            context.Enrollments.Add(gradedEnrollment);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            // 1. Valid enrollment succeeds
            var enrollResult = await service.EnrollCourseAsync(student.Email, openCourse.CourseId);
            Assert.True(enrollResult.Success);
            Assert.True(await context.Enrollments.AnyAsync(e => e.StudentId == student.Id && e.CourseId == openCourse.CourseId));
            Assert.True(await context.Notifications.AnyAsync(n => n.StudentId == student.Id && n.Category == "Enrollment"));

            // 2. Attempting to drop a graded course is blocked cleanly
            var dropResult = await service.DropCourseAsync(student.Email, gradedEnrollment.EnrollmentId);
            Assert.False(dropResult.Success);
            Assert.Contains("finalized", dropResult.Message, StringComparison.OrdinalIgnoreCase);
            Assert.True(await context.Enrollments.AnyAsync(e => e.EnrollmentId == gradedEnrollment.EnrollmentId));
        }

        [Fact]
        public async Task EnrollAndDropCourseAsync_NonActiveStudent_IsBlocked()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70004", email: "susp.student@fpt.edu.vn", status: "Suspended");
            var course1 = TestDbContextFactory.CreateCourse("SUS101", "Suspended Test 1", credits: 3);
            var course2 = TestDbContextFactory.CreateCourse("SUS102", "Suspended Test 2", credits: 3);
            var existingEnrollment = TestDbContextFactory.CreateEnrollment(student.Id, course1.CourseId);

            context.Students.Add(student);
            context.Courses.AddRange(course1, course2);
            context.Enrollments.Add(existingEnrollment);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            var enrollResult = await service.EnrollCourseAsync(student.Email, course2.CourseId);
            Assert.False(enrollResult.Success);
            Assert.Contains("active", enrollResult.Message, StringComparison.OrdinalIgnoreCase);

            var dropResult = await service.DropCourseAsync(student.Email, existingEnrollment.EnrollmentId);
            Assert.False(dropResult.Success);
            Assert.Contains("active", dropResult.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GetAccountSettingsAsync_SimilarStudentNames_DoesNotLeakAuditLogs()
        {
            using var context = TestDbContextFactory.CreateContext();
            var studentA = TestDbContextFactory.CreateStudent("BH70010", fullName: "Nguyen Van An", email: "an.nv@fpt.edu.vn");
            var studentB = TestDbContextFactory.CreateStudent("BH70011", fullName: "Nguyen Van Anh", email: "anh.nv@fpt.edu.vn");
            context.Students.AddRange(studentA, studentB);

            context.AuditLogs.Add(new SIMS.Models.Entities.AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Password Changed",
                PerformedBy = "Nguyen Van Anh (BH70011)",
                Role = "Student",
                TargetEntity = "Student: BH70011",
                Timestamp = DateTime.UtcNow,
                Severity = "Warning"
            });
            context.AuditLogs.Add(new SIMS.Models.Entities.AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Course Enrolled",
                PerformedBy = "Nguyen Van An (BH70010)",
                Role = "Student",
                TargetEntity = "Course: APDP301",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var settingsA = await service.GetAccountSettingsAsync(studentA.Email);

            Assert.Single(settingsA.RecentSecurityLogs);
            Assert.Equal("Course Enrolled", settingsA.RecentSecurityLogs[0].Action);
        }

        [Fact]
        public async Task EnrollCourseAsync_ScheduleOverlapWithExistingCourse_RejectsEnrollment()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70020", email: "clash.student@fpt.edu.vn");
            var existingCourse = TestDbContextFactory.CreateCourse("CLH101", "Morning Algorithms", credits: 3);
            existingCourse.ScheduleTime = "Mon, Wed (09:00 - 11:00)";
            var overlappingCourse = TestDbContextFactory.CreateCourse("CLH102", "Overlapping Networks", credits: 3);
            overlappingCourse.ScheduleTime = "Wed, Fri (10:00 - 12:00)";

            context.Students.Add(student);
            context.Courses.AddRange(existingCourse, overlappingCourse);
            context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(student.Id, existingCourse.CourseId));
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var result = await service.EnrollCourseAsync(student.Email, overlappingCourse.CourseId);

            Assert.False(result.Success);
            Assert.Contains("conflict", result.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DropCourseAsync_WithRecordedAttendance_IsBlocked()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70021", email: "att.student@fpt.edu.vn");
            var course = TestDbContextFactory.CreateCourse("ATT101", "Attendance Guard", credits: 3);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "In Progress");
            var attendance = new SIMS.Models.Entities.AttendanceRecord
            {
                Id = Guid.NewGuid(),
                EnrollmentId = enrollment.EnrollmentId,
                SessionNumber = 1,
                SessionDate = DateTime.UtcNow.Date,
                TimeSlot = "09:00 - 11:00",
                Room = "Lab 101",
                Status = "Present",
                RecordedAt = DateTime.UtcNow
            };

            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            context.AttendanceRecords.Add(attendance);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var result = await service.DropCourseAsync(student.Email, enrollment.EnrollmentId);

            Assert.False(result.Success);
            Assert.Contains("attendance", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.True(await context.Enrollments.AnyAsync(e => e.EnrollmentId == enrollment.EnrollmentId));
        }
    }
}
