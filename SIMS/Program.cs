using System;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SIMS.Data;
using SIMS.Services.Helpers;
using SIMS.Services.Implementations;
using SIMS.Services.Interfaces;

namespace SIMS
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // 1. Configure Database Context
            builder.Services.AddDbContext<SimsDbContext>(options =>
                options.UseSqlServer(
                    builder.Configuration.GetConnectionString("DefaultConnection")));

            // 2. Configure Authentication
            builder.Services.AddAuthentication(
                CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/Auth/Login";
                    options.LogoutPath = "/Auth/Logout";
                    options.AccessDeniedPath = "/Error/403";
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(60);
                    options.SlidingExpiration = true;
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.Cookie.SameSite = SameSiteMode.Strict;
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        var principal = context.Principal;
                        var rawIdentifier = (principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? principal?.FindFirstValue(ClaimTypes.Email))?.Trim();
                        var role = principal?.FindFirstValue(ClaimTypes.Role);
                        var claimSecurityStamp = principal?.FindFirstValue(AuthCookieHelper.SecurityStampClaimType)?.Trim();

                        if (string.IsNullOrWhiteSpace(rawIdentifier)
                            || string.IsNullOrWhiteSpace(role)
                            || string.IsNullOrWhiteSpace(claimSecurityStamp))
                        {
                            context.RejectPrincipal();
                            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<SimsDbContext>();
                        bool hasGuid = Guid.TryParse(rawIdentifier, out var entityId);
                        var normalizedIdentifier = rawIdentifier.ToLowerInvariant();
                        bool isValidAccount;

                        if (string.Equals(role, "Student", StringComparison.OrdinalIgnoreCase))
                        {
                            var student = hasGuid
                                ? await db.Students.AsNoTracking()
                                    .Where(s => s.Id == entityId)
                                    .Select(s => new { s.Status, s.SecurityStamp })
                                    .FirstOrDefaultAsync()
                                : await db.Students.AsNoTracking()
                                    .Where(s => normalizedIdentifier.Contains("@")
                                        ? s.Email.ToLower() == normalizedIdentifier
                                        : s.StudentCode.ToLower() == normalizedIdentifier)
                                    .Select(s => new { s.Status, s.SecurityStamp })
                                    .FirstOrDefaultAsync();

                            isValidAccount = student != null
                                && !string.Equals(student.Status, "Suspended", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(student.Status, "Archived", StringComparison.OrdinalIgnoreCase)
                                && !string.IsNullOrWhiteSpace(student.SecurityStamp)
                                && string.Equals(student.SecurityStamp, claimSecurityStamp, StringComparison.Ordinal);
                        }
                        else if (string.Equals(role, "Faculty", StringComparison.OrdinalIgnoreCase))
                        {
                            var dbStamp = hasGuid
                                ? await db.Faculties.AsNoTracking()
                                    .Where(f => f.FacultyId == entityId)
                                    .Select(f => f.SecurityStamp)
                                    .FirstOrDefaultAsync()
                                : await db.Faculties.AsNoTracking()
                                    .Where(f => f.Email.ToLower() == normalizedIdentifier)
                                    .Select(f => f.SecurityStamp)
                                    .FirstOrDefaultAsync();

                            isValidAccount = !string.IsNullOrWhiteSpace(dbStamp)
                                && string.Equals(dbStamp, claimSecurityStamp, StringComparison.Ordinal);
                        }
                        else if (string.Equals(role, "SystemAdmin", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                        {
                            var dbStamp = hasGuid
                                ? await db.SystemAdmins.AsNoTracking()
                                    .Where(a => a.Id == entityId)
                                    .Select(a => a.SecurityStamp)
                                    .FirstOrDefaultAsync()
                                : await db.SystemAdmins.AsNoTracking()
                                    .Where(a => a.Email.ToLower() == normalizedIdentifier)
                                    .Select(a => a.SecurityStamp)
                                    .FirstOrDefaultAsync();

                            isValidAccount = !string.IsNullOrWhiteSpace(dbStamp)
                                && string.Equals(dbStamp, claimSecurityStamp, StringComparison.Ordinal);
                        }
                        else
                        {
                            isValidAccount = false;
                        }

                        if (!isValidAccount)
                        {
                            context.RejectPrincipal();
                            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        }
                    };
                });

            builder.Services.AddAuthorization();

            // 3. Register MVC
            builder.Services.AddControllersWithViews();

            // 4. Configure Rate Limiting
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode =
                    StatusCodes.Status429TooManyRequests;

                // Authentication rate limiting
                options.AddPolicy("AuthPolicy", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey:
                            context.Connection.RemoteIpAddress?.ToString()
                            ?? "unknown-client",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                // Member 4 - Password recovery rate limiting
                options.AddPolicy("ForgotPasswordPolicy", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey:
                            context.Connection.RemoteIpAddress?.ToString()
                            ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(5),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

                options.OnRejected = async (context, cancellationToken) =>
                {
                    context.HttpContext.Response.ContentType =
                        "text/plain; charset=utf-8";

                    if (context.Lease.TryGetMetadata(
                        MetadataName.RetryAfter, out var retryAfter))
                    {
                        context.HttpContext.Response.Headers["Retry-After"] =
                            Math.Ceiling(retryAfter.TotalSeconds).ToString();
                    }

                    await context.HttpContext.Response.WriteAsync(
                        "Too many requests. Please wait and try again later.",
                        cancellationToken);
                };
            });

            // 5. Register SQL Services (Composite + ISP Sub-Interfaces)
            builder.Services.AddScoped<IAuthService, SqlAuthService>();

            builder.Services.AddScoped<SqlStudentService>();
            builder.Services.AddScoped<IStudentService>(sp => sp.GetRequiredService<SqlStudentService>());
            builder.Services.AddScoped<IStudentEnrollmentService>(sp => sp.GetRequiredService<SqlStudentService>());
            builder.Services.AddScoped<IStudentAcademicService>(sp => sp.GetRequiredService<SqlStudentService>());
            builder.Services.AddScoped<IStudentAccountService>(sp => sp.GetRequiredService<SqlStudentService>());
            builder.Services.AddScoped<IStudentSupportService>(sp => sp.GetRequiredService<SqlStudentService>());

            builder.Services.AddScoped<SqlFacultyService>();
            builder.Services.AddScoped<IFacultyService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyGradebookService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyCoursesService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyAttendanceService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyRosterService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyAdvisingService>(sp => sp.GetRequiredService<SqlFacultyService>());
            builder.Services.AddScoped<IFacultyAccountService>(sp => sp.GetRequiredService<SqlFacultyService>());

            builder.Services.AddScoped<SqlAdminService>();
            builder.Services.AddScoped<IAdminService>(sp => sp.GetRequiredService<SqlAdminService>());
            builder.Services.AddScoped<IAdminEnrollmentService>(sp => sp.GetRequiredService<SqlAdminService>());
            builder.Services.AddScoped<IAdminSupportService>(sp => sp.GetRequiredService<SqlAdminService>());

            var app = builder.Build();

            // 6. Production exception handling
            // Keep the latest security updates from main
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error/500");
                app.UseHsts();
            }

            // 7. HTTP Security Headers
            app.Use(async (context, next) =>
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "DENY";
                context.Response.Headers["Referrer-Policy"] =
                    "strict-origin-when-cross-origin";
                context.Response.Headers["Content-Security-Policy"] =
                    "default-src 'self'; script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com; font-src 'self' https://cdn.jsdelivr.net https://fonts.gstatic.com data:; img-src 'self' data: https:; connect-src 'self' https://cdn.jsdelivr.net; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

                await next();
            });

            // 8. Custom HTTP error pages
            app.UseStatusCodePagesWithReExecute("/Error/{0}");

            app.UseHttpsRedirection();
            app.UseRouting();

            // 9. Authentication, Rate Limiting and Authorization
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();

            // 10. Static assets
            app.MapStaticAssets();

            // 11. Default route
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Auth}/{action=Login}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}