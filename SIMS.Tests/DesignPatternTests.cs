using System;
using System.Text;
using SIMS.Services.Exporters;
using SIMS.Services.Factories;
using Xunit;

namespace SIMS.Tests
{
    public class DesignPatternTests
    {
        [Fact]
        public void AuditLogFactory_CreatesTruncatedAndCategorizedLogs()
        {
            var longActor = new string('A', 120);
            var info = AuditLogFactory.CreateInfo("Action A", longActor, "Admin", "Entity: 1");
            var warn = AuditLogFactory.CreateWarning("Action B", "User", "Student", "Entity: 2");
            var crit = AuditLogFactory.CreateCritical("Action C", "Admin", "Admin", "Entity: 3");

            Assert.Equal("Info", info.Severity);
            Assert.Equal(100, info.PerformedBy.Length);
            Assert.Equal("Warning", warn.Severity);
            Assert.Equal("Critical", crit.Severity);
            Assert.NotEqual(Guid.Empty, info.Id);
        }

        [Fact]
        public void NotificationFactory_CreatesDomainSpecificNotifications()
        {
            var studentId = Guid.NewGuid();
            var gradeNotif = NotificationFactory.GradePublished(studentId, "APDP301", "A+", 95.5, "Dr. Vance");
            var enrollNotif = NotificationFactory.EnrollmentConfirmed(studentId, "CS402", "Cloud", 4);
            var ticketNotif = NotificationFactory.TicketReplied(studentId, "TKT-12345678", "Resolved", "Dr. Vance");

            Assert.Equal("Grade", gradeNotif.Category);
            Assert.Contains("APDP301", gradeNotif.Title);
            Assert.Contains("95.5", gradeNotif.Message);
            Assert.True(gradeNotif.IsUnread);

            Assert.Equal("Enrollment", enrollNotif.Category);
            Assert.Contains("CS402", enrollNotif.Message);

            Assert.Equal("Advising", ticketNotif.Category);
            Assert.Contains("TKT-12345678", ticketNotif.Title);
        }

        [Fact]
        public void CsvDocumentBuilder_BuildsUtf8BomBytesWithOwaspFormulaNeutralization()
        {
            var bytes = new CsvDocumentBuilder()
                .WithHeaders("Name", "Formula", "Note")
                .AddRow("Alice", " =SUM(A1:A5)", "Line1, Line2")
                .BuildBytes();

            Assert.True(bytes.Length > 3);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);

            var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.Contains("Name,Formula,Note", text);
            Assert.Contains("Alice,' =SUM(A1:A5),\"Line1, Line2\"", text);
        }
    }
}
