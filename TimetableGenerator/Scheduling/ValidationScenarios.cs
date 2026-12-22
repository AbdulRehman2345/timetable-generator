using TimetableGenerator.Models;

namespace TimetableGenerator.Scheduling;

public sealed record ScenarioResult(string Name, string Expected, IReadOnlyList<string> Observed, bool Passed);

/// <summary>
/// The required validation scenarios (CEP section 9), run through the REAL generator and rule checker
/// on in-memory data. Nothing in the database is read or changed.
/// </summary>
public static class ValidationScenarios
{
    public static IReadOnlyList<ScenarioResult> RunAll() => new[]
    {
        ValidTimetable(), Clashes(), Capacity(), UnavailableTeacher(), ConsecutiveLab(), Unallocated()
    };

    public static ScenarioResult ValidTimetable()
    {
        var input = SampleDepartment.Create();
        var result = new TimetableScheduler().Generate(input);
        var checker = new ConstraintChecker(input);
        int broken = checker.ValidateAll(result.Placements).Count;
        int missing = checker.FindMissing(result.Placements).Count;

        return new("1. Valid timetable", "All sessions are placed and no rule is broken.",
            new[]
            {
                $"{result.Placements.Count} sessions placed, {missing} missing, {broken} rule violations.",
                $"Generated in {result.Elapsed.TotalSeconds:0.00} s (target: under 10 s)."
            },
            result.IsComplete && broken == 0 && missing == 0 && result.Elapsed.TotalSeconds < 10);
    }

    public static ScenarioResult Clashes()
    {
        var checker = new ConstraintChecker(Small(
            assignments: new[] { A(1, teacher: 1, section: 1), A(2, teacher: 1, section: 2), A(3, teacher: 2, section: 1), A(4, teacher: 2, section: 2) }));
        var first = new[] { At(1, period: 1, room: 1) };

        var teacher = checker.CheckCandidate(At(2, 1, room: 2), first);
        var section = checker.CheckCandidate(At(3, 1, room: 2), first);
        var room = checker.CheckCandidate(At(4, 1, room: 1), first);

        return new("2. Teacher, section and room clashes", "Each of the three double bookings is rejected.",
            Messages(teacher, section, room),
            Has(teacher, "TEACHER_CLASH") && Has(section, "SECTION_CLASH") && Has(room, "ROOM_CLASH"));
    }

    public static ScenarioResult Capacity()
    {
        var input = Small(assignments: new[] { A(1) }, rooms: new[] { new RoomInfo(1, "Small room", 20, RoomType.Lecture) });
        var manual = new ConstraintChecker(input).CheckCandidate(At(1, 1, 1), Array.Empty<Placement>());
        var generated = new TimetableScheduler().Generate(input);

        return new("3. Insufficient room capacity", "A 40-student section is never put in a 20-seat room.",
            Messages(manual).Append($"Generator: {generated.Placements.Count} placed, {generated.Unallocated.Count} unallocated.").ToList(),
            Has(manual, "CAPACITY") && generated.Placements.Count == 0 && generated.Unallocated.Count == 1);
    }

    public static ScenarioResult UnavailableTeacher()
    {
        var off = new HashSet<(WorkDay Day, int Period)> { (WorkDay.Monday, 1) };
        var input = Small(assignments: new[] { A(1, sessions: 3) },
            teachers: new[] { new TeacherInfo(1, "Teacher 1", 3, off) });
        var manual = new ConstraintChecker(input).CheckCandidate(At(1, 1, 1), Array.Empty<Placement>());
        var generated = new TimetableScheduler().Generate(input);
        bool avoided = generated.Placements.All(p => !(p.Day == WorkDay.Monday && p.StartPeriod == 1));

        return new("4. Unavailable teacher", "Nothing is placed when the teacher is not available.",
            Messages(manual).Append($"Generator placed {generated.Placements.Count} sessions, none in the blocked slot: {(avoided ? "yes" : "no")}.").ToList(),
            Has(manual, "TEACHER_UNAVAILABLE") && generated.IsComplete && avoided);
    }

    public static ScenarioResult ConsecutiveLab()
    {
        var input = Small(assignments: new[] { A(1, course: 2, duration: 3) });
        var generated = new TimetableScheduler().Generate(input);
        var acrossBreak = new ConstraintChecker(input).CheckCandidate(At(1, period: 4, room: 2, duration: 3), Array.Empty<Placement>());
        var lab = generated.Placements.FirstOrDefault();

        var observed = Messages(acrossBreak).ToList();
        if (lab is not null)
            observed.Add($"Generator placed the lab on {lab.Day}, periods {lab.StartPeriod}-{lab.EndPeriod}, in the lab room.");

        return new("5. Consecutive laboratory periods", "A 3-period lab is one block in a lab room and never crosses the break.",
            observed,
            Has(acrossBreak, "BREAK") && generated.IsComplete && lab is { Duration: 3, RoomId: 2 }
            && (lab.EndPeriod < 5 || lab.StartPeriod > 5));
    }

    public static ScenarioResult Unallocated()
    {
        // The teacher is free in only ONE slot of the week but has to give 3 sessions.
        var off = new HashSet<(WorkDay Day, int Period)>();
        foreach (var day in WorkingDay.Default)
            foreach (var p in Enumerable.Range(1, 8))
                if (!(day == WorkDay.Tuesday && p == 2)) off.Add((day, p));
        var input = Small(assignments: new[] { A(1, sessions: 3) },
            teachers: new[] { new TeacherInfo(1, "Teacher 1", 3, off) });
        var result = new TimetableScheduler().Generate(input);

        var observed = new List<string> { result.Message };
        observed.AddRange(result.InputConflicts);
        observed.AddRange(result.Unallocated.Select(u => $"Session {u.SessionNumber}: {u.Reason}"));

        return new("6. Sessions left unallocated", "1 session is placed and 2 are listed as unallocated.",
            observed, !result.IsComplete && result.Placements.Count == 1 && result.Unallocated.Count == 2);
    }

    // ---- small helpers that build the in-memory data ----------------------------------------------
    private static SchedulingInput Small(AssignmentInfo[] assignments, RoomInfo[]? rooms = null, TeacherInfo[]? teachers = null) => new()
    {
        Periods = Enumerable.Range(1, 8).Select(n => new PeriodInfo(n, n == 5)).ToList(),
        Teachers = teachers ?? new[] { new TeacherInfo(1, "Teacher 1", 3, new HashSet<(WorkDay, int)>()), new TeacherInfo(2, "Teacher 2", 3, new HashSet<(WorkDay, int)>()) },
        Rooms = rooms ?? new[] { new RoomInfo(1, "Room 1", 50, RoomType.Lecture), new RoomInfo(2, "Lab 1", 50, RoomType.Lab), new RoomInfo(3, "Room 2", 50, RoomType.Lecture) },
        Sections = new[] { new SectionInfo(1, "Section A", 40), new SectionInfo(2, "Section B", 40) },
        Courses = new[] { new CourseInfo(1, "TH-1", "Theory", false), new CourseInfo(2, "LB-1", "Lab", true) },
        Assignments = assignments
    };

    private static AssignmentInfo A(int id, int teacher = 1, int section = 1, int course = 1, int sessions = 1, int duration = 1) =>
        new(id, teacher, course, section, sessions, duration);

    // room 2 is the lab in the default room list, so "another lecture room" is room 3
    private static Placement At(int assignment, int period, int room, int duration = 1) =>
        new(assignment, WorkDay.Monday, period, duration, room == 2 && duration == 1 ? 3 : room);

    private static bool Has(IReadOnlyList<Violation> v, string code) => v.Any(x => x.Code == code);

    private static List<string> Messages(params IReadOnlyList<Violation>[] lists) =>
        lists.SelectMany(l => l).Select(v => v.Message).Distinct().ToList();
}
