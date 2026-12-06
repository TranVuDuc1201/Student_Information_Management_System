using System.Linq;
using System.Text;

namespace SIMS.Services.Helpers
{
    public static class PasswordPolicyHelper
    {
        public const int MinLength = 8;
        public const int MaxUtf8Bytes = 72; // BCrypt input limit
        public const int BcryptWorkFactor = 11;

        public static (bool IsValid, string ErrorMessage) Validate(string? password)
        {
            if (string.IsNullOrEmpty(password))
            {
                return (false, "Password is required.");
            }

            if (password.Contains('\0'))
            {
                return (false, "Password contains invalid null characters.");
            }

            if (password.Length < MinLength)
            {
                return (false, $"Password must be at least {MinLength} characters long.");
            }

            if (Encoding.UTF8.GetByteCount(password) > MaxUtf8Bytes)
            {
                return (false, $"Password cannot exceed {MaxUtf8Bytes} UTF-8 bytes.");
            }

            bool hasLetter = password.Any(char.IsLetter);
            bool hasDigit = password.Any(char.IsDigit);

            if (!hasLetter || !hasDigit)
            {
                return (false, "Password must contain at least one letter and one digit.");
            }

            return (true, string.Empty);
        }

        public static string Hash(string password)
        {
            return BCrypt.Net.BCrypt.HashPassword(password, BcryptWorkFactor);
        }

        public static bool Verify(string password, string? hash)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(hash))
            {
                return false;
            }

            try
            {
                return BCrypt.Net.BCrypt.Verify(password, hash);
            }
            catch
            {
                return false;
            }
        }
    }
}
