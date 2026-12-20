namespace TimetableGenerator.Scheduling;

/// <summary>
/// The RULE VALIDATOR. It checks every hard rule from the CEP (business rules section):
///  - no overlapping sessions for a teacher, a section or a room
///  - room capacity fits the section, room type fits the session (lab course -> lab room)
///  - lab / multi-period sessions occupy their required consecutive periods
///  - teacher availability and scheduled breaks are respected
///  - a teacher may not teach more than MaxConsecutivePeriods in a row (real-life break rule)
/// The same class is used by the generator AND by manual edits (FR-07), so both follow the same rules.
/// </summary>
public sealed class ConstraintChecker
{
    private readonly SchedulingInput _input;
    private readonly Dictionary<int, AssignmentInfo> _assignments;
    private readonly Dictionary<int, TeacherInfo> _teachers;
    private readonly Dictionary<int, RoomInfo> _rooms;
    private readonly Dictionary<int, SectionInfo> _sections;
    private readonly Dictionary<int, CourseInfo> _courses;
    private readonly Dictionary<int, PeriodInfo> _periods;

    public ConstraintChecker(SchedulingInput input)
    {
        _input = input;
        _assignments = input.Assignments.ToDictionary(a => a.Id);
        _teachers = input.Teachers.ToDictionary(t => t.Id);
        _rooms = input.Rooms.ToDictionary(r => r.Id);
        _sections = input.Sections.ToDictionary(s => s.Id);
        _courses = input.Courses.ToDictionary(c => c.Id);
        _periods = input.Periods.ToDictionary(p => p.Number);
    }

    /// <summary>
    /// Checks ONE candidate placement against the placements that already exist.
    /// Returns an empty list when the candidate is allowed. (For a manual move, pass the
    /// existing placements WITHOUT the one being moved.)
    /// </summary>
    public IReadOnlyList<Violation> CheckCandidate(Placement c, IReadOnlyList<Placement> existing)
    {
        var v = new List<Violation>();

        if (!_assignments.TryGetValue(c.AssignmentId, out var a))
        {
            v.Add(new Violation("UNKNOWN_ASSIGNMENT", $"Assignment {c.AssignmentId} does not exist."));
            return v;
        }
        if (!_teachers.TryGetValue(a.TeacherId, out var teacher)
            || !_sections.TryGetValue(a.SectionId, out var section)
            || !_courses.TryGetValue(a.CourseId, out var course))
        {
            v.Add(new Violation("UNKNOWN_REFERENCE", $"Assignment {a.Id} refers to a missing teacher, course or section."));
            return v;
        }

        var label = $"{course.Code} ({section.Name}, {teacher.Name})";

        // --- Day and duration -------------------------------------------------------------
        if (!_input.Days.Contains(c.Day))
            v.Add(new Violation("INVALID_DAY", $"{label}: {c.Day} is not a working day."));

        if (c.Duration != a.PeriodsPerSession)
            v.Add(new Violation("DURATION_MISMATCH",
                $"{label}: this session needs {a.PeriodsPerSession} consecutive period(s), but {c.Duration} were given."));

        // --- Periods must exist and must not be a scheduled break ------------------------------
        for (int p = c.StartPeriod; p <= c.EndPeriod; p++)
        {
            if (!_periods.TryGetValue(p, out var info))
            {
                v.Add(new Violation("INVALID_PERIOD", $"{label}: period {p} does not exist."));
                break;
            }
            if (info.IsBreak)
            {
                v.Add(new Violation("BREAK", $"{label}: period {p} is a scheduled break."));
                break;
            }
        }

        // --- Room capacity and room type ------------------------------------------------------
        if (!_rooms.TryGetValue(c.RoomId, out var room))
        {
            v.Add(new Violation("UNKNOWN_ROOM", $"{label}: room {c.RoomId} does not exist."));
        }
        else
        {
            if (room.Capacity < section.Size)
                v.Add(new Violation("CAPACITY",
                    $"{label}: room {room.Name} holds {room.Capacity} but the section has {section.Size} students."));

            var needed = course.IsLab ? Models.RoomType.Lab : Models.RoomType.Lecture;
            if (room.Type != needed)
                v.Add(new Violation("ROOM_TYPE",
                    $"{label}: needs a {needed} room but {room.Name} is a {room.Type} room."));
        }

        // --- Teacher availability -------------------------------------------------------------
        for (int p = c.StartPeriod; p <= c.EndPeriod; p++)
        {
            if (teacher.Unavailable.Contains((c.Day, p)))
            {
                v.Add(new Violation("TEACHER_UNAVAILABLE",
                    $"{label}: {teacher.Name} is not available on {c.Day} period {p}."));
                break;
            }
        }

        // --- Overlaps with already placed sessions ----------------------------------------------
        foreach (var e in existing)
        {
            if (e.Day != c.Day || !Overlaps(e, c)) continue;
            if (!_assignments.TryGetValue(e.AssignmentId, out var ea)) continue;

            if (ea.TeacherId == a.TeacherId)
                v.Add(new Violation("TEACHER_CLASH", $"{label}: {teacher.Name} already teaches at that time ({c.Day} periods {c.StartPeriod}-{c.EndPeriod})."));
            if (ea.SectionId == a.SectionId)
                v.Add(new Violation("SECTION_CLASH", $"{label}: section {section.Name} already has a class at that time ({c.Day} periods {c.StartPeriod}-{c.EndPeriod})."));
            if (e.RoomId == c.RoomId)
                v.Add(new Violation("ROOM_CLASH", $"{label}: room {room?.Name ?? c.RoomId.ToString()} is already booked at that time ({c.Day} periods {c.StartPeriod}-{c.EndPeriod})."));
        }

        // --- Teacher break rule: no more than MaxConsecutivePeriods in a row -------------------------
        var occupied = new HashSet<int>();
        for (int p = c.StartPeriod; p <= c.EndPeriod; p++) occupied.Add(p);
        foreach (var e in existing)
        {
            if (e.Day != c.Day) continue;
            if (!_assignments.TryGetValue(e.AssignmentId, out var ea) || ea.TeacherId != a.TeacherId) continue;
            for (int p = e.StartPeriod; p <= e.EndPeriod; p++) occupied.Add(p);
        }
        int longest = 0;
        for (int p = c.StartPeriod; p <= c.EndPeriod; p++)
        {
            int left = p, right = p;
            while (occupied.Contains(left - 1)) left--;
            while (occupied.Contains(right + 1)) right++;
            longest = Math.Max(longest, right - left + 1);
        }
        if (longest > teacher.MaxConsecutivePeriods)
            v.Add(new Violation("CONSECUTIVE_LIMIT",
                $"{label}: {teacher.Name} would teach {longest} periods in a row on {c.Day} (limit is {teacher.MaxConsecutivePeriods})."));

        return v;
    }

    /// <summary>Checks a whole timetable. Each placement is checked against the ones before it, so every problem is reported once.</summary>
    public IReadOnlyList<Violation> ValidateAll(IReadOnlyList<Placement> all)
    {
        var result = new List<Violation>();
        for (int i = 0; i < all.Count; i++)
            result.AddRange(CheckCandidate(all[i], all.Take(i).ToList()));
        return result;
    }

    /// <summary>Required sessions that are missing from the given placements (a complete timetable has none).</summary>
    public IReadOnlyList<UnallocatedSession> FindMissing(IReadOnlyList<Placement> all)
    {
        var missing = new List<UnallocatedSession>();
        foreach (var a in _input.Assignments)
        {
            int placed = all.Count(p => p.AssignmentId == a.Id);
            for (int s = placed + 1; s <= a.SessionsPerWeek; s++)
                missing.Add(new UnallocatedSession(a.Id, s, $"Session {s} of {a.SessionsPerWeek} is not placed."));
        }
        return missing;
    }

    private static bool Overlaps(Placement x, Placement y) =>
        x.StartPeriod <= y.EndPeriod && y.StartPeriod <= x.EndPeriod;
}
