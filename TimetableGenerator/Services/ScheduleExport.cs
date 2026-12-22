using System.Text;
using TimetableGenerator.Models;

namespace TimetableGenerator.Services;

/// <summary>Pure functions (no database), so they are easy to test.</summary>
public static class ScheduleExport
{
    /// <summary>
    /// The part of a published timetable that one person may see: a teacher's own sessions or a student's
    /// own section. With neither id the result is EMPTY, never "everything".
    /// </summary>
    public static List<PublishedEntry> OwnEntries(IEnumerable<PublishedEntry> all, int? teacherId, int? sectionId) =>
        teacherId is int t ? all.Where(e => e.TeacherId == t).ToList()
        : sectionId is int s ? all.Where(e => e.SectionId == s).ToList()
        : new List<PublishedEntry>();

    /// <summary>One CSV row per session, ordered by day and period.</summary>
    public static string ToCsv(IEnumerable<PublishedEntry> entries, IReadOnlyDictionary<int, string> periodLabels)
    {
        var sb = new StringBuilder();
        sb.Append("Day,Start period,Periods,Starts in,Course code,Course title,Teacher,Section,Room\r\n");
        foreach (var e in entries.OrderBy(e => e.Day).ThenBy(e => e.StartPeriod).ThenBy(e => e.SectionName))
        {
            var cells = new[]
            {
                e.Day.ToString(), e.StartPeriod.ToString(), e.Duration.ToString(),
                periodLabels.TryGetValue(e.StartPeriod, out var label) ? label : "",
                e.CourseCode, e.CourseTitle, e.TeacherName, e.SectionName, e.RoomName
            };
            sb.Append(string.Join(",", cells.Select(Cell))).Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>Quotes a value and stops spreadsheet programs from running it as a formula.</summary>
    public static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }

    /// <summary>UTF-8 with byte-order mark so Excel shows special characters correctly.</summary>
    public static byte[] ToFileBytes(string csv) =>
        Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
}
