using SIMS.Services.Helpers;
using Xunit;

namespace SIMS.Tests
{
    public class CsvExportHelperTests
    {
        [Theory]
        [InlineData("APDP301", "APDP301")]
        [InlineData("Tran Vu Duc", "Tran Vu Duc")]
        [InlineData("Software Engineering", "Software Engineering")]
        public void EscapeCsvField_PlainValues_ReturnsUnchanged(string input, string expected)
        {
            Assert.Equal(expected, CsvExportHelper.EscapeCsvField(input));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void EscapeCsvField_NullOrEmpty_ReturnsEmptyString(string? input)
        {
            Assert.Equal(string.Empty, CsvExportHelper.EscapeCsvField(input));
        }

        [Fact]
        public void EscapeCsvField_ValueWithComma_WrapsInDoubleQuotes()
        {
            Assert.Equal("\"Lab 402, Tech Wing\"", CsvExportHelper.EscapeCsvField("Lab 402, Tech Wing"));
        }

        [Fact]
        public void EscapeCsvField_ValueWithEmbeddedDoubleQuotes_DoublesQuotesAndWraps()
        {
            Assert.Equal("\"Note: \"\"Top Student\"\"\"", CsvExportHelper.EscapeCsvField("Note: \"Top Student\""));
        }

        [Theory]
        [InlineData("Line1\nLine2", "\"Line1\nLine2\"")]
        [InlineData("Line1\r\nLine2", "\"Line1\r\nLine2\"")]
        public void EscapeCsvField_ValueWithNewlines_WrapsInDoubleQuotes(string input, string expected)
        {
            Assert.Equal(expected, CsvExportHelper.EscapeCsvField(input));
        }

        [Theory]
        [InlineData("=SUM(A1:A5)", "'=SUM(A1:A5)")]
        [InlineData("+1+2", "'+1+2")]
        [InlineData("-cmd|' /C calc'!A0", "'-cmd|' /C calc'!A0")]
        [InlineData("@SUM(1+1)*cmd|' /C calc'!A0", "'@SUM(1+1)*cmd|' /C calc'!A0")]
        [InlineData("\tTabbedFormula", "'\tTabbedFormula")]
        [InlineData("\rCarriageFormula", "\"'\rCarriageFormula\"")]
        [InlineData("=HYPERLINK(\"http://evil\",\"click\")", "\"'=HYPERLINK(\"\"http://evil\"\",\"\"click\"\")\"")]
        public void EscapeCsvField_FormulaInjectionPayloads_NeutralizesWithLeadingSingleQuote(
            string payload,
            string expected)
        {
            Assert.Equal(expected, CsvExportHelper.EscapeCsvField(payload));
        }
    }
}
