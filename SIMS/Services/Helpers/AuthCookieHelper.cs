using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace SIMS.Services.Helpers
{
    public static class AuthCookieHelper
    {
        public static async Task SignInAsync(
            HttpContext httpContext,
            string identifier,
            string fullName,
            string role,
            bool isPersistent)
        {
            ArgumentNullException.ThrowIfNull(httpContext);
            ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
            ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
            ArgumentException.ThrowIfNullOrWhiteSpace(role);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, identifier),
                new(ClaimTypes.Name, fullName),
                new(ClaimTypes.Role, role)
            };

            if (identifier.Contains('@', StringComparison.Ordinal))
            {
                claims.Add(new Claim(ClaimTypes.Email, identifier));
            }

            if (role.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                role.Equals("SystemAdmin", StringComparison.OrdinalIgnoreCase))
            {
                claims.Add(new Claim(ClaimTypes.Role, "SystemAdmin"));
            }

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            var principal = new ClaimsPrincipal(identity);

            var properties = new AuthenticationProperties
            {
                IsPersistent = isPersistent,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(60)
            };

            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                properties);
        }
    }
}
