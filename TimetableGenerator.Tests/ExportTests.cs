using TimetableGenerator.Models;
using TimetableGenerator.Services;
using Xunit;
namespace TimetableGenerator.Tests;

public class ExportTests
{
    static List<PublishedEntry> Sample() => new()
    {
        new PublishedEntry { TeacherId = 1, SectionId = 10, Day = WorkDay.Tuesday, StartPeriod = 1, Duration = 1, CourseCode = "B", CourseTitle = "Two" },
        new PublishedEntry { TeacherId = 2, SectionId = 10, Day = WorkDay.Monday, StartPeriod = 2, Duration = 1, CourseCode = "A", CourseTitle = "One, with comma" },
        new PublishedEntry { TeacherId = 2, SectionId = 20, Day = WorkDay.Monday, StartPeriod = 1, Duration = 3, CourseCode = "C", CourseTitle = "Lab" }
    };

    [Fact]
    public void Teacher_SeesOnlyOwnSessions() =>
        Assert.True(ScheduleExport.OwnEntries(Sample(), 1, null).All(e => e.TeacherId == 1));

    [Fact]
    public void Student_SeesOnlyOwnSection()
    {
        var mine = ScheduleExport.OwnEntries(Sample(), null, 10);
        Assert.True(mine.Count == 2 && mine.All(e => e.SectionId == 10));
    }

    [Fact]
    public void UnlinkedAccount_SeesNothing() =>
        Assert.True(ScheduleExport.OwnEntries(Sample(), null, null).Count == 0);

    [Fact]
    public void Csv_IsOrderedByDayAndPeriod_AndQuotesCommas()
    {
        var lines = ScheduleExport.ToCsv(Sample(), new Dictionary<int, string>()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length == 4);
        Assert.True(lines[1].StartsWith("Monday,1,") && lines[2].StartsWith("Monday,2,") && lines[3].StartsWith("Tuesday,"));
        Assert.Contains("\"One, with comma\"", lines[2]);
    }

    [Fact]
    public void Csv_DoesNotAllowSpreadsheetFormulas() =>
        Assert.True(ScheduleExport.Cell("=1+1") == "'=1+1");
}
