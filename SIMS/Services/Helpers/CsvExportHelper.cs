using System.Text;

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
            var trimmedLeading = sanitizedValue.TrimStart();

            // Prevent spreadsheet formula injection (OWASP CSV Injection),
            // including leading whitespace/control-character bypasses.
            bool startsWithControl = sanitizedValue[0] is '\t' or '\r' or '\n';
            bool startsWithFormula = trimmedLeading.Length > 0 && trimmedLeading[0] is '=' or '+' or '-' or '@';

            if (startsWithControl || startsWithFormula)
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

        public static byte[] ToUtf8CsvBytes(string csvContent)
        {
            var preamble = Encoding.UTF8.GetPreamble();
            var body = Encoding.UTF8.GetBytes(csvContent ?? string.Empty);
            var result = new byte[preamble.Length + body.Length];
            preamble.CopyTo(result, 0);
            body.CopyTo(result, preamble.Length);
            return result;
        }
    }
}
