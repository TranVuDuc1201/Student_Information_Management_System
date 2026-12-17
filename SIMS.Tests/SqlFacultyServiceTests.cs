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

        [Fact]
        public async Task SaveAttendanceSessionAsync_SyncOffAndSubmittedLockAndNoDuplicateAbsenceAlerts()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Sync", "sync@fpt.edu.vn");
            var studentDraft = TestDbContextFactory.CreateStudent("BH80020", "Draft Student", "draft.att@fpt.edu.vn");
            var studentSubmitted = TestDbContextFactory.CreateStudent("BH80021", "Submitted Student", "sub.att@fpt.edu.vn", gpa: 3.93);
            var course = TestDbContextFactory.CreateCourse("SYN101", "Sync Guard Course", 3, faculty.FacultyId);

            var enrDraft = TestDbContextFactory.CreateEnrollment(studentDraft.Id, course.CourseId, status: "In Progress");
            enrDraft.AttendanceScore = 7.5;
            var enrSubmitted = TestDbContextFactory.CreateEnrollment(studentSubmitted.Id, course.CourseId, status: "Submitted", totalScore: 95.0, letterGrade: "A+");
            enrSubmitted.AttendanceScore = 10.0;

            context.Faculties.Add(faculty);
            context.Students.AddRange(studentDraft, studentSubmitted);
            context.Courses.Add(course);
            context.Enrollments.AddRange(enrDraft, enrSubmitted);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            // 1. SyncAttendanceScoreToGradebook = false leaves AttendanceScore untouched
            var resNoSync = await service.SaveAttendanceSessionAsync(faculty.Email, new SaveAttendanceSessionInputModel
            {
                CourseId = course.CourseId,
                SessionNumber = 1,
                SessionDate = new DateTime(2026, 10, 20),
                TimeSlot = "09:00 - 11:30",
                Room = "Lab 101",
                SyncAttendanceScoreToGradebook = false,
                Entries = new List<StudentAttendanceEntryInput>
                {
                    new() { EnrollmentId = enrDraft.EnrollmentId, Status = "Absent" },
                    new() { EnrollmentId = enrSubmitted.EnrollmentId, Status = "Absent" }
                }
            });
            Assert.True(resNoSync.Success);
            Assert.Equal(7.5, (await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrDraft.EnrollmentId)).AttendanceScore);
            Assert.Equal(10.0, (await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrSubmitted.EnrollmentId)).AttendanceScore);
            Assert.Equal(2, await context.Notifications.CountAsync());

            // 2. Re-editing session 1 with Sync = true updates Draft row, protects Submitted row, and does NOT duplicate absence notifications
            var resSyncEdit = await service.SaveAttendanceSessionAsync(faculty.Email, new SaveAttendanceSessionInputModel
            {
                CourseId = course.CourseId,
                SessionNumber = 1,
                SessionDate = new DateTime(2026, 10, 20),
                TimeSlot = "09:00 - 11:30",
                Room = "Lab 102",
                SyncAttendanceScoreToGradebook = true,
                Entries = new List<StudentAttendanceEntryInput>
                {
                    new() { EnrollmentId = enrDraft.EnrollmentId, Status = "Absent" },
                    new() { EnrollmentId = enrSubmitted.EnrollmentId, Status = "Absent" }
                }
            });
            Assert.True(resSyncEdit.Success);
            Assert.Equal(0.0, (await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrDraft.EnrollmentId)).AttendanceScore);
            Assert.Equal(10.0, (await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrSubmitted.EnrollmentId)).AttendanceScore);
            Assert.Equal(95.0, (await context.Enrollments.AsNoTracking().SingleAsync(e => e.EnrollmentId == enrSubmitted.EnrollmentId)).TotalScore);
            Assert.Equal(2, await context.Notifications.CountAsync()); // Still 2, no duplicate alerts!
        }

        [Fact]
        public async Task SaveGradesAsync_AwayFromZeroGpaUpsertAndRevertSubmittedToDraftResetsGpaToZeroAndRejectsNaN()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Round", "round@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80025", gpa: 0.0);
            var course1 = TestDbContextFactory.CreateCourse("RND101", "1-Cr Course", 1, faculty.FacultyId);
            var course2 = TestDbContextFactory.CreateCourse("RND102", "3-Cr Course", 3, faculty.FacultyId);
            var enr1 = TestDbContextFactory.CreateEnrollment(student.Id, course1.CourseId, status: "Submitted", totalScore: 82.0, letterGrade: "A-"); // 3.7
            var enr2 = TestDbContextFactory.CreateEnrollment(student.Id, course2.CourseId, status: "In Progress");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.AddRange(course1, course2);
            context.Enrollments.AddRange(enr1, enr2);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            // Reject NaN
            var nanResult = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course2.CourseId,
                SubmitAction = "draft",
                Grades = new List<StudentGradeUpdateInput>
                {
                    new() { EnrollmentId = enr2.EnrollmentId, AttendanceScore = double.NaN }
                }
            });
            Assert.False(nanResult.Success);

            // Publish A+ (4.0): (1*3.7 + 3*4.0) / 4 = 3.925 -> 3.93 (AwayFromZero) + SemesterGpaHistory upsert
            var pubRes = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course2.CourseId,
                SubmitAction = "publish",
                Grades = new List<StudentGradeUpdateInput>
                {
                    new() { EnrollmentId = enr2.EnrollmentId, AttendanceScore = 10, MidtermScore = 28, AssignmentScore = 18, FinalScore = 36 }
                }
            });
            Assert.True(pubRes.Success);
            Assert.Equal(3.93, (await context.Students.AsNoTracking().SingleAsync(s => s.Id == student.Id)).Gpa);
            Assert.Single(await context.SemesterGpaHistories.AsNoTracking().Where(h => h.StudentId == student.Id && h.Gpa == 3.93).ToListAsync());

            // Revert both Submitted courses back to Draft -> GPA resets cleanly to 0.0
            var revert1 = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course1.CourseId,
                SubmitAction = "draft",
                AllowOverwriteSubmitted = true,
                Grades = new List<StudentGradeUpdateInput> { new() { EnrollmentId = enr1.EnrollmentId } }
            });
            var revert2 = await service.SaveGradesAsync(faculty.Email, new SaveGradebookInputModel
            {
                CourseId = course2.CourseId,
                SubmitAction = "draft",
                AllowOverwriteSubmitted = true,
                Grades = new List<StudentGradeUpdateInput> { new() { EnrollmentId = enr2.EnrollmentId } }
            });
            Assert.True(revert1.Success);
            Assert.True(revert2.Success);
            Assert.Equal(0.0, (await context.Students.AsNoTracking().SingleAsync(s => s.Id == student.Id)).Gpa);
        }

        [Fact]
        public async Task UpdateCourseLogisticsAsync_InvalidScheduleFormat_IsRejectedByScheduleParser()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Sched", "sched.fac@fpt.edu.vn");
            var course = TestDbContextFactory.CreateCourse("SCH101", "Schedule Guard", 3, faculty.FacultyId, scheduleTime: "Mon, Wed (09:00 - 11:00)");

            context.Faculties.Add(faculty);
            context.Courses.Add(course);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);
            var invalidRes = await service.UpdateCourseLogisticsAsync(faculty.Email, new UpdateCourseLogisticsInputModel
            {
                CourseId = course.CourseId,
                ScheduleTime = "MWF 9-11",
                Room = "Room 101"
            });

            Assert.False(invalidRes.Success);
            Assert.Contains("schedule format", invalidRes.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Mon, Wed (09:00 - 11:00)", (await context.Courses.AsNoTracking().SingleAsync(c => c.CourseId == course.CourseId)).ScheduleTime);
        }

        [Fact]
        public async Task AdvisingTicketStateMachine_BlocksClosedTicketMutationsAndFiltersPastMeetings()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Advise", "advise.fac@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH80030");
            var closedTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, ticketCode: "ADV-2026-301", status: "Closed");
            var pastMeetingTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, ticketCode: "ADV-2026-302", status: "Open");
            pastMeetingTicket.PreferredMeetingDate = DateTime.UtcNow.AddDays(-5);

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.SupportTickets.AddRange(closedTicket, pastMeetingTicket);
            await context.SaveChangesAsync();

            var service = new SqlFacultyService(context);

            var respondClosed = await service.RespondToAdvisingTicketAsync(faculty.Email, new RespondAdvisingTicketInputModel
            {
                TicketId = closedTicket.Id,
                Status = "Resolved",
                ResponseMessage = "Attempting to reopen closed ticket."
            });
            Assert.False(respondClosed.Success);
            Assert.Contains("Closed", respondClosed.Message, StringComparison.OrdinalIgnoreCase);

            var quickClosed = await service.QuickUpdateTicketStatusAsync(faculty.Email, new UpdateAdvisingStatusInputModel
            {
                TicketId = closedTicket.Id,
                Status = "In Review"
            });
            Assert.False(quickClosed.Success);

            var vm = await service.GetAdvisingRequestsAsync(faculty.Email);
            Assert.Equal(0, vm.UpcomingMeetingsCount);
            Assert.Empty(vm.UpcomingMeetings);
        }
    }
}
