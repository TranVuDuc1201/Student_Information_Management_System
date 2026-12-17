using System;
using System.Threading.Tasks;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlStudentServiceTests
    {
        [Fact]
        public async Task GetStudentCoursesAsync_ReturnsOnlyAdminAssignedCoursesInReadOnlyMode()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Michael Vance", "vance.ro@fpt.edu.vn", department: "Software Engineering");
            var student = TestDbContextFactory.CreateStudent("BH70001", "ReadOnly Student", email: "ro.student@fpt.edu.vn");

            var assignedCourse1 = TestDbContextFactory.CreateCourse(
                "APDP301",
                "Applied Programming & Design Principles",
                credits: 4,
                facultyId: faculty.FacultyId,
                scheduleTime: "Mon, Wed (09:00 - 11:30)",
                room: "Lab 402");

            var assignedCourse2 = TestDbContextFactory.CreateCourse(
                "CS402",
                "Cloud Architecture",
                credits: 3,
                facultyId: faculty.FacultyId,
                scheduleTime: "Tue, Thu (13:30 - 15:30)",
                room: "Auditorium 2B");

            var unassignedCatalogCourse = TestDbContextFactory.CreateCourse(
                "AI501",
                "Unassigned Elective",
                credits: 3,
                facultyId: faculty.FacultyId,
                scheduleTime: "Fri (09:00 - 11:30)",
                room: "Room 305");

            var enrollment1 = TestDbContextFactory.CreateEnrollment(
                student.Id,
                assignedCourse1.CourseId,
                status: "Submitted",
                totalScore: 92.5,
                letterGrade: "A");

            var enrollment2 = TestDbContextFactory.CreateEnrollment(
                student.Id,
                assignedCourse2.CourseId,
                status: "In Progress");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.AddRange(assignedCourse1, assignedCourse2, unassignedCatalogCourse);
            context.Enrollments.AddRange(enrollment1, enrollment2);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var vm = await service.GetStudentCoursesAsync(student.Email);

            Assert.Equal(2, vm.TotalEnrolledCount);
            // Active term credits exclude completed (Submitted) courses: only CS402 (3 cr) is active
            Assert.Equal(3, vm.TotalEnrolledCredits);
            Assert.Equal(2, vm.EnrolledCourses.Count);
            Assert.DoesNotContain(vm.EnrolledCourses, c => c.CourseCode == "AI501");

            var apdp = Assert.Single(vm.EnrolledCourses, c => c.CourseCode == "APDP301");
            Assert.Equal("Dr. Michael Vance", apdp.InstructorName);
            Assert.Equal("Lab 402", apdp.Room);
            Assert.Equal("Mon, Wed (09:00 - 11:30)", apdp.ScheduleTime);
            Assert.Equal("Submitted", apdp.Status);
            Assert.Equal("A", apdp.LetterGrade);
            Assert.Equal(92.5, apdp.TotalScore);

            var cloud = Assert.Single(vm.EnrolledCourses, c => c.CourseCode == "CS402");
            Assert.Equal("In Progress", cloud.Status);
            Assert.Equal("N/A", cloud.LetterGrade);
        }

        [Fact]
        public async Task GetStudentCoursesAsync_SearchFiltersAssignedCoursesWhilePreservingTotals()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70002", "Search Student", email: "search.student@fpt.edu.vn");
            var course1 = TestDbContextFactory.CreateCourse("APDP301", "Applied Programming", credits: 4);
            var course2 = TestDbContextFactory.CreateCourse("CS402", "Cloud Architecture", credits: 3);

            context.Students.Add(student);
            context.Courses.AddRange(course1, course2);
            context.Enrollments.AddRange(
                TestDbContextFactory.CreateEnrollment(student.Id, course1.CourseId),
                TestDbContextFactory.CreateEnrollment(student.Id, course2.CourseId));
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var vm = await service.GetStudentCoursesAsync(student.Email, searchQuery: "Cloud");

            Assert.Equal(2, vm.TotalEnrolledCount);
            Assert.Equal(7, vm.TotalEnrolledCredits);
            var single = Assert.Single(vm.EnrolledCourses);
            Assert.Equal("CS402", single.CourseCode);
        }

        [Fact]
        public async Task GetStudentCoursesAsync_NoAssignedCourses_ReturnsEmptyReadOnlyList()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70003", "Freshman Student", email: "fresh.student@fpt.edu.vn");
            var catalogCourse = TestDbContextFactory.CreateCourse("CS101", "Intro to CS", credits: 3);

            context.Students.Add(student);
            context.Courses.Add(catalogCourse);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var vm = await service.GetStudentCoursesAsync(student.Email);

            Assert.Equal(0, vm.TotalEnrolledCount);
            Assert.Equal(0, vm.TotalEnrolledCredits);
            Assert.Empty(vm.EnrolledCourses);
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
                Action = "Profile Updated",
                PerformedBy = "Nguyen Van An (BH70010)",
                Role = "Student",
                TargetEntity = "Student: BH70010",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var settingsA = await service.GetAccountSettingsAsync(studentA.Email);

            Assert.Single(settingsA.RecentSecurityLogs);
            Assert.Equal("Profile Updated", settingsA.RecentSecurityLogs[0].Action);
        }

        [Fact]
        public async Task GetStudentGradesAndCoursesAsync_HidesUnpublishedDraftScoresAndNotesAndComputesGradedCredits()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70030", "Draft Mask Student", email: "draftmask@fpt.edu.vn", gpa: 2.00);
            var passedCourse = TestDbContextFactory.CreateCourse("PAS101", "Passed Course", credits: 4);
            var failedCourse = TestDbContextFactory.CreateCourse("FAL102", "Failed Course", credits: 4);
            var draftCourse = TestDbContextFactory.CreateCourse("DRF103", "Draft Course", credits: 3);

            var passedEnr = TestDbContextFactory.CreateEnrollment(student.Id, passedCourse.CourseId, status: "Submitted", totalScore: 92.0, letterGrade: "A+");
            var failedEnr = TestDbContextFactory.CreateEnrollment(student.Id, failedCourse.CourseId, status: "Submitted", totalScore: 40.0, letterGrade: "F");
            var draftEnr = TestDbContextFactory.CreateEnrollment(student.Id, draftCourse.CourseId, status: "Draft");
            draftEnr.AttendanceScore = 9.0;
            draftEnr.MidtermScore = 22.0;
            draftEnr.Note = "Internal draft memo";

            context.Students.Add(student);
            context.Courses.AddRange(passedCourse, failedCourse, draftCourse);
            context.Enrollments.AddRange(passedEnr, failedEnr, draftEnr);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            var gradesVm = await service.GetStudentGradesAsync(student.Email);
            Assert.Equal(4, gradesVm.TotalEarnedCredits); // Only Passed (4 cr)
            Assert.Equal(8, gradesVm.TotalGradedCredits); // Both Passed + Failed (4 + 4 cr)
            Assert.Equal(16.0, gradesVm.TotalGradedQualityPoints, precision: 2);

            var draftGradeRow = Assert.Single(gradesVm.CourseGrades, g => g.CourseCode == "DRF103");
            Assert.False(draftGradeRow.IsGraded);
            Assert.Equal("In Progress", draftGradeRow.Status);
            Assert.Null(draftGradeRow.AttendanceScore);
            Assert.Null(draftGradeRow.MidtermScore);
            Assert.Null(draftGradeRow.Note);

            var coursesVm = await service.GetStudentCoursesAsync(student.Email);
            var draftCourseRow = Assert.Single(coursesVm.EnrolledCourses, c => c.CourseCode == "DRF103");
            Assert.Null(draftCourseRow.AttendanceScore);
            Assert.Null(draftCourseRow.MidtermScore);
            Assert.Null(draftCourseRow.Note);

            var (csvBytes, _) = await service.ExportGradesCsvAsync(student.Email);
            var csvText = System.Text.Encoding.UTF8.GetString(csvBytes);
            Assert.DoesNotContain("Internal draft memo", csvText);
        }

        [Fact]
        public async Task GetStudentScheduleAsync_ExcludesSubmittedCoursesFromWeeklySessions()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70031", "Schedule Student", email: "sched.ro@fpt.edu.vn");
            var submittedCourse = TestDbContextFactory.CreateCourse("OLD101", "Completed Course", credits: 3, scheduleTime: "Mon, Wed (09:00 - 11:00)");
            var activeCourse = TestDbContextFactory.CreateCourse("ACT102", "Active Course", credits: 3, scheduleTime: "Mon, Wed (09:00 - 11:00)");

            context.Students.Add(student);
            context.Courses.AddRange(submittedCourse, activeCourse);
            context.Enrollments.AddRange(
                TestDbContextFactory.CreateEnrollment(student.Id, submittedCourse.CourseId, status: "Submitted", totalScore: 88, letterGrade: "A"),
                TestDbContextFactory.CreateEnrollment(student.Id, activeCourse.CourseId, status: "In Progress"));
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var schedule = await service.GetStudentScheduleAsync(student.Email);

            Assert.False(schedule.HasScheduleConflicts);
            Assert.Empty(schedule.ConflictMessages);
            Assert.DoesNotContain(schedule.Sessions, s => s.CourseCode == "OLD101");
            Assert.Contains(schedule.Sessions, s => s.CourseCode == "ACT102");
        }

        [Fact]
        public async Task CloseSupportTicketAsync_AllowsClosingResolvedAndOpenButBlocksClosed()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Support", "sup.fac@fpt.edu.vn");
            var student = TestDbContextFactory.CreateStudent("BH70032", "Ticket Student", email: "ticket.st@fpt.edu.vn");
            var resolvedTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, ticketCode: "ADV-2026-201", status: "Resolved");
            var closedTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, ticketCode: "ADV-2026-202", status: "Closed");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.SupportTickets.AddRange(resolvedTicket, closedTicket);
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);

            var closeResolved = await service.CloseSupportTicketAsync(student.Email, resolvedTicket.Id);
            Assert.True(closeResolved.Success);

            var closeAlreadyClosed = await service.CloseSupportTicketAsync(student.Email, closedTicket.Id);
            Assert.False(closeAlreadyClosed.Success);
        }

        [Fact]
        public async Task GetStudentAttendanceAsync_AtRiskCourseOverridesHighOverallRateStanding()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH70033", "Att Student", email: "att.standing@fpt.edu.vn");
            var courseA = TestDbContextFactory.CreateCourse("ATT201", "Perfect Course", credits: 3);
            var courseB = TestDbContextFactory.CreateCourse("ATT202", "At Risk Course", credits: 3);
            var enrA = TestDbContextFactory.CreateEnrollment(student.Id, courseA.CourseId);
            var enrB = TestDbContextFactory.CreateEnrollment(student.Id, courseB.CourseId);

            context.Students.Add(student);
            context.Courses.AddRange(courseA, courseB);
            context.Enrollments.AddRange(enrA, enrB);
            for (int i = 1; i <= 10; i++)
            {
                context.AttendanceRecords.Add(TestDbContextFactory.CreateAttendanceRecord(enrA.EnrollmentId, i, "Present"));
            }
            context.AttendanceRecords.Add(TestDbContextFactory.CreateAttendanceRecord(enrB.EnrollmentId, 1, "Present"));
            context.AttendanceRecords.Add(TestDbContextFactory.CreateAttendanceRecord(enrB.EnrollmentId, 2, "Absent"));
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var vm = await service.GetStudentAttendanceAsync(student.Email);

            Assert.True(vm.OverallAttendanceRate >= 90.0);
            Assert.Equal(1, vm.CoursesAtRiskCount);
            Assert.Contains("At Risk", vm.AttendanceStanding, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ExportScheduleIcsAsync_EscapesInjectedNewlinesAndComputesPerCourseRruleCount()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty(
                facultyName: "Dr. Line\r\nSUMMARY:INJECTED;Dept,Name\\1",
                email: "ics.fac@fpt.edu.vn",
                department: "CS\nORGANIZER:evil@example.com");
            var student = TestDbContextFactory.CreateStudent("BH70034", "ICS Student", email: "ics.student@fpt.edu.vn");
            var twoDayCourse = TestDbContextFactory.CreateCourse(
                courseCode: "ICS201",
                courseName: "Calendar\r\nSTATUS:CANCELLED",
                credits: 3,
                facultyId: faculty.FacultyId,
                scheduleTime: "Mon, Wed (09:00 - 11:00)",
                room: "Hall A;B,C\nLOCATION:FAKE");
            var oneDayCourse = TestDbContextFactory.CreateCourse(
                courseCode: "ICS202",
                courseName: "Single Day Lab",
                credits: 2,
                facultyId: faculty.FacultyId,
                scheduleTime: "Fri (14:00 - 16:00)",
                room: "Lab 101");

            context.Faculties.Add(faculty);
            context.Students.Add(student);
            context.Courses.AddRange(twoDayCourse, oneDayCourse);
            context.Enrollments.AddRange(
                TestDbContextFactory.CreateEnrollment(student.Id, twoDayCourse.CourseId),
                TestDbContextFactory.CreateEnrollment(student.Id, oneDayCourse.CourseId));
            await context.SaveChangesAsync();

            var service = new SqlStudentService(context);
            var (content, fileName) = await service.ExportScheduleIcsAsync(student.Id.ToString("D"));

            Assert.EndsWith(".ics", fileName);
            var ics = System.Text.Encoding.UTF8.GetString(content);
            var lines = ics.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

            // Injected ICS properties must NEVER appear as standalone property lines
            Assert.DoesNotContain(lines, l => l.StartsWith("SUMMARY:INJECTED", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("ORGANIZER:evil@example.com", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("STATUS:CANCELLED", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("LOCATION:FAKE", StringComparison.Ordinal));

            // Dynamic RRULE counts: 15 weeks * 2 days = 30; 15 weeks * 1 day = 15
            Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=30", ics);
            Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=FR;COUNT=15", ics);
        }
    }
}
