using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TimetableGenerator.Constants;
using TimetableGenerator.Services;

namespace TimetableGenerator.Controllers;

[Authorize(Roles = Roles.Coordinator)]
public class DemoDataController : Controller
{
    private readonly DemoDataService _demo;
    public DemoDataController(DemoDataService demo) { _demo = demo; }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Load()
    {
        if (await _demo.LoadAsync())
            TempData["Success"] = "Sample data loaded. Open Generate & publish to create a timetable.";
        else
            TempData["Error"] = "Sample data was not loaded because you already have data.";
        return RedirectToAction("Index", "Home");
    }
}
