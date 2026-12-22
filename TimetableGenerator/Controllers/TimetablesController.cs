using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;
using TimetableGenerator.Services;
using TimetableGenerator.ViewModels;

namespace TimetableGenerator.Controllers;

/// <summary>Coordinator pages: generate, review, adjust, publish (FR-05 .. FR-10). Thin: logic is in TimetableService.</summary>
[Authorize(Roles = Roles.Coordinator)]
public class TimetablesController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly TimetableService _svc;

    public TimetablesController(ApplicationDbContext db, TimetableService svc)
    {
        _db = db;
        _svc = svc;
    }

    public async Task<IActionResult> Index()
    {
        var drafts = await _db.Timetables.AsNoTracking().OrderByDescending(t => t.CreatedAt).ToListAsync();
        var published = await _svc.GetPublishedHistoryAsync();
        return View(new TimetablesIndexVm(drafts, published));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(string? name, int? seconds)
    {
        var options = new SchedulingOptions { TimeLimit = TimeSpan.FromSeconds(Math.Clamp(seconds ?? 10, 1, 120)) };
        var (draft, result) = await _svc.GenerateDraftAsync(name ?? "", options);
        TempData[result.IsComplete ? "Success" : "Warning"] = result.Message;
        return RedirectToAction(nameof(Draft), new { id = draft.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Regenerate(int id)
    {
        var made = await _svc.RegenerateKeepingLockedAsync(id, $"Regenerated {DateTime.Now:HH:mm}");
        if (made is null) return NotFound();
        TempData[made.Value.Result.IsComplete ? "Success" : "Warning"] = made.Value.Result.Message;
        return RedirectToAction(nameof(Draft), new { id = made.Value.Draft.Id });
    }

    // ----------------------------------------------------------------------------------------- draft view
    public async Task<IActionResult> Draft(int id, string? filter)
    {
        var draft = await _db.Timetables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (draft is null) return NotFound();

        var filters = await FilterOptionsAsync();
        var selected = ResolveFilter(filter, filters);
        var (kind, fid) = ParseFilter(selected);

        var entries = await _db.TimetableEntries.AsNoTracking().Where(e => e.TimetableId == id)
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Course)
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Teacher)
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Section)
            .Include(e => e.Room)
            .ToListAsync();

        var items = new List<GridItem>();
        foreach (var e in entries)
        {
            var a = e.CourseAssignment!;
            bool match = kind switch { 'S' => a.SectionId == fid, 'T' => a.TeacherId == fid, _ => e.RoomId == fid };
            if (!match) continue;
            var (l2, l3) = kind switch
            {
                'S' => (a.Teacher!.Name, e.Room!.Name),
                'T' => (a.Section!.Name, e.Room!.Name),
                _ => (a.Teacher!.Name, a.Section!.Name)
            };
            items.Add(new GridItem(e.Day, e.StartPeriod, e.Duration, $"{a.Course!.Code} {a.Course.Title}", l2, l3,
                e.Id, e.IsLocked, a.Course.IsLab));
        }

        // Required sessions that are still missing (incomplete drafts must identify them).
        var input = await _svc.BuildInputAsync();
        var checker = new ConstraintChecker(input);
        var placements = entries.Select(e => new Placement(e.CourseAssignmentId, e.Day, e.StartPeriod, e.Duration, e.RoomId)).ToList();
        var courses = input.Courses.ToDictionary(c => c.Id);
        var sections = input.Sections.ToDictionary(s => s.Id);
        var teachers = input.Teachers.ToDictionary(t => t.Id);
        var assign = input.Assignments.ToDictionary(a => a.Id);
        var missing = checker.FindMissing(placements).Select(m =>
        {
            var a = assign[m.AssignmentId];
            return new MissingSession(m.AssignmentId,
                $"{courses[a.CourseId].Code} - {sections[a.SectionId].Name} - {teachers[a.TeacherId].Name} (session {m.SessionNumber} of {a.SessionsPerWeek})",
                m.Reason);
        }).ToList();

        return View(new DraftVm
        {
            Timetable = draft,
            Filters = filters,
            Selected = selected,
            Missing = missing,
            Grid = new GridVm
            {
                Days = await _svc.GridDaysAsync(items.Select(i => i.Day)),
                Periods = await PeriodRowsAsync(),
                Items = items,
                Editable = draft.Status == TimetableStatus.Draft,
                Filter = selected
            }
        });
    }

    // ----------------------------------------------------------------------------------------- manual edits
    [HttpGet]
    public async Task<IActionResult> Move(int entryId)
    {
        var entry = await _db.TimetableEntries.AsNoTracking()
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Course)
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Section)
            .FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry is null) return NotFound();

        var vm = await NewPlacementFormAsync(entry.TimetableId, entry.CourseAssignmentId,
            $"{entry.CourseAssignment!.Course!.Code} - {entry.CourseAssignment.Section!.Name}", isMove: true);
        vm.Day = entry.Day;
        vm.StartPeriod = entry.StartPeriod;
        vm.RoomId = entry.RoomId;
        return View("PlacementForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int entryId, WorkDay day, int startPeriod, int roomId)
    {
        var entry = await _db.TimetableEntries.AsNoTracking()
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Course)
            .Include(e => e.CourseAssignment).ThenInclude(a => a!.Section)
            .FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry is null) return NotFound();

        var result = await _svc.MoveEntryAsync(entryId, day, startPeriod, roomId);
        if (result.Success)
        {
            TempData["Success"] = "Session moved. All rules are still satisfied.";
            return RedirectToAction(nameof(Draft), new { id = entry.TimetableId });
        }

        foreach (var error in result.Errors) ModelState.AddModelError("", error);
        var vm = await NewPlacementFormAsync(entry.TimetableId, entry.CourseAssignmentId,
            $"{entry.CourseAssignment!.Course!.Code} - {entry.CourseAssignment.Section!.Name}", isMove: true);
        vm.Day = day; vm.StartPeriod = startPeriod; vm.RoomId = roomId;
        return View("PlacementForm", vm);
    }

    [HttpGet]
    public async Task<IActionResult> Add(int timetableId, int assignmentId)
    {
        var label = await AssignmentLabelAsync(assignmentId);
        if (label is null) return NotFound();
        return View("PlacementForm", await NewPlacementFormAsync(timetableId, assignmentId, label, isMove: false));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int timetableId, int assignmentId, WorkDay day, int startPeriod, int roomId)
    {
        var label = await AssignmentLabelAsync(assignmentId);
        if (label is null) return NotFound();

        var result = await _svc.AddEntryAsync(timetableId, assignmentId, day, startPeriod, roomId);
        if (result.Success)
        {
            TempData["Success"] = "Session placed.";
            return RedirectToAction(nameof(Draft), new { id = timetableId });
        }
        foreach (var error in result.Errors) ModelState.AddModelError("", error);
        var vm = await NewPlacementFormAsync(timetableId, assignmentId, label, isMove: false);
        vm.Day = day; vm.StartPeriod = startPeriod; vm.RoomId = roomId;
        return View("PlacementForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int entryId, string? filter)
    {
        var entry = await _db.TimetableEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry is null) return NotFound();
        var result = await _svc.RemoveEntryAsync(entryId);
        TempData[result.Success ? "Success" : "Error"] = result.Success ? "Session removed from the draft." : string.Join(" ", result.Errors);
        return RedirectToAction(nameof(Draft), new { id = entry.TimetableId, filter });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Lock(int entryId, bool locked, string? filter)
    {
        var entry = await _db.TimetableEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry is null) return NotFound();
        await _svc.SetLockAsync(entryId, locked);
        return RedirectToAction(nameof(Draft), new { id = entry.TimetableId, filter });
    }

    // ----------------------------------------------------------------------------------------- publish
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        var result = await _svc.PublishAsync(id, User.Identity?.Name ?? "coordinator");
        if (result.Success)
        {
            TempData["Success"] = $"Published as version {result.VersionNumber}. Previous versions are kept in the history.";
            return RedirectToAction(nameof(Published), new { version = result.VersionNumber });
        }
        TempData["Errors"] = string.Join("\n", result.Errors);
        return RedirectToAction(nameof(Draft), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDraft(int id)
    {
        var draft = await _db.Timetables.FirstOrDefaultAsync(t => t.Id == id);
        if (draft is null) return NotFound();
        if (draft.Status != TimetableStatus.Draft)
        {
            TempData["Error"] = "A published timetable cannot be deleted.";
            return RedirectToAction(nameof(Index));
        }
        _db.Timetables.Remove(draft);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Draft deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ----------------------------------------------------------------------------------------- published (read only)
    public async Task<IActionResult> Published(int version, string? filter)
    {
        var pub = await _svc.GetPublishedVersionAsync(version);
        if (pub is null) return NotFound();

        var filters = new List<FilterOption>();
        filters.AddRange(pub.Entries.GroupBy(e => e.SectionId).Select(g => new FilterOption($"S:{g.Key}", g.First().SectionName, "Section")).OrderBy(f => f.Label));
        filters.AddRange(pub.Entries.GroupBy(e => e.TeacherId).Select(g => new FilterOption($"T:{g.Key}", g.First().TeacherName, "Teacher")).OrderBy(f => f.Label));
        filters.AddRange(pub.Entries.GroupBy(e => e.RoomId).Select(g => new FilterOption($"R:{g.Key}", g.First().RoomName, "Room")).OrderBy(f => f.Label));

        var selected = ResolveFilter(filter, filters);
        var (kind, fid) = ParseFilter(selected);

        var items = new List<GridItem>();
        foreach (var e in pub.Entries)
        {
            bool match = kind switch { 'S' => e.SectionId == fid, 'T' => e.TeacherId == fid, _ => e.RoomId == fid };
            if (!match) continue;
            var (l2, l3) = kind switch
            {
                'S' => (e.TeacherName, e.RoomName),
                'T' => (e.SectionName, e.RoomName),
                _ => (e.TeacherName, e.SectionName)
            };
            items.Add(new GridItem(e.Day, e.StartPeriod, e.Duration, $"{e.CourseCode} {e.CourseTitle}", l2, l3, null, false, e.IsLab));
        }

        return View(new PublishedVm
        {
            Timetable = pub,
            Filters = filters,
            Selected = selected,
            Grid = new GridVm { Days = await _svc.GridDaysAsync(items.Select(i => i.Day)), Periods = await PeriodRowsAsync(), Items = items, Editable = false, Filter = selected }
        });
    }

    /// <summary>CSV of one section, teacher or room of a published version (same filter as the screen).</summary>
    public async Task<IActionResult> Export(int version, string? filter)
    {
        var pub = await _svc.GetPublishedVersionAsync(version);
        if (pub is null) return NotFound();

        var (kind, id) = ParseFilter(filter ?? "");
        var entries = pub.Entries.Where(e => id == 0 ||
            (kind switch { 'S' => e.SectionId == id, 'T' => e.TeacherId == id, _ => e.RoomId == id })).ToList();
        var labels = (await PeriodRowsAsync()).ToDictionary(p => p.Number, p => p.Label);
        var csv = ScheduleExport.ToCsv(entries, labels);
        return File(ScheduleExport.ToFileBytes(csv), "text/csv", $"timetable-v{pub.VersionNumber}.csv");
    }

    // ----------------------------------------------------------------------------------------- helpers
    private async Task<List<PeriodRow>> PeriodRowsAsync() =>
        (await _db.Periods.AsNoTracking().OrderBy(p => p.Number).ToListAsync())
            .Select(p => new PeriodRow(p.Number, p.Label, p.IsBreak)).ToList();

    private async Task<List<FilterOption>> FilterOptionsAsync()
    {
        var list = new List<FilterOption>();
        list.AddRange((await _db.Sections.AsNoTracking().OrderBy(s => s.Name).ToListAsync()).Select(s => new FilterOption($"S:{s.Id}", s.Name, "Section")));
        list.AddRange((await _db.Teachers.AsNoTracking().OrderBy(t => t.Name).ToListAsync()).Select(t => new FilterOption($"T:{t.Id}", t.Name, "Teacher")));
        list.AddRange((await _db.Rooms.AsNoTracking().OrderBy(r => r.Name).ToListAsync()).Select(r => new FilterOption($"R:{r.Id}", r.Name, "Room")));
        return list;
    }

    private static string ResolveFilter(string? filter, List<FilterOption> options) =>
        filter is not null && options.Any(o => o.Value == filter) ? filter : options.FirstOrDefault()?.Value ?? "S:0";

    private static (char Kind, int Id) ParseFilter(string value) =>
        value.Length > 2 && value[1] == ':' && "STR".Contains(value[0]) && int.TryParse(value[2..], out var id)
            ? (value[0], id) : ('S', 0);

    private async Task<string?> AssignmentLabelAsync(int assignmentId)
    {
        var a = await _db.CourseAssignments.AsNoTracking().Include(x => x.Course).Include(x => x.Section).Include(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == assignmentId);
        return a is null ? null : $"{a.Course!.Code} {a.Course.Title} - {a.Section!.Name} - {a.Teacher!.Name}";
    }

    private async Task<PlacementFormVm> NewPlacementFormAsync(int timetableId, int assignmentId, string label, bool isMove)
    {
        var periods = await _db.Periods.AsNoTracking().Where(p => !p.IsBreak).OrderBy(p => p.Number).ToListAsync();
        var rooms = await _db.Rooms.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
        return new PlacementFormVm
        {
            TimetableId = timetableId,
            AssignmentId = assignmentId,
            Label = label,
            IsMove = isMove,
            Days = (await _svc.GetWorkingDaysAsync()).Select(d => new SelectListItem(d.ToString(), d.ToString())).ToList(),
            Periods = periods.Select(p => new SelectListItem($"{p.Number}  ({p.Label})", p.Number.ToString())).ToList(),
            Rooms = rooms.Select(r => new SelectListItem($"{r.Name} ({r.RoomType}, {r.Capacity})", r.Id.ToString())).ToList()
        };
    }
}
