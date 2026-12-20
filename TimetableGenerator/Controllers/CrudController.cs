using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Data;

namespace TimetableGenerator.Controllers;

public sealed record CrudRow(int Id, string[] Cells, List<(string Text, string Action)> Extras);
public sealed record CrudIndexVm(string Title, string[] Headers, List<CrudRow> Rows);

/// <summary>
/// One reusable Add / Edit / Delete / List controller (FR-02, FR-03, FR-04).
/// Each data page (teachers, rooms, ...) only says WHAT to show; the saving and error handling is shared.
/// Permissions are enforced HERE on the server: only the Coordinator role may use these pages.
/// </summary>
[Authorize(Roles = Roles.Coordinator)]
public abstract class CrudController<T> : Controller where T : class, new()
{
    protected readonly ApplicationDbContext Db;
    protected CrudController(ApplicationDbContext db) { Db = db; }

    protected abstract string Title { get; }
    protected abstract string[] Headers { get; }
    protected abstract IQueryable<T> Query();
    protected abstract string[] Row(T item);
    protected abstract int IdOf(T item);

    protected virtual List<(string Text, string Action)> Extras(T item) => new();
    protected virtual Task PrepareFormAsync() => Task.CompletedTask;
    protected virtual Task ValidateModelAsync(T model) => Task.CompletedTask;
    protected virtual void Apply(T existing, T posted) => Db.Entry(existing).CurrentValues.SetValues(posted);

    public async Task<IActionResult> Index()
    {
        var items = await Query().AsNoTracking().ToListAsync();
        var vm = new CrudIndexVm(Title, Headers,
            items.Select(i => new CrudRow(IdOf(i), Row(i), Extras(i))).ToList());
        return View("~/Views/Shared/CrudIndex.cshtml", vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await PrepareFormAsync();
        return View("Form", new T());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(T model)
    {
        await ValidateModelAsync(model);
        if (ModelState.IsValid)
        {
            Db.Add(model);
            if (await TrySaveAsync())
            {
                TempData["Success"] = $"{Title}: record added.";
                return RedirectToAction(nameof(Index));
            }
            Db.Entry(model).State = EntityState.Detached;
        }
        await PrepareFormAsync();
        return View("Form", model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var item = await Db.Set<T>().FindAsync(id);
        if (item is null) return NotFound();
        await PrepareFormAsync();
        return View("Form", item);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, T model)
    {
        var existing = await Db.Set<T>().FindAsync(id);
        if (existing is null) return NotFound();

        Db.Entry(model).Property("Id").CurrentValue = id;
        await ValidateModelAsync(model);
        if (ModelState.IsValid)
        {
            Apply(existing, model);
            if (await TrySaveAsync())
            {
                TempData["Success"] = $"{Title}: record updated.";
                return RedirectToAction(nameof(Index));
            }
        }
        await PrepareFormAsync();
        return View("Form", model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var item = await Db.Set<T>().FindAsync(id);
        if (item is null) return NotFound();
        Db.Remove(item);
        try
        {
            await Db.SaveChangesAsync();
            TempData["Success"] = $"{Title}: record deleted.";
        }
        catch (DbUpdateException)
        {
            // Related data (assignments, timetables) still uses this record: keep data consistent.
            TempData["Error"] = "This record is still in use (for example in assignments or timetables), so it cannot be deleted.";
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await Db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("", "The record could not be saved. A record with the same name, code or number may already exist.");
            return false;
        }
    }
}
