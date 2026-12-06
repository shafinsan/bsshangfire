using System.Text;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class CsvExportService : ICsvExportService
{
    public byte[] BuildDueListCsv(IReadOnlyList<DueStudentRowDto> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("StudentID,STUDENT_NAME,CLASS_ID,CLASS_NAME,SECTION_ID,SECTION_NAME,Campus_Name,LAST_PAID_MONTH,Due_Month,BILL_AMOUNT,TOTAL_DUE");

        foreach (var row in rows)
        {
            var line = string.Join(",",
                EscapeCsv(row.StudentId),
                EscapeCsv(row.StudentName),
                row.ClassId?.ToString() ?? string.Empty,
                EscapeCsv(row.ClassName),
                row.SectionId?.ToString() ?? string.Empty,
                EscapeCsv(row.SectionName),
                EscapeCsv(row.CampusName),
                EscapeCsv(row.LastPaidMonth),
                row.DueMonths.ToString(),
                row.BillAmount.ToString("0.##"),
                row.TotalDue.ToString("0.##"));
            sb.AppendLine(line);
        }

        // UTF-8 with BOM for clean Excel compatibility
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }
        return value;
    }
}
