using System;

namespace SIMS.Services.Helpers
{
    public static class GradingHelper
    {
        public static string GetLetterGrade(double totalScore)
        {
            return totalScore switch
            {
                >= 90 => "A+",
                >= 85 => "A",
                >= 80 => "A-",
                >= 75 => "B+",
                >= 70 => "B",
                >= 65 => "C+",
                >= 60 => "C",
                >= 50 => "D",
                _ => "F"
            };
        }

        public static double ComputeGradePoint4Scale(
            string? letterGrade,
            double? totalScore = null)
        {
            var resolvedGrade = !string.IsNullOrWhiteSpace(letterGrade)
                ? letterGrade.Trim().ToUpperInvariant()
                : totalScore.HasValue
                    ? GetLetterGrade(totalScore.Value)
                    : "F";

            return resolvedGrade switch
            {
                "A+" or "A" => 4.0,
                "A-" => 3.7,
                "B+" => 3.3,
                "B" => 3.0,
                "B-" => 2.7,
                "C+" => 2.3,
                "C" => 2.0,
                "C-" => 1.7,
                "D+" => 1.3,
                "D" => 1.0,
                _ => 0.0
            };
        }

        public static string GetGradeTier(
            string? letterGrade,
            double? totalScore = null)
        {
            var resolvedGrade = !string.IsNullOrWhiteSpace(letterGrade) &&
                                 !string.Equals(
                                     letterGrade,
                                     "N/A",
                                     StringComparison.OrdinalIgnoreCase)
                ? letterGrade.Trim().ToUpperInvariant()
                : totalScore.HasValue
                    ? GetLetterGrade(totalScore.Value)
                    : "F";

            if (resolvedGrade.StartsWith("A", StringComparison.Ordinal))
            {
                return "A";
            }

            if (resolvedGrade.StartsWith("B", StringComparison.Ordinal))
            {
                return "B";
            }

            if (resolvedGrade.StartsWith("C", StringComparison.Ordinal))
            {
                return "C";
            }

            if (resolvedGrade.StartsWith("D", StringComparison.Ordinal))
            {
                return "D";
            }

            return "F";
        }

        public static string GetAcademicStanding(double gpa, int gradedCoursesCount)
        {
            if (gradedCoursesCount <= 0 && gpa <= 0.0)
            {
                return "New Student";
            }

            if (gpa >= 3.6) return "Distinction / First Class Honors";
            if (gpa >= 3.2) return "Dean's List / High Honors";
            if (gpa >= 2.5) return "Good Standing";
            return "Academic Warning";
        }
    }
}
