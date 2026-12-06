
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

            return await _context.SystemAdmins
                .AsNoTracking()
                .Where(a => a.Email == adminEmail)
                .Select(a => new AdminSettingsViewModel
                {
                    AdminName = a.FullName,
                    Email = a.Email
                })
                .FirstOrDefaultAsync();
        }

        // Change the authenticated administrator's password
        public async Task<(bool Success, string Message)>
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
                    "Please complete all password fields.");
            }

            // Find authenticated administrator
            var admin = await _context.SystemAdmins
                .FirstOrDefaultAsync(a => a.Email == adminEmail);

            if (admin == null)
            {
                return (false,
                    "Authenticated administrator could not be verified.");
            }

            // Verify current password
            if (!PasswordPolicyHelper.Verify(input.CurrentPassword, admin.PasswordHash))
            {
                return (false,
                    "Your current password is incorrect.");
            }

            // Validate password confirmation
            if (!string.Equals(
                input.NewPassword,
                input.ConfirmPassword,
                StringComparison.Ordinal))
            {
                return (false,
                    "New passwords do not match.");
            }

            // Prevent reuse of the current password
            if (string.Equals(
                input.CurrentPassword,
                input.NewPassword,
                StringComparison.Ordinal))
            {
                return (false,
                    "New password must be different from your current password.");
            }

            var (isValidPassword, passwordError) = PasswordPolicyHelper.Validate(input.NewPassword);
            if (!isValidPassword)
            {
                return (false, passwordError);
            }

            // Hash new password using BCrypt work-factor 11
            admin.PasswordHash = PasswordPolicyHelper.Hash(input.NewPassword);

            // Record security audit log
            await _context.AuditLogs.AddAsync(AuditLogFactory.CreateWarning(
                "Admin Password Changed",
                admin.FullName,
                "Admin",
                $"Admin: {admin.Email}"));

            // Save password and audit log
            await _context.SaveChangesAsync();

            return (true,
                "Your password has been updated securely using BCrypt work-factor 11.");
        }
    }
}
