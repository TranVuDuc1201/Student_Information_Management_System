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
using SIMS.Services.Helpers;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Implementations
{
    public partial class SqlFacultyService : IFacultyService
    {
        private const int DefaultCourseCapacity = 40;

        private static readonly HashSet<string> AllowedAnnouncementCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Notice",
            "Exam",
            "Assignment"
        };

        private static readonly HashSet<string> AllowedAttendanceStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Present",
            "Late",
            "Excused",
            "Absent"
        };

        private static readonly HashSet<string> AllowedDirectMessageCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Notice",
            "Attendance",
            "Grade",
            "Advising"
        };

        private static readonly HashSet<string> AllowedAdvisingTargetStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "In Review",
            "Resolved",
            "Closed"
        };

        private static readonly string[] StandardAdvisingCategories =
        {
            "Academic Advising",
            "Grade Inquiry",
            "Course Registration",
            "Attendance Appeal",
            "Technical Support"
        };

        private readonly SimsDbContext _context;

        public SqlFacultyService(SimsDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }


        private static string ExtractInitials(string? fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "ST";
            var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
            }
            return parts[0].Length >= 2
                ? parts[0].Substring(0, 2).ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
            return value.Substring(0, maxLength - 3) + "...";
        }

        private Task RecalculateStudentGpaAndHistoryAsync(IEnumerable<Guid> studentIds)
            => GpaRecalculationHelper.RecalculateStudentGpaAndHistoryAsync(_context, studentIds);

        private async Task<Faculty> ResolveFacultyAsync(string facultyEmail, bool asNoTracking)
        {
            if (string.IsNullOrWhiteSpace(facultyEmail))
            {
                throw new KeyNotFoundException("Authenticated faculty identity is missing.");
            }

            var trimmed = facultyEmail.Trim();
            var query = asNoTracking ? _context.Faculties.AsNoTracking() : _context.Faculties.AsQueryable();

            Faculty? faculty;
            if (Guid.TryParse(trimmed, out var facultyId))
            {
                faculty = await query.FirstOrDefaultAsync(f => f.FacultyId == facultyId);
            }
            else
            {
                var normalized = trimmed.ToLowerInvariant();
                faculty = await query.FirstOrDefaultAsync(f => f.Email.ToLower() == normalized);
            }

            if (faculty == null)
            {
                throw new KeyNotFoundException($"Faculty account '{facultyEmail}' was not found.");
            }

            return faculty;
        }
    }
}
