using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;
using Xunit;
namespace TimetableGenerator.Tests;

public class FuzzTests
{
    static SchedulingInput Random(Random r, out int units)
    {
        var days = new[] { WorkDay.Monday, WorkDay.Tuesday, WorkDay.Wednesday }.Take(r.Next(1, 4)).ToList();
        int np = r.Next(2, 5);
        bool brk = np >= 3 && r.Next(2) == 0;
        var periods = Enumerable.Range(1, np).Select(n => new PeriodInfo(n, brk && n == 2)).ToList();
        var teachers = Enumerable.Range(1, r.Next(1, 3)).Select(i =>
        {
            var un = new HashSet<(WorkDay Day, int Period)>();
            foreach (var d in days) foreach (var p in periods) if (r.Next(6) == 0) un.Add((d, p.Number));
            return new TeacherInfo(i, "T" + i, r.Next(1, 4), un);
        }).ToList();
        var rooms = Enumerable.Range(1, r.Next(1, 3)).Select(i => new RoomInfo(i, "R" + i, r.Next(20, 60), r.Next(3) == 0 ? RoomType.Lab : RoomType.Lecture)).ToList();
        var sections = Enumerable.Range(1, r.Next(1, 3)).Select(i => new SectionInfo(i, "S" + i, r.Next(20, 50))).ToList();
        var courses = Enumerable.Range(1, 3).Select(i => new CourseInfo(i, "C" + i, "Course " + i, r.Next(3) == 0)).ToList();
        var assigns = new List<AssignmentInfo>(); int id = 1; units = 0;
        foreach (var s in sections)
            foreach (var c in courses)
                if (r.Next(3) != 0)
                {
                    int sess = r.Next(1, 3), dur = r.Next(1, 3);
                    assigns.Add(new AssignmentInfo(id++, teachers[r.Next(teachers.Count)].Id, c.Id, s.Id, sess, dur));
                    units += sess;
                }
        return new SchedulingInput { Days = days, Periods = periods, Teachers = teachers, Rooms = rooms, Sections = sections, Courses = courses, Assignments = assigns };
    }

    // independent exhaustive search (no symmetry rule, no heuristics) -> is a complete timetable possible?
    static bool BruteForce(SchedulingInput input, ConstraintChecker chk)
    {
        var courses = input.Courses.ToDictionary(c => c.Id);
        var list = new List<AssignmentInfo>();
        foreach (var a in input.Assignments) for (int i = 0; i < a.SessionsPerWeek; i++) list.Add(a);
        var placed = new List<Placement>();
        bool Rec(int i)
        {
            if (i == list.Count) return true;
            var a = list[i];
            foreach (var d in input.Days) foreach (var p in input.Periods) foreach (var room in input.Rooms)
            {
                var c = new Placement(a.Id, d, p.Number, a.PeriodsPerSession, room.Id);
                if (chk.CheckCandidate(c, placed).Count != 0) continue;
                placed.Add(c); if (Rec(i + 1)) return true; placed.RemoveAt(placed.Count - 1);
            }
            return false;
        }
        return Rec(0);
    }

    [Fact]
    public void Fuzz_InvariantsHold_AndNoSolutionClaimMatchesBruteForce()
    {
        int complete = 0, none = 0, skippedBig = 0;
        for (int seed = 0; seed < 1500; seed++)
        {
            var r = new System.Random(seed);
            var input = Random(r, out var units);
            var chk = new ConstraintChecker(input);
            var res = new TimetableScheduler().Generate(input, new SchedulingOptions { MaxSteps = 2_000_000, TimeLimit = TimeSpan.FromSeconds(20) });

            // 1. whatever is returned never breaks a hard rule
            var bad = chk.ValidateAll(res.Placements);
            Assert.True(bad.Count == 0, $"seed {seed}: violations: {string.Join(" | ", bad.Select(v => v.Message))}");
            // 2. placed + unallocated == required
            Assert.True(res.Placements.Count + res.Unallocated.Count == units, $"seed {seed}: placed {res.Placements.Count} + unalloc {res.Unallocated.Count} != {units}");
            // 3. Complete means nothing missing
            if (res.IsComplete) { Assert.True(chk.FindMissing(res.Placements).Count == 0, $"seed {seed}: complete but missing"); complete++; }
            // 4. the search was never cut off in these tiny cases
            Assert.True(res.Outcome != SearchOutcome.SearchLimitReached, $"seed {seed}: limit hit");
            // 5. engine claim == brute force truth
            if (units <= 7)
            {
                bool truth = BruteForce(input, chk);
                Assert.True(truth == res.IsComplete, $"seed {seed}: engine complete={res.IsComplete} but brute force={truth}");
                if (!truth) none++;
            }
            else skippedBig++;
        }
        Console.WriteLine($"   fuzz: complete={complete}, proven-infeasible={none}, not brute-forced={skippedBig}");
    }

    [Fact]
    public void LockedPlacements_AreKept()
    {
        var input = new SchedulingInput
        {
            Periods = Enumerable.Range(1, 4).Select(n => new PeriodInfo(n, false)).ToList(),
            Teachers = new[] { new TeacherInfo(1, "T", 3, new HashSet<(WorkDay Day, int Period)>()) },
            Rooms = new[] { new RoomInfo(1, "R", 60, RoomType.Lecture) },
            Sections = new[] { new SectionInfo(1, "S", 30) },
            Courses = new[] { new CourseInfo(1, "C", "c", false) },
            Assignments = new[] { new AssignmentInfo(1, 1, 1, 1, 3, 1) }
        };
        var locked = new Placement(1, WorkDay.Friday, 4, 1, 1);
        var res = new TimetableScheduler().Generate(input, new SchedulingOptions { LockedPlacements = new[] { locked } });
        Assert.True(res.IsComplete, res.Message);
        Assert.Contains(res.Placements, p => p == locked);
        Assert.Equal(3, res.Placements.Count);
    }
}
