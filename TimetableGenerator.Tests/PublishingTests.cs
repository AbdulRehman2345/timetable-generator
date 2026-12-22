using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Services;
using Xunit;
namespace TimetableGenerator.Tests;

/// <summary>FR-07, FR-09, FR-10: drafts, validated publishing and preserved versions (in-memory database).</summary>
public class PublishingTests
{
    private sealed class FakeNotifier : ITimetableNotifier
    {
        public List<int> Sent { get; } = new();
        public Task NotifyPublishedAsync(int versionNumber, string timetableName) { Sent.Add(versionNumber); return Task.CompletedTask; }
    }

    private static async Task<(ApplicationDbContext Db, TimetableService Service, FakeNotifier Notifier)> SetupAsync()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new ApplicationDbContext(options);
        for (int n = 1; n <= 4; n++) db.Periods.Add(new Period { Number = n, Label = "P" + n, IsBreak = n == 3 });
        var teacher = new Teacher { Name = "Ayesha" };
        var course = new Course { Code = "SEN-311", Title = "Construction" };
        var section = new Section { Name = "BSE-5A", StudentCount = 40 };
        db.Teachers.Add(teacher);
        db.Courses.Add(course);
        db.Sections.Add(section);
        db.Rooms.Add(new Room { Name = "CR-1", Capacity = 50, RoomType = RoomType.Lecture });
        await db.SaveChangesAsync();
        db.CourseAssignments.Add(new CourseAssignment { TeacherId = teacher.Id, CourseId = course.Id, SectionId = section.Id, SessionsPerWeek = 2, PeriodsPerSession = 1 });
        await db.SaveChangesAsync();

        var notifier = new FakeNotifier();
        return (db, new TimetableService(db, notifier), notifier);
    }

    [Fact]
    public async Task CompleteDraft_IsPublishedAsVersionOne_AndUsersAreNotified()
    {
        var (_, service, notifier) = await SetupAsync();
        var (draft, result) = await service.GenerateDraftAsync("Spring");
        Assert.True(result.IsComplete);

        var published = await service.PublishAsync(draft.Id, "hod");

        Assert.True(published.Success && published.VersionNumber == 1);
        Assert.True((await service.GetCurrentPublishedAsync())!.Entries.Count == 2);
        Assert.True(notifier.Sent.SequenceEqual(new[] { 1 }));
    }

    [Fact]
    public async Task IncompleteDraft_CannotBePublished()
    {
        var (_, service, notifier) = await SetupAsync();
        var (draft, _) = await service.GenerateDraftAsync("Spring");
        var entry = draft.Entries.First();
        Assert.True((await service.RemoveEntryAsync(entry.Id)).Success);

        var published = await service.PublishAsync(draft.Id, "hod");

        Assert.False(published.Success);
        Assert.True(await service.GetCurrentPublishedAsync() == null && notifier.Sent.Count == 0);
    }

    [Fact]
    public async Task ManualMove_IntoABreak_IsRejected()
    {
        var (_, service, _) = await SetupAsync();
        var (draft, _) = await service.GenerateDraftAsync("Spring");
        var entry = draft.Entries.First();

        var result = await service.MoveEntryAsync(entry.Id, WorkDay.Monday, 3, entry.RoomId);

        Assert.False(result.Success);
    }

    [Fact]
    public async Task PublishedTimetable_CannotBeEditedOrPublishedTwice()
    {
        var (_, service, _) = await SetupAsync();
        var (draft, _) = await service.GenerateDraftAsync("Spring");
        await service.PublishAsync(draft.Id, "hod");
        var entry = draft.Entries.First();

        Assert.False((await service.MoveEntryAsync(entry.Id, WorkDay.Friday, 4, entry.RoomId)).Success);
        Assert.False((await service.RemoveEntryAsync(entry.Id)).Success);
        Assert.False((await service.PublishAsync(draft.Id, "hod")).Success);
    }

    [Fact]
    public async Task Revision_KeepsTheOlderVersion_Unchanged()
    {
        var (db, service, _) = await SetupAsync();
        var (first, _) = await service.GenerateDraftAsync("Spring");
        await service.PublishAsync(first.Id, "hod");

        var teacher = await db.Teachers.FirstOrDefaultAsync();
        teacher!.Name = "Renamed";
        await db.SaveChangesAsync();
        var (second, _) = await service.GenerateDraftAsync("Spring revised");
        await service.PublishAsync(second.Id, "hod");

        var v1 = await service.GetPublishedVersionAsync(1);
        var v2 = await service.GetPublishedVersionAsync(2);
        Assert.True(v1!.Entries.All(e => e.TeacherName == "Ayesha") && !v1.IsCurrent);
        Assert.True(v2!.Entries.All(e => e.TeacherName == "Renamed") && v2.IsCurrent);
    }

    [Fact]
    public async Task WorkingDays_AreUsedByTheGenerator_AndByPublishing()
    {
        var (db, service, _) = await SetupAsync();
        var (old, _) = await service.GenerateDraftAsync("All week");

        db.WorkingDays.Add(new WorkingDay { Day = WorkDay.Saturday });
        await db.SaveChangesAsync();
        var (saturday, _) = await service.GenerateDraftAsync("Saturday only");

        Assert.True(saturday.Entries.All(e => e.Day == WorkDay.Saturday));
        // the older draft now uses days that are no longer working days, so it must not be published
        Assert.False((await service.PublishAsync(old.Id, "hod")).Success);
    }
}
