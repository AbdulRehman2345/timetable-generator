using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;
using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;

namespace TimetableGenerator.Services;

/// <summary>Copies the sample department into an EMPTY database. It never overwrites real data.</summary>
public class DemoDataService
{
    private readonly ApplicationDbContext _db;
    public DemoDataService(ApplicationDbContext db) { _db = db; }

    public async Task<bool> LoadAsync()
    {
        if (await _db.Teachers.AnyAsync() || await _db.Courses.AnyAsync() || await _db.Sections.AnyAsync()
            || await _db.Rooms.AnyAsync() || await _db.CourseAssignments.AnyAsync())
            return false;

        var sample = SampleDepartment.Create();
        var periodId = (await _db.Periods.ToListAsync()).ToDictionary(p => p.Number, p => p.Id);

        // Objects are linked by reference; the database gives them their real ids on save.
        var teachers = sample.Teachers.ToDictionary(t => t.Id, t =>
        {
            var teacher = new Teacher { Name = t.Name, MaxConsecutivePeriods = t.MaxConsecutivePeriods };
            foreach (var (day, period) in t.Unavailable)
                if (periodId.TryGetValue(period, out var pid))
                    teacher.Unavailable.Add(new TeacherUnavailability { Day = day, PeriodId = pid });
            return teacher;
        });
        var courses = sample.Courses.ToDictionary(c => c.Id, c => new Course { Code = c.Code, Title = c.Title, IsLab = c.IsLab });
        var sections = sample.Sections.ToDictionary(s => s.Id, s => new Section { Name = s.Name, StudentCount = s.Size });

        _db.Teachers.AddRange(teachers.Values.ToArray());
        _db.Courses.AddRange(courses.Values.ToArray());
        _db.Sections.AddRange(sections.Values.ToArray());
        _db.Rooms.AddRange(sample.Rooms.Select(r => new Room { Name = r.Name, Capacity = r.Capacity, RoomType = r.Type }).ToArray());
        await using var transaction = await _db.Database.BeginTransactionAsync();   // all or nothing
        await _db.SaveChangesAsync();

        _db.CourseAssignments.AddRange(sample.Assignments.Select(a => new CourseAssignment
        {
            TeacherId = teachers[a.TeacherId].Id,
            CourseId = courses[a.CourseId].Id,
            SectionId = sections[a.SectionId].Id,
            SessionsPerWeek = a.SessionsPerWeek,
            PeriodsPerSession = a.PeriodsPerSession
        }).ToArray());
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}
