using SIMS.Services.Helpers;
using Xunit;

namespace SIMS.Tests
{
    public class PasswordPolicyHelperTests
    {
        [Theory]
        [InlineData("Password1")]
        [InlineData("Sims2026!")]
        [InlineData("a1b2c3d4")]
        public void Validate_ValidPasswords_ReturnsTrue(string password)
        {
            var (isValid, error) = PasswordPolicyHelper.Validate(password);
            Assert.True(isValid);
            Assert.Equal(string.Empty, error);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("short1")]
        [InlineData("12345678")]
        [InlineData("abcdefgh")]
        [InlineData("Valid1\0Pass")]
        public void Validate_InvalidPasswords_ReturnsFalseWithMessage(string? password)
        {
            var (isValid, error) = PasswordPolicyHelper.Validate(password);
            Assert.False(isValid);
            Assert.False(string.IsNullOrWhiteSpace(error));
        }

        [Fact]
        public void Validate_Exceeds72Utf8Bytes_ReturnsFalse()
        {
            var longPassword = new string('a', 72) + "1";
            var (isValid, error) = PasswordPolicyHelper.Validate(longPassword);
            Assert.False(isValid);
            Assert.Contains("72", error);
        }

        [Fact]
        public void HashAndVerify_RoundTrip_SucceedsForMatchAndFailsForMismatch()
        {
            var hash = PasswordPolicyHelper.Hash("SecurePass9");
            Assert.True(PasswordPolicyHelper.Verify("SecurePass9", hash));
            Assert.False(PasswordPolicyHelper.Verify("WrongPass9", hash));
            Assert.False(PasswordPolicyHelper.Verify("SecurePass9", "not-a-bcrypt-hash"));
        }
    }
}
