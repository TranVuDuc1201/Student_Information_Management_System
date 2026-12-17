using System;
using System.Globalization;
using SIMS.Models.Entities;

namespace SIMS.Services.Factories
{
    public static class NotificationFactory
    {
        public static Notification GradePublished(Guid studentId, string courseCode, string letterGrade, double totalScore, string facultyName)
            => Create(
                studentId,
                "Grade",
                $"Grades Published: {courseCode}",
                $"Your final grade ({letterGrade} - {totalScore.ToString("0.##", CultureInfo.InvariantCulture)}/100) has been updated by {facultyName}.");

        public static Notification DirectMessage(Guid studentId, string category, string title, string message)
            => Create(studentId, string.IsNullOrWhiteSpace(category) ? "Notice" : category.Trim(), title, message);

        public static Notification TicketReplied(Guid studentId, string ticketCode, string status, string facultyName)
            => Create(
                studentId,
                "Advising",
                $"Advising Update: {ticketCode}",
                $"{facultyName} updated your advising request ({ticketCode}) to '{status}'.");

        public static Notification EnrollmentConfirmed(Guid studentId, string courseCode, string courseName, int credits)
            => Create(
                studentId,
                "Enrollment",
                "Course Enrolled",
                $"You have successfully enrolled in {courseCode} - {courseName} ({credits} Credits).");

        public static Notification CourseDropped(Guid studentId, string courseCode, string courseName)
            => Create(
                studentId,
                "Enrollment",
                "Course Dropped",
                $"You have dropped {courseCode} - {courseName} from your active schedule.");

        public static Notification CourseAssignedByAdmin(
            Guid studentId,
            string courseCode,
            string courseName,
            int credits,
            string performedBy)
            => Create(
                studentId,
                "Enrollment",
                $"Course Assigned: {courseCode}",
                $"Academic Administration ({performedBy}) has assigned you to {courseCode} - {courseName} ({credits} Credits).");

        public static Notification CourseUnassignedByAdmin(
            Guid studentId,
            string courseCode,
            string courseName,
            string performedBy)
            => Create(
                studentId,
                "Enrollment",
                $"Course Removed: {courseCode}",
                $"Academic Administration ({performedBy}) has removed {courseCode} - {courseName} from your assigned schedule.");

        public static Notification SecurityAlert(Guid studentId, string title, string message)
            => Create(studentId, "Security", title, message);

        public static Notification Welcome(Guid studentId, string fullName)
            => Create(
                studentId,
                "Notice",
                "Welcome to SIMS Portal",
                $"Welcome {fullName}! Your student profile has been created successfully.");

        public static Notification Create(Guid studentId, string category, string title, string message)
        {
            var cleanTitle = string.IsNullOrWhiteSpace(title) ? "SIMS Notification" : title.Trim();
            if (cleanTitle.Length > 150) cleanTitle = cleanTitle[..150];

            var cleanMessage = string.IsNullOrWhiteSpace(message) ? string.Empty : message.Trim();
            if (cleanMessage.Length > 500) cleanMessage = cleanMessage[..500];

            return new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = studentId,
                Category = string.IsNullOrWhiteSpace(category) ? "Notice" : category.Trim(),
                Title = cleanTitle,
                Message = cleanMessage,
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            };
        }
    }
}