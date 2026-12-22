using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Services;
using TimetableGenerator.ViewModels;

namespace TimetableGenerator.Controllers;

/// <summary>
/// Teacher and student view of the CURRENT published timetable (FR-01, FR-08, FR-10).
/// No action takes a teacher or section id from the browser: the server works it out from the
/// signed-in account, so changing the address cannot show someone else's schedule.
/// </summary>
[Authorize(Roles = Roles.Teacher + "," + Roles.Student)]
public class MyTimetableController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly TimetableService _svc;
    private readonly UserManager<ApplicationUser> _users;

    public MyTimetableController(ApplicationDbContext db, TimetableService svc, UserManager<ApplicationUser> users)
    {
        _db = db;
        _svc = svc;
        _users = users;
    }

    public async Task<IActionResult> Index() => View(await LoadAsync());

    public async Task<IActionResult> Export()
    {
        var vm = await LoadAsync();
        if (vm.Version is null || vm.Entries.Count == 0) return RedirectToAction(nameof(Index));

        var labels = vm.Grid.Periods.ToDictionary(p => p.Number, p => p.Label);
        var csv = ScheduleExport.ToCsv(vm.Entries, labels);
        return File(ScheduleExport.ToFileBytes(csv), "text/csv", $"my-timetable-v{vm.Version.VersionNumber}.csv");
    }

    private async Task<MyTimetableVm> LoadAsync()
    {
        var user = await _users.GetUserAsync(User);
        int? teacherId = null, sectionId = null;
        string owner = "";

        if (user is not null && User.IsInRole(Roles.Teacher))
        {
            var teacher = await _db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.ApplicationUserId == user.Id);
            teacherId = teacher?.Id;
            owner = teacher?.Name ?? "";
        }
        else if (user?.SectionId is int sid)
        {
            var section = await _db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid);
            sectionId = section?.Id;
            owner = section?.Name ?? "";
        }

        var published = await _svc.GetCurrentPublishedAsync();
        var mine = ScheduleExport.OwnEntries(published?.Entries ?? Enumerable.Empty<PublishedEntry>(), teacherId, sectionId);
        var periods = (await _db.Periods.AsNoTracking().OrderBy(p => p.Number).ToListAsync())
            .Select(p => new PeriodRow(p.Number, p.Label, p.IsBreak)).ToList();

        var days = await _svc.GridDaysAsync(mine.Select(e => e.Day));

        return new MyTimetableVm
        {
            Version = published,
            Owner = owner,
            IsLinked = teacherId is not null || sectionId is not null,
            Entries = mine,
            Grid = new GridVm
            {
                Days = days,
                Periods = periods,
                Items = mine.Select(e => new GridItem(e.Day, e.StartPeriod, e.Duration,
                    $"{e.CourseCode} {e.CourseTitle}",
                    teacherId is not null ? e.SectionName : e.TeacherName,
                    e.RoomName, null, false, e.IsLab)).ToList()
            }
        };
    }
}
