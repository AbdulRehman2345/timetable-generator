using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.ViewModels;

namespace TimetableGenerator.Controllers;

public class TeachersController : CrudController<Teacher>
{
    public TeachersController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Teachers";
    protected override string[] Headers => new[] { "Name", "Email", "Max periods in a row", "Login account" };
    protected override IQueryable<Teacher> Query() => Db.Teachers.Include(t => t.ApplicationUser).OrderBy(t => t.Name);
    protected override string[] Row(Teacher t) =>
        new[] { t.Name, t.Email ?? "-", t.MaxConsecutivePeriods.ToString(), t.ApplicationUser?.Email ?? "none" };
    protected override int IdOf(Teacher t) => t.Id;
    protected override List<(string Text, string Action)> Extras(Teacher t) => new() { ("Availability", nameof(Availability)) };

    // Do not overwrite the login link when editing the other fields.
    protected override void Apply(Teacher existing, Teacher posted)
    {
        existing.Name = posted.Name;
        existing.Email = posted.Email;
        existing.MaxConsecutivePeriods = posted.MaxConsecutivePeriods;
    }

    // FR-03: teacher availability. Ticked boxes = NOT available at that day and period.
    [HttpGet]
    public async Task<IActionResult> Availability(int id)
    {
        var teacher = await Db.Teachers.AsNoTracking().Include(t => t.Unavailable).FirstOrDefaultAsync(t => t.Id == id);
        if (teacher is null) return NotFound();
        var periods = await Db.Periods.AsNoTracking().Where(p => !p.IsBreak).OrderBy(p => p.Number).ToListAsync();
        var blocked = teacher.Unavailable.Select(u => $"{u.Day}_{u.PeriodId}").ToHashSet();
        return View(new AvailabilityVm(teacher, periods, blocked, await WorkingDaysAsync()));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Availability(int id, string[]? blocked)
    {
        var teacher = await Db.Teachers.Include(t => t.Unavailable).FirstOrDefaultAsync(t => t.Id == id);
        if (teacher is null) return NotFound();

        var validPeriodIds = (await Db.Periods.Where(p => !p.IsBreak).Select(p => p.Id).ToListAsync()).ToHashSet();

        // Only the days shown on the form are replaced; ticks on a switched-off day are kept for later.
        var workingDays = await WorkingDaysAsync();
        Db.TeacherUnavailabilities.RemoveRange(teacher.Unavailable.Where(u => workingDays.Contains(u.Day)).ToList());
        await Db.SaveChangesAsync();

        foreach (var key in (blocked ?? Array.Empty<string>()).Distinct())
        {
            var parts = key.Split('_');
            if (parts.Length == 2 && Enum.TryParse<WorkDay>(parts[0], out var day) && workingDays.Contains(day)
                && int.TryParse(parts[1], out var periodId) && validPeriodIds.Contains(periodId))
            {
                Db.TeacherUnavailabilities.Add(new TeacherUnavailability { TeacherId = id, Day = day, PeriodId = periodId });
            }
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = "Availability saved.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<List<WorkDay>> WorkingDaysAsync()
    {
        var days = (await Db.WorkingDays.AsNoTracking().ToListAsync()).Select(d => d.Day).OrderBy(d => d).ToList();
        return days.Count > 0 ? days : WorkingDay.Default.ToList();
    }
}

public class CoursesController : CrudController<Course>
{
    public CoursesController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Courses";
    protected override string[] Headers => new[] { "Code", "Title", "Type" };
    protected override IQueryable<Course> Query() => Db.Courses.OrderBy(c => c.Code);
    protected override string[] Row(Course c) => new[] { c.Code, c.Title, c.IsLab ? "Lab" : "Theory" };
    protected override int IdOf(Course c) => c.Id;
}

public class SectionsController : CrudController<Section>
{
    public SectionsController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Sections";
    protected override string[] Headers => new[] { "Section", "Students" };
    protected override IQueryable<Section> Query() => Db.Sections.OrderBy(s => s.Name);
    protected override string[] Row(Section s) => new[] { s.Name, s.StudentCount.ToString() };
    protected override int IdOf(Section s) => s.Id;
}

public class RoomsController : CrudController<Room>
{
    public RoomsController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Rooms";
    protected override string[] Headers => new[] { "Room", "Capacity", "Type" };
    protected override IQueryable<Room> Query() => Db.Rooms.OrderBy(r => r.Name);
    protected override string[] Row(Room r) => new[] { r.Name, r.Capacity.ToString(), r.RoomType.ToString() };
    protected override int IdOf(Room r) => r.Id;
}

public class PeriodsController : CrudController<Period>
{
    public PeriodsController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Teaching periods and breaks";
    protected override string[] Headers => new[] { "Number", "Time", "Kind" };
    protected override IQueryable<Period> Query() => Db.Periods.OrderBy(p => p.Number);
    protected override string[] Row(Period p) => new[] { p.Number.ToString(), p.Label, p.IsBreak ? "Scheduled break" : "Teaching period" };
    protected override int IdOf(Period p) => p.Id;
}

public class AssignmentsController : CrudController<CourseAssignment>
{
    public AssignmentsController(ApplicationDbContext db) : base(db) { }
    protected override string Title => "Teacher - course - section assignments";
    protected override string[] Headers => new[] { "Teacher", "Course", "Section", "Sessions / week", "Periods / session" };
    protected override IQueryable<CourseAssignment> Query() =>
        Db.CourseAssignments.Include(a => a.Teacher).Include(a => a.Course).Include(a => a.Section)
            .OrderBy(a => a.Section!.Name).ThenBy(a => a.Course!.Code);
    protected override string[] Row(CourseAssignment a) => new[]
    {
        a.Teacher?.Name ?? "?", $"{a.Course?.Code} {a.Course?.Title}", a.Section?.Name ?? "?",
        a.SessionsPerWeek.ToString(), a.PeriodsPerSession.ToString()
    };
    protected override int IdOf(CourseAssignment a) => a.Id;

    protected override async Task PrepareFormAsync()
    {
        ViewBag.Teachers = new SelectList(await Db.Teachers.OrderBy(t => t.Name).ToListAsync(), "Id", "Name");
        ViewBag.Courses = new SelectList((await Db.Courses.OrderBy(c => c.Code).ToListAsync())
            .Select(c => new { c.Id, Text = $"{c.Code} - {c.Title}" + (c.IsLab ? " (Lab)" : "") }), "Id", "Text");
        ViewBag.Sections = new SelectList(await Db.Sections.OrderBy(s => s.Name).ToListAsync(), "Id", "Name");
    }

    protected override async Task ValidateModelAsync(CourseAssignment m)
    {
        if (!await Db.Teachers.AnyAsync(t => t.Id == m.TeacherId)) ModelState.AddModelError(nameof(m.TeacherId), "Choose a teacher.");
        if (!await Db.Courses.AnyAsync(c => c.Id == m.CourseId)) ModelState.AddModelError(nameof(m.CourseId), "Choose a course.");
        if (!await Db.Sections.AnyAsync(s => s.Id == m.SectionId)) ModelState.AddModelError(nameof(m.SectionId), "Choose a section.");
    }
}
