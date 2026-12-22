using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Services;

namespace TimetableGenerator.Controllers;

/// <summary>FR-03: the coordinator chooses on which days classes are held.</summary>
[Authorize(Roles = Roles.Coordinator)]
public class WorkingDaysController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly TimetableService _svc;

    public WorkingDaysController(ApplicationDbContext db, TimetableService svc)
    {
        _db = db;
        _svc = svc;
    }

    public async Task<IActionResult> Index() => View(await _svc.GetWorkingDaysAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(WorkDay[]? days)
    {
        var chosen = (days ?? Array.Empty<WorkDay>()).Where(d => Enum.IsDefined(d)).Distinct().OrderBy(d => d).ToList();
        if (chosen.Count == 0)
        {
            TempData["Error"] = "Choose at least one working day.";
            return RedirectToAction(nameof(Index));
        }

        var existing = await _db.WorkingDays.ToListAsync();
        _db.WorkingDays.RemoveRange(existing.Where(e => !chosen.Contains(e.Day)).ToList());
        foreach (var day in chosen.Where(d => existing.All(e => e.Day != d)))
            _db.WorkingDays.Add(new WorkingDay { Day = day });
        await _db.SaveChangesAsync();   // one transaction

        TempData["Success"] = "Working days saved. Generate a new draft to apply them.";
        return RedirectToAction(nameof(Index));
    }
}
