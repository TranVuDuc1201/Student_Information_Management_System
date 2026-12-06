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
    }
}
