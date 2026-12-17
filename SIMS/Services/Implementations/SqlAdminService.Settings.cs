
using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        // Member 3 - Task 3.3: Admin Settings
        public async Task<AdminSettingsViewModel?> GetAdminSettingsAsync(
            string adminEmail)
        {
            if (string.IsNullOrWhiteSpace(adminEmail))
            {
                return null;
            }

            var trimmed = adminEmail.Trim();
            IQueryable<SystemAdmin> query = _context.SystemAdmins.AsNoTracking();
            if (Guid.TryParse(trimmed, out var adminId))
            {
                query = query.Where(a => a.Id == adminId);
            }
            else
            {
                var normalized = trimmed.ToLowerInvariant();
                query = query.Where(a => a.Email.ToLower() == normalized);
            }

            return await query
                .Select(a => new AdminSettingsViewModel
                {
                    AdminName = a.FullName,
                    Email = a.Email
                })
                .FirstOrDefaultAsync();
        }

        // Change the authenticated administrator's password
        public async Task<(bool Success, string Message, string? NewSecurityStamp)>
            ChangeAdminPasswordAsync(
                string adminEmail,
                ChangeAdminPasswordInputModel input)
        {
            // Validate input
            if (input == null ||
                string.IsNullOrWhiteSpace(adminEmail) ||
                string.IsNullOrWhiteSpace(input.CurrentPassword) ||
                string.IsNullOrWhiteSpace(input.NewPassword) ||
                string.IsNullOrWhiteSpace(input.ConfirmPassword))
            {
                return (false,
                    "Please complete all password fields.",
                    null);
            }

            // Find authenticated administrator (by immutable Guid PK or normalized Email)
            var trimmed = adminEmail.Trim();
            SystemAdmin? admin;
            if (Guid.TryParse(trimmed, out var adminId))
            {
                admin = await _context.SystemAdmins.FirstOrDefaultAsync(a => a.Id == adminId);
            }
            else
            {
                var normalized = trimmed.ToLowerInvariant();
                admin = await _context.SystemAdmins.FirstOrDefaultAsync(a => a.Email.ToLower() == normalized);
            }

            if (admin == null)
            {
                return (false,
                    "Authenticated administrator could not be verified.",
                    null);
            }

            // Verify current password
            if (!PasswordPolicyHelper.Verify(input.CurrentPassword, admin.PasswordHash))
            {
                return (false,
                    "Your current password is incorrect.",
                    null);
            }

            // Validate password confirmation
            if (!string.Equals(
                input.NewPassword,
                input.ConfirmPassword,
                StringComparison.Ordinal))
            {
                return (false,
                    "New passwords do not match.",
                    null);
            }

            // Prevent reuse of the current password
            if (string.Equals(
                input.CurrentPassword,
                input.NewPassword,
                StringComparison.Ordinal))
            {
                return (false,
                    "New password must be different from your current password.",
                    null);
            }

            var (isValidPassword, passwordError) = PasswordPolicyHelper.Validate(input.NewPassword);
            if (!isValidPassword)
            {
                return (false, passwordError, null);
            }

            // Hash new password using BCrypt work-factor 11 and rotate SecurityStamp to revoke other sessions
            admin.PasswordHash = PasswordPolicyHelper.Hash(input.NewPassword);
            admin.SecurityStamp = Guid.NewGuid().ToString("N");

            // Record security audit log
            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateWarning(
                "Admin Password Changed",
                admin.FullName,
                "Admin",
                $"Admin: {admin.Email}",
                actorUserId: admin.Id,
                targetUserId: admin.Id));

            // Save password and audit log
            await _context.SaveChangesAsync();

            return (true,
                "Your password has been updated securely using BCrypt work-factor 11.",
                admin.SecurityStamp);
        }
    }
}
