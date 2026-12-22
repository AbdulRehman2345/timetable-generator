using System.Text;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;

namespace TimetableGenerator.Services;

/// <summary>Called after a revision is published. Step 5 replaces the empty version with SignalR (WebSockets).</summary>
public interface ITimetableNotifier
{
    Task NotifyPublishedAsync(int versionNumber, string timetableName);
}

public sealed class NullTimetableNotifier : ITimetableNotifier
{
    public Task NotifyPublishedAsync(int versionNumber, string timetableName) => Task.CompletedTask;
}

public sealed record EditResult(bool Success, IReadOnlyList<string> Errors)
{
    public static EditResult Ok() => new(true, Array.Empty<string>());
    public static EditResult Fail(params string[] errors) => new(false, errors);
    public static EditResult Fail(IEnumerable<string> errors) => new(false, errors.ToList());
}

public sealed record PublishResult(bool Success, IReadOnlyList<string> Errors, int? VersionNumber);

/// <summary>
/// Business logic between the screens and the database:
///  generate a draft (FR-05/06), validate manual changes (FR-07), publish an immutable snapshot (FR-09/10).
/// Controllers stay thin; every rule lives here or in the Scheduling classes.
/// </summary>
public class TimetableService
{
    private readonly ApplicationDbContext _db;
    private readonly ITimetableNotifier _notifier;

    public TimetableService(ApplicationDbContext db, ITimetableNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    // ---------------------------------------------------------------------------------------------
    // Database entities  ->  engine input
    // ---------------------------------------------------------------------------------------------
    public async Task<SchedulingInput> BuildInputAsync()
    {
        var periods = await _db.Periods.AsNoTracking().OrderBy(p => p.Number).ToListAsync();
        var numberById = periods.ToDictionary(p => p.Id, p => p.Number);

        var teachers = await _db.Teachers.AsNoTracking().Include(t => t.Unavailable).ToListAsync();
        var rooms = await _db.Rooms.AsNoTracking().ToListAsync();
        var sections = await _db.Sections.AsNoTracking().ToListAsync();
        var courses = await _db.Courses.AsNoTracking().ToListAsync();
        var assignments = await _db.CourseAssignments.AsNoTracking().ToListAsync();

        return new SchedulingInput
        {
            Days = await GetWorkingDaysAsync(),
            Periods = periods.Select(p => new PeriodInfo(p.Number, p.IsBreak)).ToList(),
            Teachers = teachers.Select(t => new TeacherInfo(t.Id, t.Name, t.MaxConsecutivePeriods,
                t.Unavailable
                    .Where(u => numberById.ContainsKey(u.PeriodId))
                    .Select(u => (Day: u.Day, Period: numberById[u.PeriodId]))
                    .ToHashSet())).ToList(),
            Rooms = rooms.Select(r => new RoomInfo(r.Id, r.Name, r.Capacity, r.RoomType)).ToList(),
            Sections = sections.Select(s => new SectionInfo(s.Id, s.Name, s.StudentCount)).ToList(),
            Courses = courses.Select(c => new CourseInfo(c.Id, c.Code, c.Title, c.IsLab)).ToList(),
            Assignments = assignments.Select(a => new AssignmentInfo(a.Id, a.TeacherId, a.CourseId, a.SectionId,
                a.SessionsPerWeek, a.PeriodsPerSession)).ToList()
        };
    }

    /// <summary>The configured working days in week order (Monday to Friday until the coordinator changes them).</summary>
    public async Task<List<WorkDay>> GetWorkingDaysAsync()
    {
        var days = (await _db.WorkingDays.AsNoTracking().ToListAsync()).Select(d => d.Day).Distinct().OrderBy(d => d).ToList();
        return days.Count > 0 ? days : WorkingDay.Default.ToList();
    }

    /// <summary>Columns for a timetable grid: the working days plus any day that already has sessions,
    /// so changing the setting never hides sessions of an older draft or published version.</summary>
    public async Task<List<WorkDay>> GridDaysAsync(IEnumerable<WorkDay> daysInUse) =>
        (await GetWorkingDaysAsync()).Union(daysInUse).OrderBy(d => d).ToList();

    // ---------------------------------------------------------------------------------------------
    // Generate a draft
    // ---------------------------------------------------------------------------------------------
    public async Task<(Timetable Draft, SchedulingResult Result)> GenerateDraftAsync(string name, SchedulingOptions? options = null)
    {
        var input = await BuildInputAsync();
        var result = new TimetableScheduler().Generate(input, options);

        var draft = new Timetable
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"Draft {DateTime.Now:yyyy-MM-dd HH:mm}" : name.Trim(),
            Status = TimetableStatus.Draft,
            IsComplete = result.IsComplete,
            Report = BuildReport(input, result),
            CreatedAt = DateTime.UtcNow
        };
        var lockedSet = (options?.LockedPlacements ?? Array.Empty<Placement>()).ToHashSet();
        foreach (var p in result.Placements)
        {
            draft.Entries.Add(new TimetableEntry
            {
                CourseAssignmentId = p.AssignmentId,
                Day = p.Day,
                StartPeriod = p.StartPeriod,
                Duration = p.Duration,
                RoomId = p.RoomId,
                IsLocked = lockedSet.Contains(p)
            });
        }

        _db.Timetables.Add(draft);
        await _db.SaveChangesAsync();
        return (draft, result);
    }

    /// <summary>Optional extension: keep the locked sessions of an existing draft and generate a new draft around them.</summary>
    public async Task<(Timetable Draft, SchedulingResult Result)?> RegenerateKeepingLockedAsync(int draftId, string name, SchedulingOptions? options = null)
    {
        var old = await _db.Timetables.AsNoTracking().Include(t => t.Entries).FirstOrDefaultAsync(t => t.Id == draftId);
        if (old is null) return null;
        var locked = old.Entries.Where(e => e.IsLocked).Select(ToPlacement).ToList();
        var opts = new SchedulingOptions
        {
            MaxSteps = options?.MaxSteps ?? 500_000,
            TimeLimit = options?.TimeLimit ?? TimeSpan.FromSeconds(10),
            LockedPlacements = locked
        };
        return await GenerateDraftAsync(name, opts);
    }

    private static string BuildReport(SchedulingInput input, SchedulingResult result)
    {
        var assign = input.Assignments.ToDictionary(a => a.Id);
        var courses = input.Courses.ToDictionary(c => c.Id);
        var sections = input.Sections.ToDictionary(s => s.Id);
        var teachers = input.Teachers.ToDictionary(t => t.Id);

        string Label(int assignmentId)
        {
            if (!assign.TryGetValue(assignmentId, out var a)) return $"Assignment {assignmentId}";
            var c = courses.TryGetValue(a.CourseId, out var cc) ? cc.Code : "?";
            var s = sections.TryGetValue(a.SectionId, out var ss) ? ss.Name : "?";
            var t = teachers.TryGetValue(a.TeacherId, out var tt) ? tt.Name : "?";
            return $"{c} ({s}, {t})";
        }

        var sb = new StringBuilder();
        sb.AppendLine(result.IsComplete ? "STATUS: COMPLETE" : "STATUS: INCOMPLETE DRAFT - cannot be published");
        sb.AppendLine(result.Message);
        sb.AppendLine($"Steps: {result.Steps:N0}, time: {result.Elapsed.TotalSeconds:0.00} s.");

        if (result.Unallocated.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("UNALLOCATED SESSIONS:");
            foreach (var u in result.Unallocated)
                sb.AppendLine($"- {Label(u.AssignmentId)}, session {u.SessionNumber}: {u.Reason}");
        }
        if (result.InputConflicts.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("KNOWN INPUT CONFLICTS:");
            foreach (var c in result.InputConflicts) sb.AppendLine("- " + c);
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------------------------------------
    // Manual adjustments (FR-07): every change is validated BEFORE it is saved
    // ---------------------------------------------------------------------------------------------
    public async Task<EditResult> MoveEntryAsync(int entryId, WorkDay day, int startPeriod, int roomId)
    {
        var entry = await _db.TimetableEntries.Include(e => e.Timetable).FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry?.Timetable is null) return EditResult.Fail("That session was not found.");
        if (entry.Timetable.Status != TimetableStatus.Draft)
            return EditResult.Fail("Only drafts can be edited. Published timetables are read-only.");

        var input = await BuildInputAsync();
        var checker = new ConstraintChecker(input);
        var others = await LoadPlacementsAsync(entry.TimetableId, exceptEntryId: entryId);

        var candidate = new Placement(entry.CourseAssignmentId, day, startPeriod, entry.Duration, roomId);
        var violations = checker.CheckCandidate(candidate, others);
        if (violations.Count > 0)
            return EditResult.Fail(violations.Select(v => v.Message));

        entry.Day = day;
        entry.StartPeriod = startPeriod;
        entry.RoomId = roomId;
        await RefreshCompletenessAsync(entry.Timetable, input, checker);
        await _db.SaveChangesAsync();
        return EditResult.Ok();
    }

    /// <summary>Place one missing (unallocated) session by hand.</summary>
    public async Task<EditResult> AddEntryAsync(int timetableId, int assignmentId, WorkDay day, int startPeriod, int roomId)
    {
        var draft = await _db.Timetables.FirstOrDefaultAsync(t => t.Id == timetableId);
        if (draft is null) return EditResult.Fail("Timetable not found.");
        if (draft.Status != TimetableStatus.Draft) return EditResult.Fail("Only drafts can be edited.");

        var input = await BuildInputAsync();
        var checker = new ConstraintChecker(input);
        var assignment = input.Assignments.FirstOrDefault(a => a.Id == assignmentId);
        if (assignment is null) return EditResult.Fail("Assignment not found.");

        var existing = await LoadPlacementsAsync(timetableId, exceptEntryId: null);
        if (existing.Count(p => p.AssignmentId == assignmentId) >= assignment.SessionsPerWeek)
            return EditResult.Fail("All required weekly sessions of this assignment are already placed.");

        var candidate = new Placement(assignmentId, day, startPeriod, assignment.PeriodsPerSession, roomId);
        var violations = checker.CheckCandidate(candidate, existing);
        if (violations.Count > 0) return EditResult.Fail(violations.Select(v => v.Message));

        _db.TimetableEntries.Add(new TimetableEntry
        {
            TimetableId = timetableId,
            CourseAssignmentId = assignmentId,
            Day = day,
            StartPeriod = startPeriod,
            Duration = assignment.PeriodsPerSession,
            RoomId = roomId
        });
        await _db.SaveChangesAsync();
        await RefreshCompletenessAsync(draft, input, checker);
        await _db.SaveChangesAsync();
        return EditResult.Ok();
    }

    public async Task<EditResult> RemoveEntryAsync(int entryId)
    {
        var entry = await _db.TimetableEntries.Include(e => e.Timetable).FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry?.Timetable is null) return EditResult.Fail("That session was not found.");
        if (entry.Timetable.Status != TimetableStatus.Draft) return EditResult.Fail("Only drafts can be edited.");

        var draft = entry.Timetable;
        _db.TimetableEntries.Remove(entry);
        await _db.SaveChangesAsync();

        var input = await BuildInputAsync();
        await RefreshCompletenessAsync(draft, input, new ConstraintChecker(input));
        await _db.SaveChangesAsync();
        return EditResult.Ok();
    }

    /// <summary>Optional extension: lock/unlock an allocation so it is kept when regenerating.</summary>
    public async Task<EditResult> SetLockAsync(int entryId, bool locked)
    {
        var entry = await _db.TimetableEntries.Include(e => e.Timetable).FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry?.Timetable is null) return EditResult.Fail("That session was not found.");
        if (entry.Timetable.Status != TimetableStatus.Draft) return EditResult.Fail("Only drafts can be edited.");
        entry.IsLocked = locked;
        await _db.SaveChangesAsync();
        return EditResult.Ok();
    }

    // ---------------------------------------------------------------------------------------------
    // Publish (FR-09, FR-10): validated, complete drafts become an IMMUTABLE snapshot
    // ---------------------------------------------------------------------------------------------
    public async Task<PublishResult> PublishAsync(int timetableId, string publishedBy)
    {
        var draft = await _db.Timetables.Include(t => t.Entries).FirstOrDefaultAsync(t => t.Id == timetableId);
        if (draft is null) return new PublishResult(false, new[] { "Timetable not found." }, null);
        if (draft.Status != TimetableStatus.Draft)
            return new PublishResult(false, new[] { "Only a draft can be published." }, null);

        var input = await BuildInputAsync();
        var checker = new ConstraintChecker(input);
        var placements = draft.Entries.Select(ToPlacement).ToList();

        // Re-check everything from scratch: an incomplete or rule-breaking draft can NEVER be published.
        var errors = new List<string>();
        var missing = checker.FindMissing(placements);
        if (missing.Count > 0)
            errors.Add($"The draft is incomplete: {missing.Count} required session(s) are not placed.");
        errors.AddRange(checker.ValidateAll(placements).Select(v => v.Message));
        if (errors.Count > 0) return new PublishResult(false, errors, null);

        var assign = input.Assignments.ToDictionary(a => a.Id);
        var teachers = input.Teachers.ToDictionary(t => t.Id);
        var sections = input.Sections.ToDictionary(s => s.Id);
        var rooms = input.Rooms.ToDictionary(r => r.Id);
        var courses = input.Courses.ToDictionary(c => c.Id);

        int nextVersion = (await _db.PublishedTimetables.MaxAsync(p => (int?)p.VersionNumber) ?? 0) + 1;

        var snapshot = new PublishedTimetable
        {
            VersionNumber = nextVersion,
            Name = draft.Name,
            PublishedAtUtc = DateTime.UtcNow,
            PublishedBy = publishedBy,
            IsCurrent = true
        };
        foreach (var e in draft.Entries)
        {
            var a = assign[e.CourseAssignmentId];
            var course = courses[a.CourseId];
            snapshot.Entries.Add(new PublishedEntry
            {
                TeacherId = a.TeacherId,
                SectionId = a.SectionId,
                RoomId = e.RoomId,
                TeacherName = teachers[a.TeacherId].Name,
                SectionName = sections[a.SectionId].Name,
                RoomName = rooms[e.RoomId].Name,
                CourseCode = course.Code,
                CourseTitle = course.Title,
                IsLab = course.IsLab,
                Day = e.Day,
                StartPeriod = e.StartPeriod,
                Duration = e.Duration
            });
        }

        // The previous current version is KEPT (history) and only marked as not current.
        foreach (var old in await _db.PublishedTimetables.Where(p => p.IsCurrent).ToListAsync())
            old.IsCurrent = false;

        draft.Status = TimetableStatus.Published;
        draft.IsComplete = true;
        _db.PublishedTimetables.Add(snapshot);
        await _db.SaveChangesAsync();   // one SaveChanges = one database transaction: all or nothing

        await _notifier.NotifyPublishedAsync(nextVersion, snapshot.Name);
        return new PublishResult(true, Array.Empty<string>(), nextVersion);
    }

    // ---------------------------------------------------------------------------------------------
    // Reading published timetables (view only)
    // ---------------------------------------------------------------------------------------------
    public Task<PublishedTimetable?> GetCurrentPublishedAsync() =>
        _db.PublishedTimetables.AsNoTracking().Include(p => p.Entries)
            .FirstOrDefaultAsync(p => p.IsCurrent);

    public Task<PublishedTimetable?> GetPublishedVersionAsync(int versionNumber) =>
        _db.PublishedTimetables.AsNoTracking().Include(p => p.Entries)
            .FirstOrDefaultAsync(p => p.VersionNumber == versionNumber);

    public Task<List<PublishedTimetable>> GetPublishedHistoryAsync() =>
        _db.PublishedTimetables.AsNoTracking().OrderByDescending(p => p.VersionNumber).ToListAsync();

    // ---------------------------------------------------------------------------------------------
    private async Task<List<Placement>> LoadPlacementsAsync(int timetableId, int? exceptEntryId)
    {
        var entries = await _db.TimetableEntries.AsNoTracking()
            .Where(e => e.TimetableId == timetableId && (exceptEntryId == null || e.Id != exceptEntryId))
            .ToListAsync();
        return entries.Select(ToPlacement).ToList();
    }

    private async Task RefreshCompletenessAsync(Timetable draft, SchedulingInput input, ConstraintChecker checker)
    {
        var placements = await LoadPlacementsAsync(draft.Id, exceptEntryId: null);
        draft.IsComplete = checker.FindMissing(placements).Count == 0;
    }

    private static Placement ToPlacement(TimetableEntry e) =>
        new(e.CourseAssignmentId, e.Day, e.StartPeriod, e.Duration, e.RoomId);
}
