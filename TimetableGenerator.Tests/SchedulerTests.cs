using TimetableGenerator.Models;
using TimetableGenerator.Scheduling;
using Xunit;

namespace TimetableGenerator.Tests;

/// <summary>
/// Unit tests for the scheduling engine. They cover the six validation scenarios required by the CEP
/// (valid timetable, clashes, low room capacity, unavailable teacher, consecutive lab periods,
/// unallocated sessions) plus the search-limit rule, the teacher break rule and a realistic dataset.
/// </summary>
public class SchedulerTests
{
    // ---------- small helpers to build test data ----------
    private static readonly WorkDay[] AllDays = Enum.GetValues<WorkDay>();

    // 8 periods; period 5 is the scheduled break.
    private static List<PeriodInfo> StdPeriods() =>
        Enumerable.Range(1, 8).Select(n => new PeriodInfo(n, n == 5)).ToList();

    private static TeacherInfo MakeTeacher(int id, string name, int maxConsecutive = 3, params (WorkDay, int)[] unavailable) =>
        new(id, name, maxConsecutive, new HashSet<(WorkDay Day, int Period)>(unavailable));

    private static SchedulingInput Input(IEnumerable<TeacherInfo> teachers, IEnumerable<SectionInfo> sections,
        IEnumerable<RoomInfo> rooms, IEnumerable<CourseInfo> courses, IEnumerable<AssignmentInfo> assignments) =>
        new()
        {
            Days = AllDays,
            Periods = StdPeriods(),
            Teachers = teachers.ToList(),
            Sections = sections.ToList(),
            Rooms = rooms.ToList(),
            Courses = courses.ToList(),
            Assignments = assignments.ToList()
        };

    private static readonly SectionInfo SecA = new(1, "BSE-5A", 50);
    private static readonly SectionInfo SecB = new(2, "BSE-5B", 30);
    private static readonly RoomInfo Big = new(1, "R-101", 60, RoomType.Lecture);
    private static readonly RoomInfo Small = new(2, "R-102", 40, RoomType.Lecture);
    private static readonly RoomInfo Lab1 = new(3, "LAB-1", 50, RoomType.Lab);
    private static readonly CourseInfo Theory1 = new(1, "SEN-311", "Software Construction", false);
    private static readonly CourseInfo Theory2 = new(2, "SEN-312", "Databases", false);
    private static readonly CourseInfo LabCourse = new(3, "SEL-311", "Software Construction Lab", true);

    // ---------- Scenario 1: a valid timetable ----------
    [Fact]
    public void ValidTimetable_IsComplete_AndSatisfiesAllRules()
    {
        var input = Input(
            new[] { MakeTeacher(1, "Ms Arif"), MakeTeacher(2, "Mr Nauman") },
            new[] { SecA, SecB },
            new[] { Big, Small, Lab1 },
            new[] { Theory1, Theory2, LabCourse },
            new[]
            {
                new AssignmentInfo(1, 1, 1, 1, 3, 1),   // Theory1, section A, 3 x 1 period
                new AssignmentInfo(2, 1, 1, 2, 3, 1),   // same teacher, section B
                new AssignmentInfo(3, 2, 3, 1, 1, 3),   // lab for section A, 1 x 3 periods
            });

        var result = new TimetableScheduler().Generate(input);
        var checker = new ConstraintChecker(input);

        Assert.True(result.IsComplete, result.Message);
        Assert.Equal(7, result.Placements.Count);
        Assert.Empty(result.Unallocated);
        Assert.Empty(checker.ValidateAll(result.Placements));
        Assert.Empty(checker.FindMissing(result.Placements));
    }

    // ---------- Scenario 2: clashes (teacher, section, room) ----------
    [Fact]
    public void TeacherClash_IsRejected()
    {
        var input = TwoAssignmentsSameTeacher();
        var checker = new ConstraintChecker(input);
        var existing = new[] { new Placement(1, WorkDay.Monday, 1, 1, 1) };
        var candidate = new Placement(2, WorkDay.Monday, 1, 1, 2);   // other section, other room, same teacher

        var violations = checker.CheckCandidate(candidate, existing);
        Assert.Contains(violations, v => v.Code == "TEACHER_CLASH");
    }

    [Fact]
    public void SectionClash_IsRejected()
    {
        var input = Input(
            new[] { MakeTeacher(1, "T1"), MakeTeacher(2, "T2") }, new[] { SecA }, new[] { Big, Small },
            new[] { Theory1, Theory2 },
            new[] { new AssignmentInfo(1, 1, 1, 1, 1, 1), new AssignmentInfo(2, 2, 2, 1, 1, 1) });
        var checker = new ConstraintChecker(input);
        var existing = new[] { new Placement(1, WorkDay.Tuesday, 2, 1, 1) };
        var candidate = new Placement(2, WorkDay.Tuesday, 2, 1, 2);  // same section, different teacher and room

        Assert.Contains(checker.CheckCandidate(candidate, existing), v => v.Code == "SECTION_CLASH");
    }

    [Fact]
    public void RoomClash_IsRejected()
    {
        var input = Input(
            new[] { MakeTeacher(1, "T1"), MakeTeacher(2, "T2") }, new[] { SecA, SecB }, new[] { Big },
            new[] { Theory1, Theory2 },
            new[] { new AssignmentInfo(1, 1, 1, 1, 1, 1), new AssignmentInfo(2, 2, 2, 2, 1, 1) });
        var checker = new ConstraintChecker(input);
        var existing = new[] { new Placement(1, WorkDay.Wednesday, 3, 1, 1) };
        var candidate = new Placement(2, WorkDay.Wednesday, 3, 1, 1);  // different teacher and section, same room

        Assert.Contains(checker.CheckCandidate(candidate, existing), v => v.Code == "ROOM_CLASH");
    }

    // ---------- Scenario 3: insufficient room capacity ----------
    [Fact]
    public void InsufficientCapacity_IsRejected_AndReportedAsInputConflict()
    {
        // Section A has 50 students; the only lecture room holds 40.
        var input = Input(new[] { MakeTeacher(1, "T1") }, new[] { SecA }, new[] { Small }, new[] { Theory1 },
            new[] { new AssignmentInfo(1, 1, 1, 1, 2, 1) });
        var checker = new ConstraintChecker(input);

        Assert.Contains(checker.CheckCandidate(new Placement(1, WorkDay.Monday, 1, 1, 2), Array.Empty<Placement>()),
            v => v.Code == "CAPACITY");

        var result = new TimetableScheduler().Generate(input);
        Assert.False(result.IsComplete);
        Assert.Equal(2, result.Unallocated.Count);
        Assert.Contains(result.InputConflicts, c => c.Contains("no Lecture room can hold 50"));
    }

    // ---------- Scenario 4: unavailable teacher ----------
    [Fact]
    public void UnavailableTeacher_IsNeverScheduledInThatSlot()
    {
        var blocked = new (WorkDay, int)[] { (WorkDay.Monday, 1), (WorkDay.Monday, 2) };
        var input = Input(new[] { MakeTeacher(1, "T1", 3, blocked) }, new[] { SecB }, new[] { Big }, new[] { Theory1 },
            new[] { new AssignmentInfo(1, 1, 1, 2, 3, 1) });
        var checker = new ConstraintChecker(input);

        Assert.Contains(checker.CheckCandidate(new Placement(1, WorkDay.Monday, 1, 1, 1), Array.Empty<Placement>()),
            v => v.Code == "TEACHER_UNAVAILABLE");

        var result = new TimetableScheduler().Generate(input);
        Assert.True(result.IsComplete);
        Assert.DoesNotContain(result.Placements, p => p.Day == WorkDay.Monday && p.StartPeriod <= 2);
    }

    // ---------- Scenario 5: consecutive laboratory periods ----------
    [Fact]
    public void LabSession_UsesConsecutivePeriods_InALabRoom_NeverAcrossBreak()
    {
        var input = Input(new[] { MakeTeacher(1, "T1") }, new[] { SecA }, new[] { Big, Lab1 }, new[] { LabCourse },
            new[] { new AssignmentInfo(1, 1, 3, 1, 2, 3) });   // two lab sessions of 3 periods

        var result = new TimetableScheduler().Generate(input);

        Assert.True(result.IsComplete, result.Message);
        foreach (var p in result.Placements)
        {
            Assert.Equal(3, p.Duration);
            Assert.Equal(Lab1.Id, p.RoomId);
            Assert.DoesNotContain(5, Enumerable.Range(p.StartPeriod, p.Duration));   // period 5 is the break
        }
    }

    [Fact]
    public void LabSession_AcrossBreak_IsRejected()
    {
        var input = Input(new[] { MakeTeacher(1, "T1") }, new[] { SecA }, new[] { Lab1 }, new[] { LabCourse },
            new[] { new AssignmentInfo(1, 1, 3, 1, 1, 3) });
        var checker = new ConstraintChecker(input);

        // periods 4,5,6 include the break
        Assert.Contains(checker.CheckCandidate(new Placement(1, WorkDay.Monday, 4, 3, 3), Array.Empty<Placement>()),
            v => v.Code == "BREAK");
    }

    [Fact]
    public void LabCourse_InLectureRoom_IsRejected()
    {
        var input = Input(new[] { MakeTeacher(1, "T1") }, new[] { SecA }, new[] { Big, Lab1 }, new[] { LabCourse },
            new[] { new AssignmentInfo(1, 1, 3, 1, 1, 3) });
        var checker = new ConstraintChecker(input);

        Assert.Contains(checker.CheckCandidate(new Placement(1, WorkDay.Monday, 1, 3, Big.Id), Array.Empty<Placement>()),
            v => v.Code == "ROOM_TYPE");
    }

    // ---------- Scenario 6: input that leaves sessions unallocated ----------
    [Fact]
    public void ImpossibleInput_LeavesSessionsUnallocated_AndSaysWhy()
    {
        // The teacher is free only on Monday periods 1 and 2, but needs 3 sessions per week.
        var allSlots = from d in AllDays from p in new[] { 1, 2, 3, 4, 6, 7, 8 } select (d, p);
        var blocked = allSlots.Where(s => !(s.d == WorkDay.Monday && (s.p == 1 || s.p == 2))).ToArray();
        var input = Input(new[] { MakeTeacher(1, "T1", 3, blocked) }, new[] { SecB }, new[] { Big }, new[] { Theory1 },
            new[] { new AssignmentInfo(1, 1, 1, 2, 3, 1) });

        var result = new TimetableScheduler().Generate(input);

        Assert.False(result.IsComplete);
        Assert.Equal(SearchOutcome.NoSolutionExists, result.Outcome);   // search finished: proof there is none
        Assert.Equal(2, result.Placements.Count);
        Assert.Single(result.Unallocated);
        Assert.NotEmpty(result.Unallocated[0].Reason);
        Assert.Contains(result.InputConflicts, c => c.Contains("needs 3 periods per week but has only 2"));
    }

    // ---------- Search limit: must NOT claim that no schedule exists ----------
    [Fact]
    public void SearchLimit_ReportsLimit_AndDoesNotClaimNoScheduleExists()
    {
        var input = TwoAssignmentsSameTeacher();
        var result = new TimetableScheduler().Generate(input, new SchedulingOptions { MaxSteps = 1 });

        Assert.Equal(SearchOutcome.SearchLimitReached, result.Outcome);
        Assert.Contains("not found within the search limit", result.Message);
        Assert.Contains("does not mean that no valid schedule exists", result.Message);
    }

    // ---------- Teacher break rule: no more than N periods in a row ----------
    [Fact]
    public void ConsecutiveLimit_BlocksThirdPeriodInARow_WhenLimitIsTwo()
    {
        var input = Input(new[] { MakeTeacher(1, "T1", 2) }, new[] { SecA, SecB }, new[] { Big, Small },
            new[] { Theory1 },
            new[]
            {
                new AssignmentInfo(1, 1, 1, 1, 2, 1),
                new AssignmentInfo(2, 1, 1, 2, 1, 1)
            });
        var checker = new ConstraintChecker(input);
        var existing = new[]
        {
            new Placement(1, WorkDay.Monday, 1, 1, 1),
            new Placement(1, WorkDay.Monday, 2, 1, 1)
        };

        Assert.Contains(checker.CheckCandidate(new Placement(2, WorkDay.Monday, 3, 1, 2), existing),
            v => v.Code == "CONSECUTIVE_LIMIT");
        // period 4 leaves a free period (3) in between, so it is allowed
        Assert.DoesNotContain(checker.CheckCandidate(new Placement(2, WorkDay.Monday, 4, 1, 2), existing),
            v => v.Code == "CONSECUTIVE_LIMIT");
        // after the break there is no problem either
        Assert.Empty(checker.CheckCandidate(new Placement(2, WorkDay.Monday, 6, 1, 2), existing));
    }

    [Fact]
    public void GeneratedTimetable_NeverGivesTeacherMoreThanLimitInARow()
    {
        var input = Input(new[] { MakeTeacher(1, "T1", 2) }, new[] { SecA, SecB }, new[] { Big, Small },
            new[] { Theory1 },
            new[] { new AssignmentInfo(1, 1, 1, 1, 6, 1), new AssignmentInfo(2, 1, 1, 2, 6, 1) });

        var result = new TimetableScheduler().Generate(input);
        Assert.True(result.IsComplete, result.Message);

        foreach (var day in AllDays)
        {
            var periods = result.Placements.Where(p => p.Day == day).Select(p => p.StartPeriod).OrderBy(p => p).ToList();
            int run = 1;
            for (int i = 1; i < periods.Count; i++)
            {
                run = periods[i] == periods[i - 1] + 1 ? run + 1 : 1;
                Assert.True(run <= 2, $"Teacher has {run} periods in a row on {day}");
            }
        }
    }

    // ---------- Manual edit validation (FR-07) ----------
    [Fact]
    public void ManualMove_IntoAClash_IsRejected()
    {
        var input = TwoAssignmentsSameTeacher();
        var checker = new ConstraintChecker(input);
        var timetable = new List<Placement>
        {
            new(1, WorkDay.Monday, 1, 1, 1),
            new(2, WorkDay.Monday, 2, 1, 2)
        };

        // Move session 2 to Monday period 1: validate against everything EXCEPT the session being moved.
        var others = timetable.Where(p => p.AssignmentId != 2).ToList();
        var moved = new Placement(2, WorkDay.Monday, 1, 1, 2);
        Assert.NotEmpty(checker.CheckCandidate(moved, others));
    }

    // ---------- Realistic dataset + measurable performance target ----------
    [Fact]
    public void RealisticDataset_ThreeSections_IsGeneratedWithin10Seconds()
    {
        var sections = new[] { new SectionInfo(1, "BSE-5A", 50), new SectionInfo(2, "BSE-5B", 45), new SectionInfo(3, "BSE-5C", 40) };
        var rooms = new[]
        {
            new RoomInfo(1, "R-101", 60, RoomType.Lecture), new RoomInfo(2, "R-102", 60, RoomType.Lecture),
            new RoomInfo(3, "R-103", 50, RoomType.Lecture),
            new RoomInfo(4, "LAB-1", 50, RoomType.Lab), new RoomInfo(5, "LAB-2", 50, RoomType.Lab)
        };
        var courses = new List<CourseInfo>();
        var teachers = new List<TeacherInfo>();
        for (int i = 1; i <= 4; i++) { courses.Add(new CourseInfo(i, $"TH-{i}", $"Theory {i}", false)); teachers.Add(MakeTeacher(i, $"Teacher {i}")); }
        for (int i = 5; i <= 6; i++) { courses.Add(new CourseInfo(i, $"LB-{i}", $"Lab {i}", true)); teachers.Add(MakeTeacher(i, $"Teacher {i}")); }

        var assignments = new List<AssignmentInfo>();
        int id = 1;
        foreach (var s in sections)
            foreach (var c in courses)
                assignments.Add(new AssignmentInfo(id++, c.Id, c.Id, s.Id, c.IsLab ? 1 : 3, c.IsLab ? 3 : 1));

        var input = Input(teachers, sections, rooms, courses, assignments);
        var result = new TimetableScheduler().Generate(input);
        var checker = new ConstraintChecker(input);

        Assert.True(result.IsComplete, result.Message);
        Assert.Equal(42, result.Placements.Count);            // 36 theory + 6 lab sessions
        Assert.Empty(checker.ValidateAll(result.Placements));
        Assert.True(result.Elapsed < TimeSpan.FromSeconds(10), $"Took {result.Elapsed.TotalSeconds:0.00}s");
    }

    // ---------- helper ----------
    private static SchedulingInput TwoAssignmentsSameTeacher() =>
        Input(new[] { MakeTeacher(1, "T1") }, new[] { SecA, SecB }, new[] { Big, Small },
            new[] { Theory1 },
            new[] { new AssignmentInfo(1, 1, 1, 1, 1, 1), new AssignmentInfo(2, 1, 1, 2, 1, 1) });
}
