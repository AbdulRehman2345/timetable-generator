using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Models;

namespace TimetableGenerator.Data;

/// <summary>The ONE place that reads the configured working days (used by the services and controllers).</summary>
public static class WorkingDayQueries
{
    /// <summary>Working days in week order; Monday to Friday until the coordinator changes them.</summary>
    public static async Task<List<WorkDay>> GetWorkingDaysAsync(this ApplicationDbContext db)
    {
        var days = (await db.WorkingDays.AsNoTracking().ToListAsync()).Select(d => d.Day).Distinct().OrderBy(d => d).ToList();
        return days.Count > 0 ? days : WorkingDay.Default.ToList();
    }
}
