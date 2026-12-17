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
    public class SqlAdminEnrollmentTests
    {
        private const string TestAdminActor = "Duc Tran (adminduc000@gmail.com)";

        [Fact]
        public async Task AssignStudentsToCourseAsync_SingleActiveStudent_SucceedsWithEnrollmentNotificationAndAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80001", "Nguyen Minh Anh", "anh.nm@fpt.edu.vn", status: "Active");
            var course = TestDbContextFactory.CreateCourse("SE301", "Software Testing", credits: 3, scheduleTime: "Mon, Wed (09:00 - 11:00)");

            context.Students.Add(student);
            context.Courses.Add(course);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignStudentsToCourseAsync(course.CourseId, new List<Guid> { student.Id }, TestAdminActor);

            Assert.True(result.Success);
            Assert.Equal(1, result.AssignedCount);
            Assert.Empty(result.SkippedItems);

            var enrollment = await context.Enrollments.AsNoTracking().SingleAsync();
            Assert.Equal(student.Id, enrollment.StudentId);
            Assert.Equal(course.CourseId, enrollment.CourseId);
            Assert.Equal("In Progress", enrollment.Status);

            var notification = await context.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(student.Id, notification.StudentId);
            Assert.Equal("Enrollment", notification.Category);
            Assert.Contains("SE301", notification.Title);

            var audit = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal(TestAdminActor, audit.PerformedBy);
            Assert.Equal("Admin", audit.Role);
            Assert.Contains("SE301", audit.TargetEntity);
            Assert.Contains("BH80001", audit.TargetEntity);
        }

        [Fact]
        public async Task AssignStudentsToCourseAsync_BulkMultipleStudents_CreatesEnrollmentsNotificationsAndAdminAuditLogs()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student1 = TestDbContextFactory.CreateStudent("BH80011", "Student Alpha", "alpha@fpt.edu.vn", status: "Active");
            var student2 = TestDbContextFactory.CreateStudent("BH80012", "Student Beta", "beta@fpt.edu.vn", status: "Active");
            var student3 = TestDbContextFactory.CreateStudent("BH80013", "Student Gamma", "gamma@fpt.edu.vn", status: "Active");
            var course = TestDbContextFactory.CreateCourse("CS410", "Distributed Systems", credits: 4, scheduleTime: "Tue, Thu (10:00 - 12:00)");

            context.Students.AddRange(student1, student2, student3);
            context.Courses.Add(course);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignStudentsToCourseAsync(
                course.CourseId,
                new List<Guid> { student1.Id, student2.Id, student3.Id },
                TestAdminActor);

            Assert.True(result.Success);
            Assert.Equal(3, result.AssignedCount);
            Assert.Empty(result.SkippedItems);

            var enrollments = await context.Enrollments.AsNoTracking().Where(e => e.CourseId == course.CourseId).ToListAsync();
            Assert.Equal(3, enrollments.Count);

            var notifications = await context.Notifications.AsNoTracking().ToListAsync();
            Assert.Equal(3, notifications.Count);
            Assert.Contains(notifications, n => n.StudentId == student1.Id && n.Category == "Enrollment");
            Assert.Contains(notifications, n => n.StudentId == student2.Id && n.Category == "Enrollment");
            Assert.Contains(notifications, n => n.StudentId == student3.Id && n.Category == "Enrollment");

            var logs = await context.AuditLogs.AsNoTracking().ToListAsync();
            Assert.Equal(3, logs.Count);
            Assert.All(logs, log =>
            {
                Assert.Equal(TestAdminActor, log.PerformedBy);
                Assert.NotEqual("System Administrator", log.PerformedBy);
                Assert.Equal("Admin", log.Role);
            });
        }

        [Fact]
        public async Task AssignCourses_SuspendedOrGraduatedStudents_AreRejected()
        {
            using var context = TestDbContextFactory.CreateContext();
            var suspended = TestDbContextFactory.CreateStudent("BH80021", "Suspended Student", "susp@fpt.edu.vn", status: "Suspended");
            var graduated = TestDbContextFactory.CreateStudent("BH80022", "Graduated Student", "grad@fpt.edu.vn", status: "Graduated");
            var course = TestDbContextFactory.CreateCourse("SE302", "Software Architecture", credits: 3);

            context.Students.AddRange(suspended, graduated);
            context.Courses.Add(course);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Bulk by-course rejects both non-active students
            var bulkResult = await service.AssignStudentsToCourseAsync(
                course.CourseId,
                new List<Guid> { suspended.Id, graduated.Id },
                TestAdminActor);

            Assert.False(bulkResult.Success);
            Assert.Equal(0, bulkResult.AssignedCount);
            Assert.Equal(2, bulkResult.SkippedItems.Count);
            Assert.Contains(bulkResult.SkippedItems, s => s.Reason.Contains("Suspended", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(bulkResult.SkippedItems, s => s.Reason.Contains("Graduated", StringComparison.OrdinalIgnoreCase));

            // By-student also rejects suspended and graduated students
            var byStudentSusp = await service.AssignCoursesToStudentAsync(suspended.Id, new List<Guid> { course.CourseId }, TestAdminActor);
            Assert.False(byStudentSusp.Success);
            Assert.Contains("Suspended", byStudentSusp.Message, StringComparison.OrdinalIgnoreCase);

            var byStudentGrad = await service.AssignCoursesToStudentAsync(graduated.Id, new List<Guid> { course.CourseId }, TestAdminActor);
            Assert.False(byStudentGrad.Success);
            Assert.Contains("Graduated", byStudentGrad.Message, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(0, await context.Enrollments.CountAsync());
        }

        [Fact]
        public async Task AssignStudentsToCourseAsync_DuplicateEnrollment_IsRejectedCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80031", "Dup Student", "dup.admin@fpt.edu.vn", status: "Active");
            var course = TestDbContextFactory.CreateCourse("DUP201", "Duplicate Guard", credits: 3);
            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId));
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignStudentsToCourseAsync(course.CourseId, new List<Guid> { student.Id }, TestAdminActor);

            Assert.False(result.Success);
            Assert.Equal(0, result.AssignedCount);
            Assert.Single(result.SkippedItems);
            Assert.Contains("already enrolled", result.SkippedItems[0].Reason, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await context.Enrollments.CountAsync());
        }

        [Fact]
        public async Task AssignStudentsToCourseAsync_ExceedsFortyStudentCapacity_PreventsAssignment()
        {
            using var context = TestDbContextFactory.CreateContext();
            var course = TestDbContextFactory.CreateCourse("CAP400", "Full Capacity Course", credits: 3, scheduleTime: "Mon, Wed (14:00 - 16:00)");
            context.Courses.Add(course);

            // Seed 39 existing enrollments
            for (int i = 1; i <= 39; i++)
            {
                var s = TestDbContextFactory.CreateStudent($"BH81{i:000}", $"Enrolled {i}", $"enrolled{i}@fpt.edu.vn");
                context.Students.Add(s);
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(s.Id, course.CourseId));
            }

            var candidate1 = TestDbContextFactory.CreateStudent("BH81901", "Candidate 1", "cand1@fpt.edu.vn");
            var candidate2 = TestDbContextFactory.CreateStudent("BH81902", "Candidate 2", "cand2@fpt.edu.vn");
            context.Students.AddRange(candidate1, candidate2);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // 39 + 2 = 41 > 40 -> must be prevented
            var overflowBulk = await service.AssignStudentsToCourseAsync(
                course.CourseId,
                new List<Guid> { candidate1.Id, candidate2.Id },
                TestAdminActor);

            Assert.False(overflowBulk.Success);
            Assert.Equal(0, overflowBulk.AssignedCount);
            Assert.Contains("capacity", overflowBulk.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(39, await context.Enrollments.CountAsync(e => e.CourseId == course.CourseId));

            // 39 + 1 = 40 -> succeeds
            var exactFit = await service.AssignStudentsToCourseAsync(
                course.CourseId,
                new List<Guid> { candidate1.Id },
                TestAdminActor);

            Assert.True(exactFit.Success);
            Assert.Equal(40, await context.Enrollments.CountAsync(e => e.CourseId == course.CourseId));

            // 40 + 1 = 41 -> rejected via both by-course and by-student
            var overSingle = await service.AssignCoursesToStudentAsync(
                candidate2.Id,
                new List<Guid> { course.CourseId },
                TestAdminActor);

            Assert.False(overSingle.Success);
            Assert.Contains("capacity", overSingle.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(40, await context.Enrollments.CountAsync(e => e.CourseId == course.CourseId));
        }

        [Fact]
        public async Task AssignCourses_ExceedsTwentyFourActiveCreditLimit_PreventsAssignmentWhileExcludingSubmittedCredits()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80041", "Credit Cap Student", "creditcap@fpt.edu.vn", status: "Active");
            var gradStudent = TestDbContextFactory.CreateStudent("BH80042", "Completed Credits Student", "completed@fpt.edu.vn", status: "Active");
            var archivedStudent = TestDbContextFactory.CreateStudent("BH80043", "Archived Student", "arch.enr@fpt.edu.vn", status: "Archived");
            context.Students.AddRange(student, gradStudent, archivedStudent);

            // 6 In Progress courses x 4 credits = 24 active credits (at cap)
            for (int i = 1; i <= 6; i++)
            {
                var c = TestDbContextFactory.CreateCourse($"CRD10{i}", $"Core Course {i}", credits: 4, scheduleTime: $"Mon ({7 + i}:00 - {8 + i}:00)");
                context.Courses.Add(c);
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(student.Id, c.CourseId, status: "In Progress"));
                // Same 24 credits as Submitted (completed) for gradStudent -> should NOT block new active term courses
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(gradStudent.Id, c.CourseId, status: "Submitted", totalScore: 88, letterGrade: "A"));
            }

            var overflowCourse = TestDbContextFactory.CreateCourse("CRD201", "Overflow Elective", credits: 3, scheduleTime: "Fri (15:00 - 17:00)");
            context.Courses.Add(overflowCourse);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            var byCourseResult = await service.AssignStudentsToCourseAsync(overflowCourse.CourseId, new List<Guid> { student.Id }, TestAdminActor);
            Assert.False(byCourseResult.Success);
            Assert.Contains("24-credit", byCourseResult.Message, StringComparison.OrdinalIgnoreCase);

            var byStudentResult = await service.AssignCoursesToStudentAsync(student.Id, new List<Guid> { overflowCourse.CourseId }, TestAdminActor);
            Assert.False(byStudentResult.Success);
            Assert.Contains("24-credit", byStudentResult.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(6, await context.Enrollments.CountAsync(e => e.StudentId == student.Id));

            // Completed (Submitted) courses must NOT count toward the 24 active-term credit cap
            var completedCanTakeMore = await service.AssignCoursesToStudentAsync(gradStudent.Id, new List<Guid> { overflowCourse.CourseId }, TestAdminActor);
            Assert.True(completedCanTakeMore.Success);
            Assert.Equal(1, completedCanTakeMore.AssignedCount);

            // Archived student must be blocked from course assignment
            var archivedBlocked = await service.AssignStudentsToCourseAsync(overflowCourse.CourseId, new List<Guid> { archivedStudent.Id }, TestAdminActor);
            Assert.False(archivedBlocked.Success);
            Assert.Contains("Archived", archivedBlocked.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task AssignCourses_ScheduleConflictWithActiveCourse_PreventsAssignmentAndReportsConflictingCourse()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80051", "Schedule Guard Student", "sched@fpt.edu.vn", status: "Active");
            var existingActive = TestDbContextFactory.CreateCourse("CS402", "Cloud Microservices", credits: 3, scheduleTime: "Mon, Wed (09:00 - 11:30)");
            var conflictingCourse = TestDbContextFactory.CreateCourse("SE405", "Overlapping DevOps", credits: 3, scheduleTime: "Wed, Fri (10:30 - 12:30)");
            var submittedCourse = TestDbContextFactory.CreateCourse("OLD101", "Completed Past Course", credits: 3, scheduleTime: "Tue, Thu (14:00 - 16:00)");
            var sameSlotAsSubmitted = TestDbContextFactory.CreateCourse("NEW202", "New Tue/Thu Course", credits: 3, scheduleTime: "Tue, Thu (14:00 - 16:00)");

            context.Students.Add(student);
            context.Courses.AddRange(existingActive, conflictingCourse, submittedCourse, sameSlotAsSubmitted);
            context.Enrollments.AddRange(
                TestDbContextFactory.CreateEnrollment(student.Id, existingActive.CourseId, status: "In Progress"),
                TestDbContextFactory.CreateEnrollment(student.Id, submittedCourse.CourseId, status: "Submitted", totalScore: 90, letterGrade: "A"));
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Conflict against active (non-Submitted) course is rejected and names CS402
            var conflictResult = await service.AssignStudentsToCourseAsync(conflictingCourse.CourseId, new List<Guid> { student.Id }, TestAdminActor);
            Assert.False(conflictResult.Success);
            Assert.Contains("CS402", conflictResult.Message);
            Assert.Contains("conflict", conflictResult.Message, StringComparison.OrdinalIgnoreCase);

            // Same slot as a Submitted course is allowed
            var allowedResult = await service.AssignCoursesToStudentAsync(student.Id, new List<Guid> { sameSlotAsSubmitted.CourseId }, TestAdminActor);
            Assert.True(allowedResult.Success);
            Assert.Equal(1, allowedResult.AssignedCount);
        }

        [Fact]
        public async Task UnassignEnrollmentAsync_CleanEnrollmentWithoutGradesOrAttendance_SucceedsWithNotificationAndAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80061", "Clean Removal Student", "clean.rm@fpt.edu.vn");
            var course = TestDbContextFactory.CreateCourse("RM101", "Removable Course", credits: 3);
            var enrollment = TestDbContextFactory.CreateEnrollment(student.Id, course.CourseId, status: "In Progress");

            context.Students.Add(student);
            context.Courses.Add(course);
            context.Enrollments.Add(enrollment);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var (success, message) = await service.UnassignEnrollmentAsync(enrollment.EnrollmentId, TestAdminActor);

            Assert.True(success);
            Assert.Contains("RM101", message);
            Assert.False(await context.Enrollments.AnyAsync(e => e.EnrollmentId == enrollment.EnrollmentId));

            var notification = await context.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(student.Id, notification.StudentId);
            Assert.Equal("Enrollment", notification.Category);
            Assert.Contains("RM101", notification.Title);

            var audit = await context.AuditLogs.AsNoTracking().SingleAsync();
            Assert.Equal(TestAdminActor, audit.PerformedBy);
            Assert.Equal("Warning", audit.Severity);
            Assert.Equal("Admin", audit.Role);
        }

        [Fact]
        public async Task UnassignEnrollmentAsync_WithAttendanceComponentScoreOrSubmittedGrade_IsBlocked()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH80071", "Protected Records Student", "protected@fpt.edu.vn");
            var courseAtt = TestDbContextFactory.CreateCourse("PRT101", "Has Attendance", credits: 3);
            var courseMidterm = TestDbContextFactory.CreateCourse("PRT102", "Has Midterm Score", credits: 3);
            var courseSubmitted = TestDbContextFactory.CreateCourse("PRT103", "Already Submitted", credits: 3);

            var enrollAtt = TestDbContextFactory.CreateEnrollment(student.Id, courseAtt.CourseId, status: "In Progress");
            var enrollMidterm = TestDbContextFactory.CreateEnrollment(student.Id, courseMidterm.CourseId, status: "In Progress");
            enrollMidterm.MidtermScore = 24.5;
            var enrollSubmitted = TestDbContextFactory.CreateEnrollment(student.Id, courseSubmitted.CourseId, status: "Submitted", totalScore: 85.0, letterGrade: "A-");

            var attendanceRecord = TestDbContextFactory.CreateAttendanceRecord(enrollAtt.EnrollmentId, sessionNumber: 1, status: "Present");

            context.Students.Add(student);
            context.Courses.AddRange(courseAtt, courseMidterm, courseSubmitted);
            context.Enrollments.AddRange(enrollAtt, enrollMidterm, enrollSubmitted);
            context.AttendanceRecords.Add(attendanceRecord);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // 1. Blocked due to AttendanceRecord
            var resAtt = await service.UnassignEnrollmentAsync(enrollAtt.EnrollmentId, TestAdminActor);
            Assert.False(resAtt.Success);
            Assert.Contains("attendance", resAtt.Message, StringComparison.OrdinalIgnoreCase);

            // 2. Blocked due to MidtermScore component
            var resMidterm = await service.UnassignEnrollmentAsync(enrollMidterm.EnrollmentId, TestAdminActor);
            Assert.False(resMidterm.Success);
            Assert.Contains("component", resMidterm.Message, StringComparison.OrdinalIgnoreCase);

            // 3. Blocked due to Submitted status
            var resSubmitted = await service.UnassignEnrollmentAsync(enrollSubmitted.EnrollmentId, TestAdminActor);
            Assert.False(resSubmitted.Success);
            Assert.Contains("submitted", resSubmitted.Message, StringComparison.OrdinalIgnoreCase);

            // Verify all 3 protected enrollments remain intact
            Assert.Equal(3, await context.Enrollments.CountAsync(e => e.StudentId == student.Id));
        }

        [Fact]
        public async Task GetEnrollmentWorkspaceAsync_BothModes_ReportsEligibilityGuardsAndCanRemoveAccurately()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Workspace", "ws@fpt.edu.vn");
            var activeA = TestDbContextFactory.CreateStudent("BH80081", "Active A", "a@fpt.edu.vn", program: "Software Engineering", status: "Active");
            var activeB = TestDbContextFactory.CreateStudent("BH80082", "Active B", "b@fpt.edu.vn", program: "Cybersecurity", status: "Active");
            var suspendedC = TestDbContextFactory.CreateStudent("BH80083", "Suspended C", "c@fpt.edu.vn", program: "Software Engineering", status: "Suspended");

            var targetCourse = TestDbContextFactory.CreateCourse("WS101", "Target Course", credits: 4, facultyId: faculty.FacultyId, scheduleTime: "Mon, Wed (09:00 - 11:00)");
            var clashCourse = TestDbContextFactory.CreateCourse("WS102", "Clashing Course", credits: 3, facultyId: faculty.FacultyId, scheduleTime: "Mon (10:00 - 12:00)");

            var enrolledWithScore = TestDbContextFactory.CreateEnrollment(activeA.Id, targetCourse.CourseId, status: "In Progress");
            enrolledWithScore.AssignmentScore = 17.0;
            var activeBClash = TestDbContextFactory.CreateEnrollment(activeB.Id, clashCourse.CourseId, status: "In Progress");

            context.Faculties.Add(faculty);
            context.Students.AddRange(activeA, activeB, suspendedC);
            context.Courses.AddRange(targetCourse, clashCourse);
            context.Enrollments.AddRange(enrolledWithScore, activeBClash);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);

            // Mode 1: by-course
            var byCourseVm = await service.GetEnrollmentWorkspaceAsync("by-course", courseId: targetCourse.CourseId);
            Assert.Equal("by-course", byCourseVm.ViewMode);
            Assert.NotNull(byCourseVm.SelectedCourse);
            Assert.Single(byCourseVm.EnrolledStudents);
            Assert.False(byCourseVm.EnrolledStudents[0].CanRemove);
            Assert.False(string.IsNullOrWhiteSpace(byCourseVm.EnrolledStudents[0].CannotRemoveReason));

            // Eligible list contains only Active unassigned students (activeB, NOT suspendedC)
            var eligibleB = Assert.Single(byCourseVm.EligibleStudents);
            Assert.Equal(activeB.Id, eligibleB.StudentId);
            Assert.True(eligibleB.HasScheduleConflict);
            Assert.Equal("WS102", eligibleB.ConflictingCourseCode);
            Assert.False(eligibleB.IsEligible);

            // Mode 2: by-student
            var byStudentVm = await service.GetEnrollmentWorkspaceAsync("by-student", studentId: activeB.Id);
            Assert.Equal("by-student", byStudentVm.ViewMode);
            Assert.NotNull(byStudentVm.SelectedStudent);
            Assert.Equal(3, byStudentVm.SelectedStudent!.CurrentCredits);
            Assert.Single(byStudentVm.SelectedStudent.AssignedCourses);
            Assert.True(byStudentVm.SelectedStudent.AssignedCourses[0].CanRemove);

            var availTarget = Assert.Single(byStudentVm.SelectedStudent.AvailableCourses, c => c.CourseId == targetCourse.CourseId);
            Assert.True(availTarget.HasScheduleConflict);
            Assert.Equal("WS102", availTarget.ConflictingCourseCode);
            Assert.False(availTarget.CanAssign);
        }

        [Fact]
        public async Task AssignCoursesToStudentsAsync_FullSemesterBundleToMultipleStudents_PersistsEnrollmentsNotificationsAndAuditLog()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student1 = TestDbContextFactory.CreateStudent("BH91001", "Bundle One", "b1@fpt.edu.vn", status: "Active");
            var student2 = TestDbContextFactory.CreateStudent("BH91002", "Bundle Two", "b2@fpt.edu.vn", status: "Active");

            var sem1CourseA = TestDbContextFactory.CreateCourse("SEM101", "Intro Programming", credits: 4, scheduleTime: "Mon, Wed (08:00 - 10:00)", semester: "Semester 1");
            var sem1CourseB = TestDbContextFactory.CreateCourse("SEM102", "Discrete Math", credits: 3, scheduleTime: "Tue, Thu (08:00 - 10:00)", semester: "Semester 1");
            var sem1CourseC = TestDbContextFactory.CreateCourse("SEM103", "Database Basics", credits: 3, scheduleTime: "Fri (13:00 - 15:00)", semester: "Semester 1");

            context.Students.AddRange(student1, student2);
            context.Courses.AddRange(sem1CourseA, sem1CourseB, sem1CourseC);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignCoursesToStudentsAsync(new AssignCoursesToStudentsInputModel
            {
                StudentIds = new List<Guid> { student1.Id, student2.Id },
                CourseIds = new List<Guid> { sem1CourseA.CourseId, sem1CourseB.CourseId, sem1CourseC.CourseId },
                SemesterPackage = "Semester 1"
            }, TestAdminActor);

            Assert.True(result.Success);
            Assert.Equal(6, result.AssignedCount);
            Assert.Empty(result.SkippedItems);
            Assert.Equal(6, await context.Enrollments.CountAsync());
            Assert.Equal(6, await context.Notifications.CountAsync());

            var auditLogs = await context.AuditLogs.AsNoTracking().ToListAsync();
            Assert.Equal(2, auditLogs.Count);
            Assert.All(auditLogs, log =>
            {
                Assert.Equal("Admin Course Assignment", log.Action);
                Assert.Contains("Semester 1", log.TargetEntity);
            });
        }

        [Fact]
        public async Task AssignCoursesToStudentsAsync_SkipsDuplicatesAndSuspendedStudentsCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var activeStudent = TestDbContextFactory.CreateStudent("BH91011", "Active Duplicate", "actdup@fpt.edu.vn", status: "Active");
            var suspendedStudent = TestDbContextFactory.CreateStudent("BH91012", "Suspended Batch", "suspbatch@fpt.edu.vn", status: "Suspended");
            var c1 = TestDbContextFactory.CreateCourse("BND201", "Existing Course", credits: 3, scheduleTime: "Mon (09:00 - 11:00)", semester: "Semester 1");
            var c2 = TestDbContextFactory.CreateCourse("BND202", "New Course", credits: 3, scheduleTime: "Tue (09:00 - 11:00)", semester: "Semester 1");

            context.Students.AddRange(activeStudent, suspendedStudent);
            context.Courses.AddRange(c1, c2);
            context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(activeStudent.Id, c1.CourseId));
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignCoursesToStudentsAsync(new AssignCoursesToStudentsInputModel
            {
                StudentIds = new List<Guid> { activeStudent.Id, suspendedStudent.Id },
                CourseIds = new List<Guid> { c1.CourseId, c2.CourseId }
            }, TestAdminActor);

            Assert.True(result.Success);
            Assert.Equal(1, result.AssignedCount);
            Assert.Equal(2, result.SkippedItems.Count);
            Assert.Contains(result.SkippedItems, s => s.Reason.Contains("already enrolled", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(result.SkippedItems, s => s.Reason.Contains("Suspended", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(2, await context.Enrollments.CountAsync(e => e.StudentId == activeStudent.Id));
            Assert.Equal(0, await context.Enrollments.CountAsync(e => e.StudentId == suspendedStudent.Id));
        }

        [Fact]
        public async Task AssignCoursesToStudentsAsync_EnforcesWithinBatchScheduleConflictCreditCapAndFortySeatCap()
        {
            using var context = TestDbContextFactory.CreateContext();
            var studentA = TestDbContextFactory.CreateStudent("BH91021", "Seat First", "seat1@fpt.edu.vn", status: "Active");
            var studentB = TestDbContextFactory.CreateStudent("BH91022", "Seat Second", "seat2@fpt.edu.vn", status: "Active");

            // Nearly full course (39/40 seats already taken)
            var almostFullCourse = TestDbContextFactory.CreateCourse("BND301", "Almost Full", credits: 4, scheduleTime: "Mon (08:00 - 10:00)", semester: "Semester 2");
            // Conflicts in-batch with BND301
            var overlappingCourse = TestDbContextFactory.CreateCourse("BND302", "Overlapping Slot", credits: 4, scheduleTime: "Mon (09:00 - 11:00)", semester: "Semester 2");
            // Exceeds 24-credit cap when student already has 22 active credits
            var heavyStudent = TestDbContextFactory.CreateStudent("BH91023", "Heavy Credits", "heavy@fpt.edu.vn", status: "Active");
            var openCourse = TestDbContextFactory.CreateCourse("BND303", "Open Elective", credits: 4, scheduleTime: "Fri (15:00 - 17:00)", semester: "Elective");

            context.Students.AddRange(studentA, studentB, heavyStudent);
            context.Courses.AddRange(almostFullCourse, overlappingCourse, openCourse);

            for (int i = 1; i <= 39; i++)
            {
                var filler = TestDbContextFactory.CreateStudent($"BH92{i:000}", $"Filler {i}", $"filler{i}@fpt.edu.vn");
                context.Students.Add(filler);
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(filler.Id, almostFullCourse.CourseId));
            }

            // Give heavyStudent 22 active credits (4x4 + 2x3 = 22)
            for (int i = 1; i <= 5; i++)
            {
                var existing = TestDbContextFactory.CreateCourse($"HVY10{i}", $"Heavy Core {i}", credits: i <= 4 ? 4 : 6, scheduleTime: $"Thu ({8 + i}:00 - {9 + i}:00)", semester: "Semester 1");
                context.Courses.Add(existing);
                context.Enrollments.Add(TestDbContextFactory.CreateEnrollment(heavyStudent.Id, existing.CourseId, status: "In Progress"));
            }

            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var result = await service.AssignCoursesToStudentsAsync(new AssignCoursesToStudentsInputModel
            {
                StudentIds = new List<Guid> { studentA.Id, studentB.Id, heavyStudent.Id },
                CourseIds = new List<Guid> { almostFullCourse.CourseId, overlappingCourse.CourseId, openCourse.CourseId }
            }, TestAdminActor);

            Assert.True(result.Success);
            // studentA gets BND301 (fills 40th seat), skips BND302 (in-batch schedule conflict with BND301), gets BND303
            // studentB skips BND301 (40/40 full!), gets BND302, gets BND303
            // heavyStudent skips all 3 (22 + 4 = 26 > 24 credit cap)
            Assert.Equal(40, await context.Enrollments.CountAsync(e => e.CourseId == almostFullCourse.CourseId));
            Assert.True(await context.Enrollments.AnyAsync(e => e.StudentId == studentA.Id && e.CourseId == almostFullCourse.CourseId));
            Assert.False(await context.Enrollments.AnyAsync(e => e.StudentId == studentA.Id && e.CourseId == overlappingCourse.CourseId));
            Assert.False(await context.Enrollments.AnyAsync(e => e.StudentId == studentB.Id && e.CourseId == almostFullCourse.CourseId));
            Assert.True(await context.Enrollments.AnyAsync(e => e.StudentId == studentB.Id && e.CourseId == overlappingCourse.CourseId));
            Assert.Equal(5, await context.Enrollments.CountAsync(e => e.StudentId == heavyStudent.Id));

            Assert.Contains(result.SkippedItems, s => s.Reason.Contains("conflict", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(result.SkippedItems, s => s.Reason.Contains("capacity", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(result.SkippedItems, s => s.Reason.Contains("24-credit", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task CreateStudentAsync_WithInitialSemester_AutoEnrollsNonConflictingSemesterCourses()
        {
            using var context = TestDbContextFactory.CreateContext();
            var sem1A = TestDbContextFactory.CreateCourse("INIT101", "Foundations 1", credits: 4, scheduleTime: "Mon, Wed (08:00 - 10:00)", semester: "Semester 1");
            var sem1B = TestDbContextFactory.CreateCourse("INIT102", "Foundations 2", credits: 3, scheduleTime: "Tue, Thu (08:00 - 10:00)", semester: "Semester 1");
            var sem1Conflict = TestDbContextFactory.CreateCourse("INIT103", "Conflicting Sem1", credits: 3, scheduleTime: "Mon (09:00 - 11:00)", semester: "Semester 1");
            var sem2Course = TestDbContextFactory.CreateCourse("INIT201", "Term 2 Course", credits: 3, scheduleTime: "Fri (08:00 - 10:00)", semester: "Semester 2");

            context.Courses.AddRange(sem1A, sem1B, sem1Conflict, sem2Course);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var (success, message) = await service.CreateStudentAsync(new CreateStudentInputModel
            {
                StudentCode = "BH95001",
                FullName = "Freshman AutoEnroll",
                Email = "freshman.auto@fpt.edu.vn",
                Program = "Software Engineering",
                Password = "Password123!",
                InitialSemester = "Semester 1"
            }, TestAdminActor);

            Assert.True(success);
            Assert.Contains("Semester 1", message);
            Assert.Contains("INIT101", message);
            Assert.Contains("INIT102", message);

            var student = await context.Students.AsNoTracking().SingleAsync(s => s.StudentCode == "BH95001");
            var enrolledCourseIds = await context.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == student.Id)
                .Select(e => e.CourseId)
                .ToListAsync();

            Assert.Equal(2, enrolledCourseIds.Count);
            Assert.Contains(sem1A.CourseId, enrolledCourseIds);
            Assert.Contains(sem1B.CourseId, enrolledCourseIds);
            Assert.DoesNotContain(sem1Conflict.CourseId, enrolledCourseIds);
            Assert.DoesNotContain(sem2Course.CourseId, enrolledCourseIds);

            Assert.Equal(2, await context.Notifications.CountAsync(n => n.StudentId == student.Id));
            var audit = await context.AuditLogs.AsNoTracking().SingleAsync(a => a.TargetUserId == student.Id);
            Assert.Contains("Semester 1", audit.TargetEntity);
        }

        [Fact]
        public async Task GetEnrollmentWorkspaceAsync_BySemesterMode_GroupsAndFiltersCoursesBySemester()
        {
            using var context = TestDbContextFactory.CreateContext();
            var s1 = TestDbContextFactory.CreateStudent("BH96001", "Sem Workspace Student", "semws@fpt.edu.vn", status: "Active");
            var c1 = TestDbContextFactory.CreateCourse("SW101", "Sem 1 Course", credits: 4, semester: "Semester 1");
            var c2 = TestDbContextFactory.CreateCourse("SW201", "Sem 2 Course", credits: 3, semester: "Semester 2");

            context.Students.Add(s1);
            context.Courses.AddRange(c1, c2);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var wsAll = await service.GetEnrollmentWorkspaceAsync(viewMode: "by-semester", studentId: s1.Id);

            Assert.Equal("by-semester", wsAll.ViewMode);
            Assert.Equal("All", wsAll.SelectedSemester);
            Assert.Contains("Semester 1", wsAll.AvailableSemesters);
            Assert.Contains("Semester 2", wsAll.AvailableSemesters);
            Assert.True(wsAll.CoursesBySemester.ContainsKey("Semester 1"));
            Assert.True(wsAll.CoursesBySemester.ContainsKey("Semester 2"));
            Assert.Single(wsAll.Students);
            Assert.NotNull(wsAll.SelectedStudent);

            var wsSem2 = await service.GetEnrollmentWorkspaceAsync(viewMode: "by-semester", semester: "Semester 2");
            Assert.Equal("Semester 2", wsSem2.SelectedSemester);
            var onlyCourse = Assert.Single(wsSem2.Courses);
            Assert.Equal("SW201", onlyCourse.CourseCode);
            Assert.Equal("Semester 2", onlyCourse.Semester);
        }

        [Fact]
        public async Task CreateAndUpdateCourseAsync_PersistsAndUpdatesSemesterFieldCleanly()
        {
            using var context = TestDbContextFactory.CreateContext();
            var service = new SqlAdminService(context);

            var createResult = await service.CreateCourseAsync(new CreateCourseInputModel
            {
                CourseCode = "SEM301",
                CourseName = "Semester Curriculum Test",
                Semester = "Semester 3",
                Credits = 3,
                ScheduleTime = "Tue, Thu (10:00 - 12:00)",
                Room = "Room 303"
            }, TestAdminActor);

            Assert.True(createResult.Success);
            var created = await context.Courses.AsNoTracking().SingleAsync(c => c.CourseCode == "SEM301");
            Assert.Equal("Semester 3", created.Semester);

            var updateResult = await service.UpdateCourseAsync(new UpdateCourseInputModel
            {
                CourseId = created.CourseId,
                CourseCode = "SEM301",
                CourseName = "Semester Curriculum Test Updated",
                Semester = "Semester 4",
                Credits = 4,
                ScheduleTime = "Tue, Thu (10:00 - 12:00)",
                Room = "Room 404"
            }, TestAdminActor);

            Assert.True(updateResult.Success);
            var updated = await context.Courses.AsNoTracking().SingleAsync(c => c.CourseId == created.CourseId);
            Assert.Equal("Semester 4", updated.Semester);
            Assert.Equal(4, updated.Credits);
        }
    }
}
