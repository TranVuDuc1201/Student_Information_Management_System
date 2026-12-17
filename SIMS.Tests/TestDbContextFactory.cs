using System;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;

namespace SIMS.Tests
{
    public static class TestDbContextFactory
    {
        public static SimsDbContext CreateContext(string? databaseName = null)
        {
            var options = new DbContextOptionsBuilder<SimsDbContext>()
                .UseInMemoryDatabase(databaseName ?? $"SIMS_Test_{Guid.NewGuid()}")
                .Options;

            return new SimsDbContext(options);
        }

        public static string HashPassword(string plainPassword) =>
            BCrypt.Net.BCrypt.HashPassword(plainPassword, workFactor: 4);

        public static Student CreateStudent(
            string studentCode = "BH00001",
            string fullName = "Test Student",
            string? email = null,
            string password = "password123",
            string program = "Software Engineering",
            string status = "Active",
            double gpa = 3.50)
        {
            return new Student
            {
                Id = Guid.NewGuid(),
                StudentCode = studentCode,
                FullName = fullName,
                Email = email ?? $"{studentCode.ToLowerInvariant()}@fpt.edu.vn",
                PasswordHash = HashPassword(password),
                Program = program,
                EnrollmentDate = new DateTime(2024, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = status,
                Gpa = gpa
            };
        }

        public static Faculty CreateFaculty(
            string facultyName = "Dr. Alice Nguyen",
            string email = "alice.nguyen@fpt.edu.vn",
            string password = "password123",
            string department = "Software Engineering")
        {
            return new Faculty
            {
                FacultyId = Guid.NewGuid(),
                FacultyName = facultyName,
                Email = email,
                PasswordHash = HashPassword(password),
                Department = department
            };
        }

        public static SystemAdmin CreateSystemAdmin(
            string fullName = "Lead System Admin",
            string email = "admin.test@fpt.edu.vn",
            string password = "admin123")
        {
            return new SystemAdmin
            {
                Id = Guid.NewGuid(),
                FullName = fullName,
                Email = email,
                PasswordHash = HashPassword(password)
            };
        }

        public static Course CreateCourse(
            string courseCode = "APDP301",
            string courseName = "Applied Programming & Design Principles",
            int credits = 4,
            Guid? facultyId = null,
            string scheduleTime = "Mon, Wed (09:00 - 11:30)",
            string room = "Lab 402",
            string semester = "Semester 1")
        {
            return new Course
            {
                CourseId = Guid.NewGuid(),
                CourseCode = courseCode,
                CourseName = courseName,
                Semester = semester,
                Credits = credits,
                ScheduleTime = scheduleTime,
                Room = room,
                FacultyId = facultyId
            };
        }

        public static Enrollment CreateEnrollment(
            Guid studentId,
            Guid courseId,
            string status = "In Progress",
            double? totalScore = null,
            string? letterGrade = null)
        {
            return new Enrollment
            {
                EnrollmentId = Guid.NewGuid(),
                StudentId = studentId,
                CourseId = courseId,
                Status = status,
                TotalScore = totalScore,
                LetterGrade = letterGrade ?? "N/A"
            };
        }

        public static SupportTicket CreateSupportTicket(
            Guid studentId,
            Guid? targetFacultyId,
            string ticketCode = "ADV-2026-101",
            string status = "Open",
            string priority = "Normal")
        {
            return new SupportTicket
            {
                Id = Guid.NewGuid(),
                TicketCode = ticketCode,
                StudentId = studentId,
                TargetFacultyId = targetFacultyId,
                Category = "Academic Advising",
                Subject = "Course Plan Review",
                Message = "Requesting guidance on elective selection for next term.",
                Priority = priority,
                Status = status,
                CreatedAt = DateTime.UtcNow
            };
        }

        public static AttendanceRecord CreateAttendanceRecord(
            Guid enrollmentId,
            int sessionNumber = 1,
            string status = "Present")
        {
            return new AttendanceRecord
            {
                Id = Guid.NewGuid(),
                EnrollmentId = enrollmentId,
                SessionNumber = sessionNumber,
                SessionDate = new DateTime(2026, 10, 5, 9, 0, 0, DateTimeKind.Utc),
                TimeSlot = "09:00 - 11:30",
                Room = "Lab 402",
                Status = status,
                RecordedAt = DateTime.UtcNow
            };
        }
    }
}
