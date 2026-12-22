using System.Diagnostics;
using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;
using Xunit;
namespace TimetableGenerator.Tests;

public class StressTests
{
    static SchedulingInput Dept(int sections, int theory, int labs, int maxConsec, int lectureRooms, int labRooms, bool sharedTeachers, int theorySessions = 3)
    {
        var periods = Enumerable.Range(1, 8).Select(n => new PeriodInfo(n, n == 5)).ToList();
        var secs = Enumerable.Range(1, sections).Select(i => new SectionInfo(i, "BSE-5" + (char)('A' + i - 1), 55 - i * 3)).ToList();
        var courses = new List<CourseInfo>(); var teachers = new List<TeacherInfo>();
        for (int i = 1; i <= theory + labs; i++)
        {
            courses.Add(new CourseInfo(i, "C" + i, "Course " + i, i > theory));
            teachers.Add(new TeacherInfo(i, "Teacher " + i, i > theory ? Math.Max(maxConsec, 3) : maxConsec, new HashSet<(WorkDay Day, int Period)>()));
        }
        var rooms = new List<RoomInfo>();
        for (int i = 1; i <= lectureRooms; i++) rooms.Add(new RoomInfo(i, "R" + i, 60, RoomType.Lecture));
        for (int i = 1; i <= labRooms; i++) rooms.Add(new RoomInfo(100 + i, "LAB" + i, 60, RoomType.Lab));
        var assigns = new List<AssignmentInfo>(); int id = 1;
        foreach (var s in secs) foreach (var c in courses)
            assigns.Add(new AssignmentInfo(id++, sharedTeachers ? c.Id : ((s.Id - 1) * (theory + labs) + c.Id), c.Id, s.Id, c.IsLab ? 1 : theorySessions, c.IsLab ? 3 : 1));
        if (!sharedTeachers)
            for (int t = teachers.Count + 1; t <= sections * (theory + labs); t++)
                teachers.Add(new TeacherInfo(t, "Teacher " + t, maxConsec, new HashSet<(WorkDay Day, int Period)>()));
        return new SchedulingInput { Periods = periods, Teachers = teachers, Rooms = rooms, Sections = secs, Courses = courses, Assignments = assigns };
    }

    static void Run(string name, SchedulingInput input, bool expectComplete)
    {
        var sw = Stopwatch.StartNew();
        var res = new TimetableScheduler().Generate(input, new SchedulingOptions { TimeLimit = TimeSpan.FromSeconds(20) });
        var bad = new ConstraintChecker(input).ValidateAll(res.Placements);
        Console.WriteLine($"   {name}: {res.Outcome}, placed {res.Placements.Count}, unallocated {res.Unallocated.Count}, steps {res.Steps:N0}, {sw.Elapsed.TotalSeconds:0.00}s");
        Assert.True(bad.Count == 0, name + " violations: " + string.Join(" | ", bad.Select(v => v.Message)));
        if (expectComplete) Assert.True(res.IsComplete, name + ": " + res.Message);
    }

    [Fact]
    public void Stress_Realistic_Departments()
    {
        Run("3 sections, 5 theory + 2 labs, max 3 in a row, own-section teachers", Dept(3, 5, 2, 3, 3, 2, true), true);
        Run("3 sections, strict max 2 in a row", Dept(3, 5, 2, 2, 3, 2, true), true);
        Run("3 sections, 6 theory + 2 labs, 3 rooms", Dept(3, 6, 2, 3, 3, 2, true), true);
        Run("3 sections, teachers NOT shared", Dept(3, 6, 2, 3, 3, 2, false), true);
        Run("3 sections, only 2 lecture rooms", Dept(3, 6, 2, 3, 2, 2, true), true);
        Run("3 sections, ONE lab room", Dept(3, 5, 2, 3, 3, 1, true), true);
    }

    [Fact]
    public void Stress_RandomUnavailability_NeverBreaksRules_AndFinishesInTime()
    {
        int done = 0, partial = 0;
        for (int seed = 0; seed < 25; seed++)
        {
            var r = new System.Random(seed);
            var d = Dept(3, 5, 2, 3, 3, 2, true);
            var teachers = d.Teachers.Select(t =>
            {
                var un = new HashSet<(WorkDay Day, int Period)>();
                foreach (var day in d.Days) foreach (var p in d.Periods.Where(p => !p.IsBreak)) if (r.Next(100) < 30) un.Add((day, p.Number));
                return t with { Unavailable = un };
            }).ToList();
            var input = new SchedulingInput { Days = d.Days, Periods = d.Periods, Teachers = teachers, Rooms = d.Rooms, Sections = d.Sections, Courses = d.Courses, Assignments = d.Assignments };
            var sw = Stopwatch.StartNew();
            var res = new TimetableScheduler().Generate(input, new SchedulingOptions { TimeLimit = TimeSpan.FromSeconds(10) });
            var chk = new ConstraintChecker(input);
            var bad = chk.ValidateAll(res.Placements);
            Assert.True(bad.Count == 0, $"seed {seed}: " + string.Join(" | ", bad.Select(v => v.Message)));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(13), $"seed {seed} took {sw.Elapsed}");
            Assert.True(res.Placements.Count + res.Unallocated.Count == input.Assignments.Sum(a => a.SessionsPerWeek), $"seed {seed}: counts");
            if (res.IsComplete) done++; else partial++;
        }
        Console.WriteLine($"   30% random teacher unavailability, 25 runs: complete={done}, partial={partial}");
    }

    [Fact]
    public void Stress_Overloaded_StopsWithinLimit_AndReportsHonestly()
    {
        // 2 lecture rooms, 4 sections, 8 theory courses x 4 sessions: far more than 35 slots x 2 rooms
        var input = Dept(4, 8, 2, 3, 2, 2, true, theorySessions: 4);
        var sw = Stopwatch.StartNew();
        var res = new TimetableScheduler().Generate(input, new SchedulingOptions { TimeLimit = TimeSpan.FromSeconds(5) });
        var bad = new ConstraintChecker(input).ValidateAll(res.Placements);
        Console.WriteLine($"   overloaded: {res.Outcome}, placed {res.Placements.Count}, unallocated {res.Unallocated.Count}, {sw.Elapsed.TotalSeconds:0.00}s");
        Console.WriteLine("   message: " + res.Message);
        Assert.True(bad.Count == 0);
        Assert.False(res.IsComplete);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(8), "ran far past the limit: " + sw.Elapsed);
        Assert.NotEmpty(res.Unallocated);
        Assert.NotEmpty(res.InputConflicts);
    }
}
