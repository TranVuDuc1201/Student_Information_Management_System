using System;
using System.Linq;
using SIMS.Services.Helpers;
using Xunit;

namespace SIMS.Tests
{
    public class GradingHelperTests
    {
        [Theory]
        [InlineData(100.0, "A+")]
        [InlineData(90.0, "A+")]
        [InlineData(89.99, "A")]
        [InlineData(85.0, "A")]
        [InlineData(84.99, "A-")]
        [InlineData(80.0, "A-")]
        [InlineData(79.99, "B+")]
        [InlineData(75.0, "B+")]
        [InlineData(74.99, "B")]
        [InlineData(70.0, "B")]
        [InlineData(69.99, "C+")]
        [InlineData(65.0, "C+")]
        [InlineData(64.99, "C")]
        [InlineData(60.0, "C")]
        [InlineData(59.99, "D")]
        [InlineData(50.0, "D")]
        [InlineData(49.99, "F")]
        [InlineData(0.0, "F")]
        public void GetLetterGrade_AllThresholdsAndBoundaries_ReturnsExpectedLetterGrade(
            double totalScore,
            string expectedGrade)
        {
            var actual = GradingHelper.GetLetterGrade(totalScore);

            Assert.Equal(expectedGrade, actual);
        }

        [Theory]
        [InlineData("A+", 4.0)]
        [InlineData("A", 4.0)]
        [InlineData("A-", 3.7)]
        [InlineData("B+", 3.3)]
        [InlineData("B", 3.0)]
        [InlineData("B-", 2.7)]
        [InlineData("C+", 2.3)]
        [InlineData("C", 2.0)]
        [InlineData("C-", 1.7)]
        [InlineData("D+", 1.3)]
        [InlineData("D", 1.0)]
        [InlineData("F", 0.0)]
        [InlineData("  a- ", 3.7)]
        [InlineData("UNKNOWN", 0.0)]
        public void ComputeGradePoint4Scale_AllLetterGrades_ReturnsExactFourPointScaleValue(
            string letterGrade,
            double expectedGpa)
        {
            var actual = GradingHelper.ComputeGradePoint4Scale(letterGrade);

            Assert.Equal(expectedGpa, actual, precision: 2);
        }

        [Fact]
        public void ComputeGradePoint4Scale_NullLetterGradeWithTotalScore_FallsBackToScoreMapping()
        {
            Assert.Equal(4.0, GradingHelper.ComputeGradePoint4Scale(null, 92.0), precision: 2);
            Assert.Equal(3.7, GradingHelper.ComputeGradePoint4Scale("   ", 82.0), precision: 2);
            Assert.Equal(0.0, GradingHelper.ComputeGradePoint4Scale(null, null), precision: 2);
        }

        [Theory]
        [InlineData("A+", null, "A")]
        [InlineData("B+", null, "B")]
        [InlineData("C", null, "C")]
        [InlineData("D", null, "D")]
        [InlineData("F", null, "F")]
        [InlineData("N/A", 86.0, "A")]
        [InlineData(null, 45.0, "F")]
        [InlineData(null, null, "F")]
        public void GetGradeTier_ValidAndFallbackInputs_ReturnsExpectedTier(
            string? letterGrade,
            double? totalScore,
            string expectedTier)
        {
            Assert.Equal(expectedTier, GradingHelper.GetGradeTier(letterGrade, totalScore));
        }

        [Fact]
        public void CreditWeightedCumulativeGpa_MixedCredits_ComputesExactWeightedAverage()
        {
            // APDP301: 4 credits, 95.5 (A+ -> 4.0)
            // CS402:   3 credits, 82.0 (A- -> 3.7)
            // SE301:   2 credits, 71.0 (B  -> 3.0)
            // Expected = (4*4.0 + 3*3.7 + 2*3.0) / (4 + 3 + 2) = 33.1 / 9 = 3.68
            var courses = new (int Credits, double Score)[]
            {
                (4, 95.5),
                (3, 82.0),
                (2, 71.0)
            };

            var totalCredits = courses.Sum(c => c.Credits);
            var weightedSum = courses.Sum(c =>
                c.Credits * GradingHelper.ComputeGradePoint4Scale(GradingHelper.GetLetterGrade(c.Score), c.Score));
            var cumulativeGpa = totalCredits > 0 ? Math.Round(weightedSum / totalCredits, 2) : 0.0;

            Assert.Equal(3.68, cumulativeGpa, precision: 2);
        }

        [Fact]
        public void CreditWeightedCumulativeGpa_EmptyOrZeroCredits_ReturnsZeroWithoutDivideByZero()
        {
            var emptyCourses = Array.Empty<(int Credits, double Score)>();
            var zeroCreditCourses = new (int Credits, double Score)[] { (0, 95.0) };

            static double ComputeWeightedGpa((int Credits, double Score)[] items)
            {
                var totalCredits = items.Sum(i => i.Credits);
                if (totalCredits <= 0) return 0.0;

                var weightedPoints = items.Sum(i =>
                    i.Credits * GradingHelper.ComputeGradePoint4Scale(GradingHelper.GetLetterGrade(i.Score), i.Score));
                return Math.Round(weightedPoints / totalCredits, 2);
            }

            Assert.Equal(0.0, ComputeWeightedGpa(emptyCourses));
            Assert.Equal(0.0, ComputeWeightedGpa(zeroCreditCourses));
        }
    }
}
