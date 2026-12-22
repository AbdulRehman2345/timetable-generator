using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.ViewModels;

namespace TimetableGenerator.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;
    public HomeController(ApplicationDbContext db) { _db = db; }

    [Authorize]
    public async Task<IActionResult> Index()
    {
        if (User.IsInRole(Roles.Teacher) || User.IsInRole(Roles.Student))
            return RedirectToAction("Index", "MyTimetable");

        var vm = new HomeViewModel
        {
            CurrentVersion = await _db.Set<PublishedTimetable>().OrderByDescending(p => p.VersionNumber).FirstOrDefaultAsync()
        };
        if (User.IsInRole(Roles.Coordinator))
        {
            vm.Stats = new List<StatItem>
            {
                new("Teachers",    await _db.Set<Teacher>().CountAsync(), "Teachers"),
                new("Courses",     await _db.Set<Course>().CountAsync(), "Courses"),
                new("Sections",    await _db.Set<Section>().CountAsync(), "Sections"),
                new("Rooms",       await _db.Set<Room>().CountAsync(), "Rooms"),
                new("Assignments", await _db.Set<CourseAssignment>().CountAsync(), "Assignments"),
                new("Drafts",      await _db.Set<Timetable>().CountAsync(), "Timetables"),
            };
        }
        return View(vm);
    }

    [AllowAnonymous, ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
