using System;

namespace SIMS.Services.Helpers
{
    public static class CsvExportHelper
    {
        public static string EscapeCsvField(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var sanitizedValue = value;

            // Prevent spreadsheet formula injection.
            if (sanitizedValue.StartsWith("=", StringComparison.Ordinal) ||
                sanitizedValue.StartsWith("+", StringComparison.Ordinal) ||
                sanitizedValue.StartsWith("-", StringComparison.Ordinal) ||
                sanitizedValue.StartsWith("@", StringComparison.Ordinal))
            {
                sanitizedValue = "'" + sanitizedValue;
            }

            if (sanitizedValue.Contains(',') ||
                sanitizedValue.Contains('"') ||
                sanitizedValue.Contains('\n') ||
                sanitizedValue.Contains('\r'))
            {
                return $"\"{sanitizedValue.Replace("\"", "\"\"")}\"";
            }

            return sanitizedValue;
        }
    }
}
