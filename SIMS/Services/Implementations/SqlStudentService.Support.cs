using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Exporters;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
    public partial class SqlStudentService
    {
        private static readonly HashSet<string> AllowedTicketCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Academic Advising",
            "Grade Inquiry",
            "Course Registration",
            "Attendance Appeal",
            "Technical Support"
        };

        private static readonly HashSet<string> AllowedTicketPriorities = new(StringComparer.OrdinalIgnoreCase)
        {
            "Normal",
            "High",
            "Urgent"
        };

        public async Task<StudentHelpViewModel> GetStudentHelpAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                throw new ArgumentException("User email or identity identifier cannot be empty.", nameof(userEmail));
            }

            var normalized = userEmail.Trim().ToLower();

            var student = await _context.Students
                .AsNoTracking()
                .AsSplitQuery()
                .Include(s => s.Notifications.OrderByDescending(n => n.Timestamp).Take(10))
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                        .ThenInclude(c => c.Faculty)
                .Include(s => s.SupportTickets)
                    .ThenInclude(t => t.TargetFaculty)
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                throw new KeyNotFoundException($"Student account with identifier '{userEmail}' was not found in the database.");
            }

            var currentInstructorIds = student.Enrollments
                .Where(e => e.Course?.FacultyId != null)
                .Select(e => e.Course!.FacultyId!.Value)
                .ToHashSet();

            var allFaculties = await _context.Faculties
                .AsNoTracking()
                .Include(f => f.AssignedCourses)
                .OrderBy(f => f.FacultyName)
                .ToListAsync();

            var advisors = allFaculties
                .Select(f => new FacultyAdvisorCardViewModel
                {
                    FacultyId = f.FacultyId,
                    FacultyName = f.FacultyName,
                    Email = f.Email,
                    Department = string.IsNullOrWhiteSpace(f.Department) ? "Academic Faculty" : f.Department,
                    CoursesTaught = f.AssignedCourses?
                        .OrderBy(c => c.CourseCode)
                        .Select(c => c.CourseCode)
                        .ToList() ?? new List<string>(),
                    IsCurrentInstructor = currentInstructorIds.Contains(f.FacultyId)
                })
                .OrderByDescending(a => a.IsCurrentInstructor)
                .ThenBy(a => a.FacultyName)
                .ToList();

            var allTickets = (student.SupportTickets ?? new List<SupportTicket>())
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new SupportTicketItemViewModel
                {
                    Id = t.Id,
                    TicketCode = t.TicketCode,
                    Category = t.Category,
                    Subject = t.Subject,
                    Message = t.Message,
                    Priority = t.Priority,
                    Status = t.Status,
                    TargetFacultyName = t.TargetFaculty?.FacultyName ?? "General Support",
                    TargetFacultyEmail = t.TargetFaculty?.Email,
                    PreferredMeetingDate = t.PreferredMeetingDate,
                    ResponseMessage = t.ResponseMessage,
                    CreatedAt = t.CreatedAt,
                    UpdatedAt = t.UpdatedAt,
                    CanClose = string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase)
                })
                .ToList();

            int openCount = allTickets.Count(t =>
                string.Equals(t.Status, "Open", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Status, "In Review", StringComparison.OrdinalIgnoreCase));
            int resolvedCount = allTickets.Count(t =>
                string.Equals(t.Status, "Resolved", StringComparison.OrdinalIgnoreCase));

            string normalizedStatus = "All";
            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                var cand = statusFilter.Trim();
                if (string.Equals(cand, "Open", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Open";
                else if (string.Equals(cand, "In Review", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "In Review";
                else if (string.Equals(cand, "Resolved", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Resolved";
                else if (string.Equals(cand, "Closed", StringComparison.OrdinalIgnoreCase)) normalizedStatus = "Closed";
            }

            string? trimmedSearch = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();

            var filteredTickets = allTickets
                .Where(t => normalizedStatus == "All" || string.Equals(t.Status, normalizedStatus, StringComparison.OrdinalIgnoreCase))
                .Where(t => string.IsNullOrWhiteSpace(trimmedSearch)
                    || t.TicketCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.Subject.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.Category.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || t.TargetFacultyName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var notifications = student.Notifications?
                .OrderByDescending(n => n.Timestamp)
                .Take(10)
                .Select(n => new StudentNotificationItemViewModel
                {
                    Id = n.Id,
                    Title = n.Title,
                    Message = n.Message,
                    Timestamp = n.Timestamp,
                    TimeAgo = CalculateTimeAgo(n.Timestamp),
                    Category = string.IsNullOrWhiteSpace(n.Category) ? "General" : n.Category,
                    IsUnread = n.IsUnread
                })
                .ToList() ?? new List<StudentNotificationItemViewModel>();

            return new StudentHelpViewModel
            {
                FullName = student.FullName,
                StudentCode = student.StudentCode,
                Email = student.Email,
                MajorProgram = string.IsNullOrWhiteSpace(student.Program) ? "Undergraduate Program" : $"{student.Program} (B.Sc)",
                AvatarUrl = DefaultAvatarUrl,
                EnrolledCoursesCount = student.Enrollments?.Count ?? 0,
                OpenTicketsCount = openCount,
                ResolvedTicketsCount = resolvedCount,
                TotalTicketsCount = allTickets.Count,
                AdvisorsCount = advisors.Count,
                Advisors = advisors,
                Tickets = filteredTickets,
                Faqs = BuildSimsFaqs(),
                Notifications = notifications,
                StatusFilter = normalizedStatus,
                SearchQuery = trimmedSearch
            };
        }

        public async Task<(bool Success, string Message)> CreateSupportTicketAsync(string userEmail, CreateSupportTicketInputModel input)
        {
            if (string.IsNullOrWhiteSpace(userEmail))
            {
                return (false, "Unable to verify your session. Please sign in again.");
            }

            if (input == null)
            {
                return (false, "Invalid request submission.");
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found in the system.");
            }

            var category = input.Category?.Trim() ?? string.Empty;
            var priority = input.Priority?.Trim() ?? string.Empty;
            var subject = input.Subject?.Trim() ?? string.Empty;
            var message = input.Message?.Trim() ?? string.Empty;

            if (!AllowedTicketCategories.Contains(category))
            {
                return (false, "Please select a valid request category.");
            }

            if (!AllowedTicketPriorities.Contains(priority))
            {
                return (false, "Please select a valid priority level.");
            }

            if (subject.Length < 5 || subject.Length > 150)
            {
                return (false, "Subject must be between 5 and 150 characters.");
            }

            if (message.Length < 10 || message.Length > 1500)
            {
                return (false, "Message must be between 10 and 1500 characters.");
            }

            // Normalize to canonical casing
            category = AllowedTicketCategories.First(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
            priority = AllowedTicketPriorities.First(p => string.Equals(p, priority, StringComparison.OrdinalIgnoreCase));

            if (input.TargetFacultyId.HasValue)
            {
                bool facultyExists = await _context.Faculties
                    .AsNoTracking()
                    .AnyAsync(f => f.FacultyId == input.TargetFacultyId.Value);

                if (!facultyExists)
                {
                    return (false, "The selected faculty advisor could not be found.");
                }
            }

            string ticketCode = string.Empty;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var candidate = $"TKT-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
                if (!await _context.SupportTickets.AnyAsync(t => t.TicketCode == candidate))
                {
                    ticketCode = candidate;
                    break;
                }
            }
            if (string.IsNullOrEmpty(ticketCode))
            {
                ticketCode = $"TKT-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
            }

            DateTime? preferredMeetingUtc = input.PreferredMeetingDate.HasValue
                ? DateTime.SpecifyKind(input.PreferredMeetingDate.Value, DateTimeKind.Utc)
                : null;

            var ticket = new SupportTicket
            {
                Id = Guid.NewGuid(),
                TicketCode = ticketCode,
                StudentId = student.Id,
                TargetFacultyId = input.TargetFacultyId,
                Category = category,
                Subject = subject,
                Message = message,
                Priority = priority,
                Status = "Open",
                PreferredMeetingDate = preferredMeetingUtc,
                CreatedAt = DateTime.UtcNow
            };

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.SupportTickets.Add(ticket);

            _context.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                Category = "Notice",
                Title = "Advising Request Submitted",
                Message = $"Your request {ticketCode} ({category}) has been received and queued for review.",
                IsUnread = true,
                Timestamp = DateTime.UtcNow
            });

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Support Ticket Created",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Ticket: {ticketCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();
            return (true, $"Your request {ticketCode} has been submitted successfully.");
        }

        public async Task<(bool Success, string Message)> CloseSupportTicketAsync(string userEmail, Guid ticketId)
        {
            if (string.IsNullOrWhiteSpace(userEmail) || ticketId == Guid.Empty)
            {
                return (false, "Invalid request parameters.");
            }

            var normalized = userEmail.Trim().ToLower();
            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.Email.ToLower() == normalized || s.StudentCode.ToLower() == normalized);

            if (student == null)
            {
                return (false, "Student profile could not be found.");
            }

            // IDOR protection: scope strictly by StudentId
            var ticket = await _context.SupportTickets
                .FirstOrDefaultAsync(t => t.Id == ticketId && t.StudentId == student.Id);

            if (ticket == null)
            {
                return (false, "Support ticket was not found or you do not have permission to modify it.");
            }

            if (!string.Equals(ticket.Status, "Open", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Ticket {ticket.TicketCode} cannot be closed because its current status is '{ticket.Status}'.");
            }

            ticket.Status = "Closed";
            ticket.UpdatedAt = DateTime.UtcNow;

            var performedBy = $"{student.FullName} ({student.StudentCode})";
            if (performedBy.Length > 100) performedBy = performedBy[..100];

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = "Support Ticket Closed",
                PerformedBy = performedBy,
                Role = "Student",
                TargetEntity = $"Ticket: {ticket.TicketCode}",
                Timestamp = DateTime.UtcNow,
                Severity = "Info"
            });

            await _context.SaveChangesAsync();
            return (true, $"Request {ticket.TicketCode} has been withdrawn and closed.");
        }

        private static List<FaqItemViewModel> BuildSimsFaqs() => new()
        {
            new FaqItemViewModel
            {
                Id = "faq-grading-formula",
                Category = "Grades & GPA",
                Question = "How is my final course score and 4.0 GPA calculated in SIMS?",
                Answer = "SIMS uses the standard 10-30-20-40 weighted formula: Attendance (10%), Midterm Exam (30%), Course Assignments (20%), and Final Exam (40%) totaling 100 points. Letter grades map to the 4.0 scale as A+/A (4.0), A- (3.7), B+ (3.3), B (3.0), C+ (2.3), C (2.0), D (1.0), and F (0.0)."
            },
            new FaqItemViewModel
            {
                Id = "faq-transcript-pdf",
                Category = "Grades & GPA",
                Question = "How do I download or print my Official Academic Transcript (.PDF)?",
                Answer = "Navigate to Grades & Transcript and click 'Official Transcript (PDF)'. Use the Print / Save as PDF button on the A4 print-optimized view to save a clean PDF copy, or click 'Export CSV' for a spreadsheet breakdown."
            },
            new FaqItemViewModel
            {
                Id = "faq-credit-limit",
                Category = "Courses",
                Question = "What is the maximum credit limit per term and can I drop a graded course?",
                Answer = "Students may enroll in up to 24 credits per academic term subject to class seat capacity (40 seats). Courses with status 'In Progress' can be dropped directly from My Courses, while courses whose grades have been finalized ('Submitted') are locked and cannot be dropped."
            },
            new FaqItemViewModel
            {
                Id = "faq-ics-sync",
                Category = "Courses",
                Question = "Can I sync my SIMS Class Schedule with Google Calendar, Outlook, or Apple Calendar?",
                Answer = "Yes! Open Class Schedule and click 'Export Calendar (.ICS)'. Import the downloaded RFC 5545 .ics file into Google Calendar, Outlook, or Apple Calendar to add all your weekly recurring lectures and rooms automatically."
            },
            new FaqItemViewModel
            {
                Id = "faq-attendance-policy",
                Category = "Attendance",
                Question = "What is the minimum attendance requirement for final exam eligibility?",
                Answer = "Students must maintain at least 80% attendance in each course (maximum 4 unexcused absences out of 20 planned sessions). Present, Late, and approved Excused sessions count toward your standing. If you need an excused absence, submit an 'Attendance Appeal' ticket above."
            },
            new FaqItemViewModel
            {
                Id = "faq-account-security",
                Category = "Account",
                Question = "How do I update my institutional email, change my password, or export my data?",
                Answer = "Go to Account Settings to update your display name or email (your session cookie refreshes automatically), change your password (hashed with BCrypt work-factor 11), or download a complete JSON archive of your academic record with password hashes excluded."
            }
        };

    }
}
