using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
    public class SqlAuthService : IAuthService
    {
        private const string GenericInvalidCredentialsMessage = "Invalid email/ID or password.";
        private readonly SimsDbContext _context;

        public SqlAuthService(SimsDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<(bool Success, string Message, string RedirectAction, string RedirectController, string Role, string FullName, string Identifier, string Email, string SecurityStamp)> AuthenticateAsync(LoginViewModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.Username) || string.IsNullOrWhiteSpace(model.Password))
            {
                return (false, "Please provide username/email and password.", "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
            }

            var identifier = model.Username.Trim().ToLowerInvariant();

            if (model.Role == UserRoleType.Academic)
            {
                // 1. Check Students Table first (by StudentCode or Email)
                var student = await _context.Students.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.StudentCode.ToLower() == identifier || s.Email.ToLower() == identifier);

                if (student != null)
                {
                    if (PasswordPolicyHelper.Verify(model.Password, student.PasswordHash))
                    {
                        bool isSuspended = string.Equals(student.Status, "Suspended", StringComparison.OrdinalIgnoreCase);
                        bool isArchived = string.Equals(student.Status, "Archived", StringComparison.OrdinalIgnoreCase);
                        if (isSuspended || isArchived)
                        {
                            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateWarning(
                                isArchived ? "Archived Login Blocked" : "Suspended Login Blocked",
                                student.StudentCode,
                                "Student",
                                $"Student: {student.StudentCode} ({student.Email})",
                                actorUserId: student.Id,
                                targetUserId: student.Id));
                            await _context.SaveChangesAsync();

                            var blockedMessage = isArchived
                                ? "Your student account has been archived. Please contact the SIMS administrator for assistance."
                                : "Your student account has been suspended. Please contact the SIMS administrator for assistance.";
                            return (false, blockedMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
                        }

                        return (true, $"Welcome back, {student.FullName}!", "Index", "Student", "Student", student.FullName, student.Id.ToString("D"), student.Email, student.SecurityStamp);
                    }

                    return (false, GenericInvalidCredentialsMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
                }

                // 2. Check Faculties Table strictly by unique Email (FacultyName is non-unique and not a login identifier)
                var faculty = await _context.Faculties.AsNoTracking()
                    .FirstOrDefaultAsync(f => f.Email.ToLower() == identifier);

                if (faculty != null)
                {
                    if (PasswordPolicyHelper.Verify(model.Password, faculty.PasswordHash))
                    {
                        return (true, $"Welcome back, Professor {faculty.FacultyName}!", "Index", "Faculty", "Faculty", faculty.FacultyName, faculty.FacultyId.ToString("D"), faculty.Email, faculty.SecurityStamp);
                    }

                    return (false, GenericInvalidCredentialsMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
                }

                return (false, GenericInvalidCredentialsMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
            }
            else // UserRoleType.SystemAdmin
            {
                // Check SystemAdmins Table (by Email)
                var admin = await _context.SystemAdmins.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Email.ToLower() == identifier);

                if (admin != null)
                {
                    if (PasswordPolicyHelper.Verify(model.Password, admin.PasswordHash))
                    {
                        return (true, $"Welcome Administrator, {admin.FullName}!", "Index", "Admin", "SystemAdmin", admin.FullName, admin.Id.ToString("D"), admin.Email, admin.SecurityStamp);
                    }

                    return (false, GenericInvalidCredentialsMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
                }

                return (false, GenericInvalidCredentialsMessage, "Login", "Auth", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
            }
        }

        public async Task<(bool Success, string Message)> RegisterStudentAsync(RegisterViewModel model)
        {
            if (model == null)
            {
                return (false, "Invalid registration details.");
            }

            var (isPasswordValid, passwordError) = PasswordPolicyHelper.Validate(model.Password);
            if (!isPasswordValid)
            {
                return (false, passwordError);
            }

            var studentCode = (model.StudentCode ?? string.Empty).Trim().ToUpperInvariant();
            if (!Regex.IsMatch(studentCode, @"^[A-Za-z0-9_-]{3,20}$"))
            {
                return (false, "Student Code must be 3–20 characters and contain only letters, digits, hyphens, or underscores.");
            }

            var email = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email))
            {
                return (false, "A valid institutional email address is required.");
            }

            // Verify uniqueness across Students, Faculties, and SystemAdmins
            var existsInStudents = await _context.Students.AnyAsync(s => s.StudentCode.ToUpper() == studentCode || s.Email.ToLower() == email);
            var existsInFaculties = await _context.Faculties.AnyAsync(f => f.Email.ToLower() == email);
            var existsInAdmins = await _context.SystemAdmins.AnyAsync(a => a.Email.ToLower() == email);

            if (existsInStudents || existsInFaculties || existsInAdmins)
            {
                return (false, "An account with this Student ID or Email already exists in the system.");
            }

            var hashedPassword = PasswordPolicyHelper.Hash(model.Password);

            var student = new Student
            {
                Id = Guid.NewGuid(),
                StudentCode = studentCode,
                FullName = (model.FullName ?? string.Empty).Trim(),
                Email = (model.Email ?? string.Empty).Trim(),
                PasswordHash = hashedPassword,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                Program = string.IsNullOrWhiteSpace(model.Program) ? "Software Engineering" : model.Program.Trim(),
                EnrollmentDate = DateTime.UtcNow,
                Status = "Active",
                Gpa = 0.00
            };

            await _context.Students.AddAsync(student);

            // Create notification welcoming new student
            await _context.Notifications.AddAsync(NotificationFactory.Welcome(student.Id, student.FullName));

            // Audit Log
            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateInfo(
                "Student Self-Registered",
                student.StudentCode,
                "Student",
                $"Student: {student.StudentCode} ({student.FullName})",
                actorUserId: student.Id,
                targetUserId: student.Id));

            try
            {
                await _context.SaveChangesAsync();
                return (true, "Registration successful! You may now sign in with your credentials.");
            }
            catch (DbUpdateException)
            {
                return (false, "An account with this Student ID or Email already exists in the system.");
            }
        }

        public async Task RecordPasswordResetRequestAsync(string email, string? ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var sanitizedEmail = email.Trim();
            var target = string.IsNullOrWhiteSpace(ipAddress)
                ? $"Account Recovery ({sanitizedEmail})"
                : $"Account Recovery ({sanitizedEmail}, IP: {ipAddress.Trim()})";

            // Always record without querying whether the account exists (anti-account enumeration).
            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateWarning(
                "Password Reset Requested",
                sanitizedEmail,
                "Guest",
                target));
            await _context.SaveChangesAsync();
        }
    }
}
