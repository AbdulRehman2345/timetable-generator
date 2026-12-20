namespace TimetableGenerator.Scheduling;

/// <summary>
/// Looks for "known input conflicts" BEFORE searching (FR-06): demands that can never be met,
/// for example a section bigger than every room, or a teacher who needs more periods than they have free.
/// These are reported to the coordinator; the generator still tries to place everything else.
/// </summary>
public static class InputAnalyzer
{
    public static IReadOnlyList<string> FindConflicts(SchedulingInput input, ConstraintChecker checker)
    {
        var list = new List<string>();
        var teachers = input.Teachers.ToDictionary(t => t.Id);
        var sections = input.Sections.ToDictionary(s => s.Id);
        var courses = input.Courses.ToDictionary(c => c.Id);

        var nonBreak = input.Periods.Where(p => !p.IsBreak).Select(p => p.Number).OrderBy(n => n).ToList();
        int maxBlock = LongestRun(nonBreak);
        int slotsPerWeek = input.Days.Count * nonBreak.Count;

        foreach (var a in input.Assignments)
        {
            if (!teachers.TryGetValue(a.TeacherId, out var teacher)
                || !sections.TryGetValue(a.SectionId, out var section)
                || !courses.TryGetValue(a.CourseId, out var course))
            {
                list.Add($"Assignment {a.Id} refers to a teacher, course or section that does not exist.");
                continue;
            }

            var label = $"{course.Code} ({section.Name}, {teacher.Name})";
            bool specific = false;

            if (a.PeriodsPerSession > maxBlock)
            {
                list.Add($"{label}: needs {a.PeriodsPerSession} consecutive periods but the longest block between breaks is {maxBlock}.");
                specific = true;
            }
            if (a.PeriodsPerSession > teacher.MaxConsecutivePeriods)
            {
                list.Add($"{label}: needs {a.PeriodsPerSession} consecutive periods but {teacher.Name} may teach only {teacher.MaxConsecutivePeriods} in a row.");
                specific = true;
            }

            var needed = course.IsLab ? Models.RoomType.Lab : Models.RoomType.Lecture;
            if (!input.Rooms.Any(r => r.Type == needed && r.Capacity >= section.Size))
            {
                list.Add($"{label}: no {needed} room can hold {section.Size} students.");
                specific = true;
            }

            // Catch-all: is there ANY slot at all (ignoring other sessions)?
            if (!specific && !AnySlotExists(input, checker, a))
                list.Add($"{label}: no day, period and room combination satisfies the rules for this session (check teacher availability).");
        }

        // Workload checks: demand versus free slots.
        foreach (var t in input.Teachers)
        {
            int demand = input.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.SessionsPerWeek * a.PeriodsPerSession);
            int unavailable = t.Unavailable.Count(u => input.Days.Contains(u.Day) && nonBreak.Contains(u.Period));
            int free = slotsPerWeek - unavailable;
            if (demand > free)
                list.Add($"Teacher {t.Name} needs {demand} periods per week but has only {free} free periods.");
        }

        foreach (var s in input.Sections)
        {
            int demand = input.Assignments.Where(a => a.SectionId == s.Id).Sum(a => a.SessionsPerWeek * a.PeriodsPerSession);
            if (demand > slotsPerWeek)
                list.Add($"Section {s.Name} needs {demand} periods per week but the week has only {slotsPerWeek} teaching periods.");
        }

        int labDemand = input.Assignments
            .Where(a => courses.TryGetValue(a.CourseId, out var c) && c.IsLab)
            .Sum(a => a.SessionsPerWeek * a.PeriodsPerSession);
        int labRooms = input.Rooms.Count(r => r.Type == Models.RoomType.Lab);
        if (labDemand > labRooms * slotsPerWeek)
            list.Add($"Lab sessions need {labDemand} room-periods per week but the labs offer only {labRooms * slotsPerWeek}.");

        return list;
    }

    private static bool AnySlotExists(SchedulingInput input, ConstraintChecker checker, AssignmentInfo a)
    {
        foreach (var day in input.Days)
            foreach (var period in input.Periods)
                foreach (var room in input.Rooms)
                {
                    var c = new Placement(a.Id, day, period.Number, a.PeriodsPerSession, room.Id);
                    if (checker.CheckCandidate(c, Array.Empty<Placement>()).Count == 0) return true;
                }
        return false;
    }

    private static int LongestRun(List<int> sorted)
    {
        int best = 0, run = 0, prev = int.MinValue;
        foreach (var n in sorted)
        {
            run = n == prev + 1 ? run + 1 : 1;
            best = Math.Max(best, run);
            prev = n;
        }
        return best;
    }
}
