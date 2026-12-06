using System.Collections.Generic;
using System.Linq;
using System.Text;
using SIMS.Services.Helpers;

namespace SIMS.Services.Exporters
{
    public sealed class CsvDocumentBuilder
    {
        private readonly StringBuilder _sb = new();

        public CsvDocumentBuilder AddTitle(string title)
        {
            _sb.AppendLine(CsvExportHelper.EscapeCsvField(title));
            return this;
        }

        public CsvDocumentBuilder AddMetadata(string label, string? value)
        {
            _sb.AppendLine($"{CsvExportHelper.EscapeCsvField(label)},{CsvExportHelper.EscapeCsvField(value)}");
            return this;
        }

        public CsvDocumentBuilder AddBlankLine()
        {
            _sb.AppendLine();
            return this;
        }

        public CsvDocumentBuilder WithHeaders(params string[] headers)
        {
            return WithHeaders((IEnumerable<string>)headers);
        }

        public CsvDocumentBuilder WithHeaders(IEnumerable<string> headers)
        {
            _sb.AppendLine(string.Join(",", headers.Select(CsvExportHelper.EscapeCsvField)));
            return this;
        }

        public CsvDocumentBuilder AddRow(params string?[] fields)
        {
            return AddRow((IEnumerable<string?>)fields);
        }

        public CsvDocumentBuilder AddRow(IEnumerable<string?> fields)
        {
            _sb.AppendLine(string.Join(",", fields.Select(CsvExportHelper.EscapeCsvField)));
            return this;
        }

        public string BuildString() => _sb.ToString();

        public byte[] BuildBytes() => CsvExportHelper.ToUtf8CsvBytes(_sb.ToString());
    }
}
