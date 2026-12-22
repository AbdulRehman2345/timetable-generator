# Refactoring record (CEP section 10)

## Single source for working days

**Problem (before):** the rule "read the configured days; if none, use Monday to Friday" was written twice,
in `TimetableService` and again in the teachers controller. The two copies already differed
(only one removed duplicates), so a later change could easily update one and miss the other.

Before, in `Controllers/DataControllers.cs`:
```csharp
private async Task<List<WorkDay>> WorkingDaysAsync()
{
    var days = (await Db.WorkingDays.AsNoTracking().ToListAsync()).Select(d => d.Day).OrderBy(d => d).ToList();
    return days.Count > 0 ? days : WorkingDay.Default.ToList();
}
```

**After:** one method in `Data/WorkingDayQueries.cs`, used by both places.
```csharp
public static async Task<List<WorkDay>> GetWorkingDaysAsync(this ApplicationDbContext db) { ... }
```

**Type of refactoring:** Extract Method to remove duplicated code.

**Behaviour:** unchanged. The availability page and the generator use the same days as before.

**Verification:** the solution builds and all tests pass after the change
(`PublishingTests.WorkingDays_AreUsedByTheGenerator_AndByPublishing` covers the generator side).
