using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Data;
using SIMS.Models.Entities;

namespace SIMS.Services.Helpers
{
    public static class GpaRecalculationHelper
    {
        public static async Task RecalculateStudentGpaAndHistoryAsync(
            SimsDbContext context,
            IEnumerable<Guid> studentIds)
        {
            var idList = studentIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return;
            }

            var affectedStudents = await context.Students
                .AsSplitQuery()
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.GpaHistories)
                .Where(s => idList.Contains(s.Id))
                .ToListAsync();

            var currentTermLabel = $"Term {DateTime.UtcNow.Year}";
            foreach (var student in affectedStudents)
            {
                double weightedPoints = 0;
                int totalCredits = 0;

                foreach (var enr in student.Enrollments)
                {
                    if (!string.Equals(enr.Status, "Submitted", StringComparison.OrdinalIgnoreCase) || !enr.TotalScore.HasValue)
                    {
                        continue;
                    }

                    int credits = enr.Course != null && enr.Course.Credits > 0 ? enr.Course.Credits : 0;
                    if (credits <= 0)
                    {
                        continue;
                    }

                    double gp = GradingHelper.ComputeGradePoint4Scale(enr.LetterGrade, enr.TotalScore);
                    weightedPoints += gp * credits;
                    totalCredits += credits;
                }

                student.Gpa = totalCredits > 0
                    ? Math.Round(weightedPoints / totalCredits, 2, MidpointRounding.AwayFromZero)
                    : 0.0;

                var existingTerm = student.GpaHistories
                    .FirstOrDefault(h => string.Equals(h.Semester, currentTermLabel, StringComparison.OrdinalIgnoreCase));

                if (existingTerm != null)
                {
                    existingTerm.Gpa = student.Gpa;
                }
                else if (totalCredits > 0)
                {
                    await context.SemesterGpaHistories.AddAsync(new SemesterGpaHistory
                    {
                        Id = Guid.NewGuid(),
                        StudentId = student.Id,
                        Semester = currentTermLabel,
                        Gpa = student.Gpa
                    });
                }
            }
        }
    }
}
