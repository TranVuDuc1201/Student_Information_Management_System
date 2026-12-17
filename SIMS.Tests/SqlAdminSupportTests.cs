using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.ViewModels;
using SIMS.Services.Implementations;
using Xunit;

namespace SIMS.Tests
{
    public class SqlAdminSupportTests
    {
        [Fact]
        public async Task GetGeneralSupportTicketsAsync_ReturnsOnlyUnassignedTicketsAndAccurateKpis()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH81001", "Support Student", "sup.student@fpt.edu.vn");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Advisor", "advisor.fac@fpt.edu.vn");

            var generalOpen = TestDbContextFactory.CreateSupportTicket(student.Id, null, "TKT-GEN-001", status: "Open", priority: "High");
            generalOpen.Category = "Course Registration";
            generalOpen.Subject = "Need seat in APDP301";

            var generalResolved = TestDbContextFactory.CreateSupportTicket(student.Id, null, "TKT-GEN-002", status: "Resolved", priority: "Normal");
            generalResolved.Category = "Technical Support";
            generalResolved.Subject = "Portal calendar export";

            var facultyAssigned = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, "TKT-FAC-001", status: "Open", priority: "Urgent");
            facultyAssigned.Subject = "Private faculty advising";

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SupportTickets.AddRange(generalOpen, generalResolved, facultyAssigned);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var vm = await service.GetGeneralSupportTicketsAsync();

            Assert.Equal(2, vm.TotalCount);
            Assert.Equal(1, vm.OpenCount);
            Assert.Equal(1, vm.ResolvedCount);
            Assert.Equal(2, vm.Tickets.Count);
            Assert.DoesNotContain(vm.Tickets, t => t.TicketCode == "TKT-FAC-001");

            var filtered = await service.GetGeneralSupportTicketsAsync(status: "Open", category: "Course Registration", priority: "High", search: "APDP301");
            var single = Assert.Single(filtered.Tickets);
            Assert.Equal("TKT-GEN-001", single.TicketCode);
        }

        [Fact]
        public async Task RespondAndUpdateStatus_UpdatesTicketNotifiesStudentLogsActorAndBlocksClosedOrFacultyTickets()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH81002", "Queue Student", "queue.student@fpt.edu.vn");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Private", "private.fac@fpt.edu.vn");

            var generalTicket = TestDbContextFactory.CreateSupportTicket(student.Id, null, "TKT-GEN-100", status: "Open", priority: "Normal");
            var facultyTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, "TKT-FAC-100", status: "Open", priority: "Normal");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SupportTickets.AddRange(generalTicket, facultyTicket);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            const string adminActor = "Jane Admin (jane.admin@fpt.edu.vn)";

            // Reject faculty-targeted ticket from General Support Desk
            var wrongScope = await service.RespondToGeneralSupportTicketAsync(new AdminRespondSupportTicketInputModel
            {
                TicketId = facultyTicket.Id,
                ResponseMessage = "Should not touch faculty queue.",
                Status = "Resolved"
            }, adminActor);
            Assert.False(wrongScope.Success);

            // Respond to General Support ticket
            var respondResult = await service.RespondToGeneralSupportTicketAsync(new AdminRespondSupportTicketInputModel
            {
                TicketId = generalTicket.Id,
                ResponseMessage = "We have assigned you to APDP301 in the Monday/Wednesday section.",
                Status = "Resolved"
            }, adminActor);
            Assert.True(respondResult.Success);

            var updated = await context.SupportTickets.SingleAsync(t => t.Id == generalTicket.Id);
            Assert.Equal("Resolved", updated.Status);
            Assert.Contains("APDP301", updated.ResponseMessage);

            var notification = await context.Notifications.SingleAsync(n => n.StudentId == student.Id);
            Assert.Contains("TKT-GEN-100", notification.Title);
            Assert.Contains("APDP301", notification.Message);

            var audit = await context.AuditLogs.SingleAsync(a => a.Action == "General Support Ticket Responded");
            Assert.Equal(adminActor, audit.PerformedBy);

            // Close ticket via status update
            var closeResult = await service.UpdateGeneralSupportTicketStatusAsync(new AdminUpdateSupportTicketStatusInputModel
            {
                TicketId = generalTicket.Id,
                Status = "Closed"
            }, adminActor);
            Assert.True(closeResult.Success);

            // Closed tickets are immutable
            var mutateClosed = await service.RespondToGeneralSupportTicketAsync(new AdminRespondSupportTicketInputModel
            {
                TicketId = generalTicket.Id,
                ResponseMessage = "Attempting edit after close.",
                Status = "In Review"
            }, adminActor);
            Assert.False(mutateClosed.Success);

            var reopenClosed = await service.UpdateGeneralSupportTicketStatusAsync(new AdminUpdateSupportTicketStatusInputModel
            {
                TicketId = generalTicket.Id,
                Status = "Open"
            }, adminActor);
            Assert.False(reopenClosed.Success);
        }

        [Fact]
        public async Task ExportGeneralSupportTicketsCsvAsync_WritesUtf8BomAndNeutralizesFormulas()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH81003", "=CMD|Student", "csv.sup@fpt.edu.vn");
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Excluded", "excluded.fac@fpt.edu.vn");

            var generalTicket = TestDbContextFactory.CreateSupportTicket(student.Id, null, "TKT-CSV-001", status: "Open");
            generalTicket.Subject = "+SUM(1,2) Registration";
            var facultyTicket = TestDbContextFactory.CreateSupportTicket(student.Id, faculty.FacultyId, "TKT-FAC-999", status: "Open");

            context.Students.Add(student);
            context.Faculties.Add(faculty);
            context.SupportTickets.AddRange(generalTicket, facultyTicket);
            await context.SaveChangesAsync();

            var service = new SqlAdminService(context);
            var (bytes, fileName) = await service.ExportGeneralSupportTicketsCsvAsync();

            Assert.EndsWith(".csv", fileName);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);

            var csvText = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.Contains("TKT-CSV-001", csvText);
            Assert.DoesNotContain("TKT-FAC-999", csvText);
            Assert.Contains("'=CMD|Student", csvText);
            Assert.Contains("'+SUM(1,2) Registration", csvText);
        }

        [Fact]
        public async Task ResetStudentPasswordAsync_ValidatesPolicyHashesUpdatesLoginNotifiesAndLogsWarning()
        {
            using var context = TestDbContextFactory.CreateContext();
            var student = TestDbContextFactory.CreateStudent("BH82001", "Reset Student", "reset.student@fpt.edu.vn", "OldPass123!");
            context.Students.Add(student);
            await context.SaveChangesAsync();

            var adminService = new SqlAdminService(context);
            var authService = new SqlAuthService(context);
            const string adminActor = "Security Admin (sec.admin@fpt.edu.vn)";

            // Weak password rejected by PasswordPolicyHelper
            var weak = await adminService.ResetStudentPasswordAsync(student.Id, "short", adminActor);
            Assert.False(weak.Success);

            // Strong password succeeds
            const string newSecret = "NewResetPass2026!";
            var reset = await adminService.ResetStudentPasswordAsync(student.Id, newSecret, adminActor);
            Assert.True(reset.Success);

            // Old password rejected, new password succeeds
            var oldLogin = await authService.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH82001",
                Password = "OldPass123!",
                Role = UserRoleType.Academic
            });
            Assert.False(oldLogin.Success);

            var newLogin = await authService.AuthenticateAsync(new LoginViewModel
            {
                Username = "BH82001",
                Password = newSecret,
                Role = UserRoleType.Academic
            });
            Assert.True(newLogin.Success);

            // Warning audit log created with real admin actor and zero plaintext password leakage
            var audit = await context.AuditLogs.SingleAsync(a => a.Action == "Admin Reset Student Password");
            Assert.Equal("Warning", audit.Severity);
            Assert.Equal(adminActor, audit.PerformedBy);
            Assert.DoesNotContain(newSecret, audit.TargetEntity);
            Assert.DoesNotContain(newSecret, audit.Action);

            // Security notification sent to student
            var note = await context.Notifications.SingleAsync(n => n.StudentId == student.Id);
            Assert.Equal("Security", note.Category);
        }

        [Fact]
        public async Task ResetFacultyPasswordAsync_ValidatesPolicyHashesUpdatesLoginAndLogsWarning()
        {
            using var context = TestDbContextFactory.CreateContext();
            var faculty = TestDbContextFactory.CreateFaculty("Dr. Reset", "reset.faculty@fpt.edu.vn", "OldFacPass123!");
            context.Faculties.Add(faculty);
            await context.SaveChangesAsync();

            var adminService = new SqlAdminService(context);
            var authService = new SqlAuthService(context);
            const string adminActor = "Security Admin (sec.admin@fpt.edu.vn)";

            // Reject weak password (no digits)
            var weak = await adminService.ResetFacultyPasswordAsync(faculty.FacultyId, "onlyletters", adminActor);
            Assert.False(weak.Success);

            const string newSecret = "FacultyNewPass2026!";
            var reset = await adminService.ResetFacultyPasswordAsync(faculty.FacultyId, newSecret, adminActor);
            Assert.True(reset.Success);

            var newLogin = await authService.AuthenticateAsync(new LoginViewModel
            {
                Username = "reset.faculty@fpt.edu.vn",
                Password = newSecret,
                Role = UserRoleType.Academic
            });
            Assert.True(newLogin.Success);
            Assert.Equal(faculty.FacultyId.ToString("D"), newLogin.Identifier);

            var audit = await context.AuditLogs.SingleAsync(a => a.Action == "Admin Reset Faculty Password");
            Assert.Equal("Warning", audit.Severity);
            Assert.Equal(adminActor, audit.PerformedBy);
            Assert.DoesNotContain(newSecret, audit.TargetEntity);
        }
    }
}
