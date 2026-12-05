using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SIMS.Data;
using SIMS.Services.Implementations;
using SIMS.Services.Interfaces;

namespace SIMS
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // 1. Configure Database Context (Entity Framework Core with SQL Server)
            builder.Services.AddDbContext<SimsDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            // 2. Configure Cookie Authentication & Authorization (Hardened Security)
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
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
                });
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                options.AddPolicy("AuthPolicy", httpContext =>
                {
                    var clientIp = httpContext.Connection.RemoteIpAddress?.ToString()
                        ?? "unknown-client";

                    return RateLimitPartition.GetFixedWindowLimiter(
                        clientIp,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });
            });

            builder.Services.AddAuthorization();

            // 3. Add MVC controllers with views
            builder.Services.AddControllersWithViews();

            // 4. Register SQL Services for Dependency Injection
            builder.Services.AddScoped<IAuthService, SqlAuthService>();
            builder.Services.AddScoped<IStudentService, SqlStudentService>();
            builder.Services.AddScoped<IFacultyService, SqlFacultyService>();
            builder.Services.AddScoped<IAdminService, SqlAdminService>();

            var app = builder.Build();

            app.UseExceptionHandler("/Error/500");

            if (!app.Environment.IsDevelopment())
            {
                app.UseHsts();
            }

            app.Use(async (context, next) =>
            {
                context.Response.Headers.Append(
                    "X-Content-Type-Options",
                    "nosniff");

                context.Response.Headers.Append(
                    "X-Frame-Options",
                    "DENY");

                context.Response.Headers.Append(
                    "Referrer-Policy",
                    "strict-origin-when-cross-origin");

                await next();
            });

            app.UseHttpsRedirection();
            app.UseRouting();

            app.UseRateLimiter();

            // Authentication must run before Authorization
            app.UseAuthentication();
            app.UseAuthorization();

            app.UseStatusCodePagesWithReExecute("/Error/{0}");

            app.MapStaticAssets();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Auth}/{action=Login}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}
