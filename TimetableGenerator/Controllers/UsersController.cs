using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.ViewModels;

namespace TimetableGenerator.Controllers;

/// <summary>FR-01: the coordinator creates login accounts. Teacher accounts are linked to a teacher record,
/// student accounts to a section, so each person sees only their own timetable.</summary>
[Authorize(Roles = Roles.Coordinator)]
public class UsersController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly ApplicationDbContext _db;

    public UsersController(UserManager<ApplicationUser> users, ApplicationDbContext db)
    {
        _users = users;
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var users = await _users.Users.AsNoTracking().Include(u => u.Section).OrderBy(u => u.Email).ToListAsync();
        var teacherByUser = (await _db.Teachers.AsNoTracking().Where(t => t.ApplicationUserId != null).ToListAsync())
            .ToDictionary(t => t.ApplicationUserId!, t => t.Name);

        var rows = new List<UserRow>();
        foreach (var u in users)
        {
            var roles = await _users.GetRolesAsync(u);
            var link = teacherByUser.TryGetValue(u.Id, out var tn) ? $"Teacher: {tn}"
                     : u.Section is not null ? $"Section: {u.Section.Name}" : "";
            rows.Add(new UserRow(u.Email ?? "", u.FullName, string.Join(", ", roles), link));
        }
        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> Create() => View(await LoadListsAsync(new CreateUserVm()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserVm vm)
    {
        if (!Roles.All.Contains(vm.Role)) ModelState.AddModelError(nameof(vm.Role), "Choose a role.");

        Teacher? teacher = null;
        if (vm.Role == Roles.Teacher)
        {
            teacher = vm.TeacherId is null ? null : await _db.Teachers.FirstOrDefaultAsync(t => t.Id == vm.TeacherId);
            if (teacher is null) ModelState.AddModelError(nameof(vm.TeacherId), "Choose the teacher record this account belongs to.");
            else if (teacher.ApplicationUserId is not null) ModelState.AddModelError(nameof(vm.TeacherId), "This teacher already has a login account.");
        }
        if (vm.Role == Roles.Student && (vm.SectionId is null || !await _db.Sections.AnyAsync(s => s.Id == vm.SectionId)))
            ModelState.AddModelError(nameof(vm.SectionId), "Choose the student's section.");

        if (!ModelState.IsValid) return View(await LoadListsAsync(vm));

        var user = new ApplicationUser
        {
            UserName = vm.Email,
            Email = vm.Email,
            EmailConfirmed = true,
            FullName = vm.FullName,
            SectionId = vm.Role == Roles.Student ? vm.SectionId : null
        };
        var result = await _users.CreateAsync(user, vm.Password);   // password is hashed by Identity
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(await LoadListsAsync(vm));
        }

        await _users.AddToRoleAsync(user, vm.Role);
        if (teacher is not null)
        {
            teacher.ApplicationUserId = user.Id;
            await _db.SaveChangesAsync();
        }
        TempData["Success"] = $"Account created for {vm.Email} ({vm.Role}).";
        return RedirectToAction(nameof(Index));
    }

    private async Task<CreateUserVm> LoadListsAsync(CreateUserVm vm)
    {
        vm.Teachers = (await _db.Teachers.AsNoTracking().Where(t => t.ApplicationUserId == null).OrderBy(t => t.Name).ToListAsync())
            .Select(t => new SelectListItem(t.Name, t.Id.ToString())).ToList();
        vm.Sections = (await _db.Sections.AsNoTracking().OrderBy(s => s.Name).ToListAsync())
            .Select(s => new SelectListItem(s.Name, s.Id.ToString())).ToList();
        return vm;
    }
}
