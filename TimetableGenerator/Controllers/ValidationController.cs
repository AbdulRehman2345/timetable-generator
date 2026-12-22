using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TimetableGenerator.Constants;
using TimetableGenerator.Scheduling;

namespace TimetableGenerator.Controllers;

/// <summary>Runs the required validation scenarios on demand (used in the demonstration and the report).</summary>
[Authorize(Roles = Roles.Coordinator)]
public class ValidationController : Controller
{
    public IActionResult Index() => View(ValidationScenarios.RunAll());
}
