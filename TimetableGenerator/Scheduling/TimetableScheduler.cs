using System.Diagnostics;
using TimetableGenerator.Models;

namespace TimetableGenerator.Scheduling;

/// <summary>
/// The AUTOMATIC TIMETABLE GENERATOR (FR-05, FR-06).
///
/// Algorithm: BACKTRACKING with CONSTRAINT CHECKING.
///  1. Every required weekly session becomes a "unit" (an assignment with 3 sessions = 3 units).
///  2. Units are sorted HARDEST FIRST: labs, longer sessions, fewer suitable rooms, fewer free teacher slots.
///  3. For each unit we list every (day, start period, room) that breaks NO hard rule given what is already
///     placed. Good choices come first (spread over the week, lighter days first, smaller sufficient room).
///  4. We place the unit and go to the next one. If a later unit has no valid choice, we BACK UP,
///     undo the previous placement and try its next choice.
///  5. Two search limits (steps and time) stop the search. If a limit is hit we say
///     "a complete schedule was not found within the limit" and NEVER claim that none exists.
///     Only when the search finished everything without hitting a limit do we say that no full timetable exists.
///  6. When no complete timetable is found we return the BEST PARTIAL timetable, fill what can still be
///     placed, and list every unallocated session with the main reason.
/// </summary>
public sealed class TimetableScheduler
{
    public SchedulingResult Generate(SchedulingInput input, SchedulingOptions? options = null)
    {
        options ??= new SchedulingOptions();
        var sw = Stopwatch.StartNew();
        var checker = new ConstraintChecker(input);

        var conflicts = new List<string>(InputAnalyzer.FindConflicts(input, checker));

        // Locked allocations (optional extension) are kept; they must themselves be valid.
        var locked = options.LockedPlacements.ToList();
        foreach (var violation in checker.ValidateAll(locked))
            conflicts.Add("Locked allocation problem: " + violation.Message);

        var units = BuildUnits(input, locked);
        var run = new Run(input, checker, options, units, locked, sw);

        bool complete = run.Search();

        // Safety net: a timetable is only "complete" if EVERY required session is really placed
        // (assignments with missing teacher/course/section data are skipped by the search).
        if (complete && checker.FindMissing(run.Solution).Count > 0)
        {
            var missing = checker.FindMissing(run.Solution)
                .Select(m => m with { Reason = "The assignment refers to a teacher, course or section that does not exist." }).ToList();
            return new SchedulingResult
            {
                Placements = Sort(run.Solution),
                Unallocated = missing,
                InputConflicts = conflicts,
                Outcome = SearchOutcome.NoSolutionExists,
                Steps = run.Steps,
                Elapsed = sw.Elapsed,
                Message = $"{missing.Count} required session(s) could not be placed because their assignment data is invalid."
            };
        }

        if (complete)
        {
            return new SchedulingResult
            {
                Placements = Sort(run.Solution),
                InputConflicts = conflicts,
                Outcome = SearchOutcome.Complete,
                Steps = run.Steps,
                Elapsed = sw.Elapsed,
                Message = $"Complete timetable generated: {run.Solution.Count} session(s) placed, all hard rules satisfied."
            };
        }

        // No complete timetable: take the best partial result and place whatever else still fits.
        var partial = new List<Placement>(run.BestPartial);
        var unallocated = new List<UnallocatedSession>();
        for (int i = run.BestDepth; i < units.Count; i++)
        {
            var next = run.Candidates(units[i], i, partial, useSymmetryRule: false).FirstOrDefault();
            if (next is not null) partial.Add(next);
            else unallocated.Add(new UnallocatedSession(units[i].A.Id, units[i].Number, run.Explain(units[i], partial)));
        }

        var outcome = run.LimitHit ? SearchOutcome.SearchLimitReached : SearchOutcome.NoSolutionExists;
        string message = run.LimitHit
            ? $"A complete schedule was not found within the search limit ({options.MaxSteps:N0} steps or {options.TimeLimit.TotalSeconds:0.#} seconds). " +
              $"This does not mean that no valid schedule exists. {unallocated.Count} session(s) are unallocated in the best result found."
            : $"The search finished and found no complete timetable that satisfies all hard rules. " +
              $"{unallocated.Count} session(s) could not be placed; see the list and the input conflicts.";

        return new SchedulingResult
        {
            Placements = Sort(partial),
            Unallocated = unallocated,
            InputConflicts = conflicts,
            Outcome = outcome,
            Steps = run.Steps,
            Elapsed = sw.Elapsed,
            Message = message
        };
    }

    // ------------------------------------------------------------------------------------------
    private sealed record Unit(AssignmentInfo A, int Number, int PreviousIndex);

    private static List<Unit> BuildUnits(SchedulingInput input, List<Placement> locked)
    {
        var courses = input.Courses.ToDictionary(c => c.Id);
        var teachers = input.Teachers.ToDictionary(t => t.Id);
        var sections = input.Sections.ToDictionary(s => s.Id);
        var nonBreakCount = input.Periods.Count(p => !p.IsBreak);

        var keyed = new List<(AssignmentInfo A, bool IsLab, int Rooms, int Free)>();
        foreach (var a in input.Assignments)
        {
            // Assignments with missing references are reported as input conflicts and skipped here.
            if (!courses.TryGetValue(a.CourseId, out var course)
                || !teachers.TryGetValue(a.TeacherId, out var teacher)
                || !sections.TryGetValue(a.SectionId, out var section)) continue;

            var needed = course.IsLab ? RoomType.Lab : RoomType.Lecture;
            int rooms = input.Rooms.Count(r => r.Type == needed && r.Capacity >= section.Size);
            int free = input.Days.Count * nonBreakCount - teacher.Unavailable.Count(u => input.Days.Contains(u.Day));
            keyed.Add((a, course.IsLab, rooms, free));
        }

        var ordered = keyed
            .OrderByDescending(k => k.IsLab)
            .ThenByDescending(k => k.A.PeriodsPerSession)
            .ThenBy(k => k.Rooms)
            .ThenBy(k => k.Free)
            .ThenBy(k => k.A.Id)
            .ToList();

        var units = new List<Unit>();
        foreach (var k in ordered)
        {
            int alreadyLocked = locked.Count(p => p.AssignmentId == k.A.Id);
            for (int s = alreadyLocked + 1; s <= k.A.SessionsPerWeek; s++)
            {
                // Units of the same assignment are interchangeable; remember the previous one so we can
                // place them in increasing slot order (avoids trying the same timetable in many orders).
                int prev = units.Count > 0 && units[^1].A.Id == k.A.Id ? units.Count - 1 : -1;
                units.Add(new Unit(k.A, s, prev));
            }
        }
        return units;
    }

    private static List<Placement> Sort(IEnumerable<Placement> placements) =>
        placements.OrderBy(p => p.Day).ThenBy(p => p.StartPeriod).ThenBy(p => p.RoomId).ToList();

    // ------------------------------------------------------------------------------------------
    private sealed class Run
    {
        private readonly SchedulingInput _input;
        private readonly ConstraintChecker _checker;
        private readonly SchedulingOptions _options;
        private readonly List<Unit> _units;
        private readonly Stopwatch _sw;
        private readonly Dictionary<int, AssignmentInfo> _assignById;
        private readonly Dictionary<int, List<RoomInfo>> _roomsFor = new();
        private readonly Dictionary<WorkDay, int> _dayIndex = new();
        private readonly List<Placement> _placed;
        private readonly Placement?[] _last;
        private int _bestDepth;
        private List<Placement> _best;

        public int Steps { get; private set; }
        public bool LimitHit { get; private set; }
        public List<Placement> Solution => _placed;
        public List<Placement> BestPartial => _best;
        public int BestDepth => _bestDepth;

        public Run(SchedulingInput input, ConstraintChecker checker, SchedulingOptions options,
                   List<Unit> units, List<Placement> locked, Stopwatch sw)
        {
            _input = input;
            _checker = checker;
            _options = options;
            _units = units;
            _sw = sw;
            _placed = new List<Placement>(locked);
            _best = new List<Placement>(locked);
            _last = new Placement?[units.Count];
            _assignById = input.Assignments.ToDictionary(a => a.Id);

            for (int i = 0; i < input.Days.Count; i++) _dayIndex[input.Days[i]] = i;

            var courses = input.Courses.ToDictionary(c => c.Id);
            var sections = input.Sections.ToDictionary(s => s.Id);
            foreach (var a in input.Assignments)
            {
                if (!courses.TryGetValue(a.CourseId, out var course) || !sections.TryGetValue(a.SectionId, out var section))
                {
                    _roomsFor[a.Id] = new List<RoomInfo>();
                    continue;
                }
                var needed = course.IsLab ? RoomType.Lab : RoomType.Lecture;
                _roomsFor[a.Id] = input.Rooms
                    .Where(r => r.Type == needed && r.Capacity >= section.Size)
                    .OrderBy(r => r.Capacity).ThenBy(r => r.Id)   // smallest sufficient room first
                    .ToList();
            }
        }

        public bool Search() => Dfs(0);

        private bool Dfs(int idx)
        {
            if (idx == _units.Count) return true;

            // Check the time limit when entering every unit too (a node with no choices would otherwise skip the check).
            if (_sw.Elapsed > _options.TimeLimit)
            {
                LimitHit = true;
                return false;
            }

            foreach (var candidate in Candidates(_units[idx], idx, _placed, useSymmetryRule: true))
            {
                Steps++;
                if (Steps > _options.MaxSteps || _sw.Elapsed > _options.TimeLimit)
                {
                    LimitHit = true;
                    return false;
                }

                _placed.Add(candidate);
                _last[idx] = candidate;

                if (idx + 1 > _bestDepth)
                {
                    _bestDepth = idx + 1;
                    _best = new List<Placement>(_placed);
                }

                if (Dfs(idx + 1)) return true;

                _placed.RemoveAt(_placed.Count - 1);   // BACKTRACK: undo and try the next choice
                _last[idx] = null;
                if (LimitHit) return false;
            }
            return false;
        }

        /// <summary>All allowed (day, start, room) choices for a unit, best choices first.</summary>
        public List<Placement> Candidates(Unit u, int idx, List<Placement> placed, bool useSymmetryRule)
        {
            var a = u.A;
            int days = _input.Days.Count;

            // Soft-preference statistics (best effort; hard rules are checked separately).
            var sameDay = new int[days];
            var sectionLoad = new int[days];
            var teacherLoad = new int[days];
            foreach (var e in placed)
            {
                if (!_assignById.TryGetValue(e.AssignmentId, out var ea) || !_dayIndex.TryGetValue(e.Day, out var di)) continue;
                if (ea.Id == a.Id) sameDay[di]++;
                if (ea.SectionId == a.SectionId) sectionLoad[di] += e.Duration;
                if (ea.TeacherId == a.TeacherId) teacherLoad[di] += e.Duration;
            }

            int prevKey = -1;
            if (useSymmetryRule && u.PreviousIndex >= 0 && _last[u.PreviousIndex] is { } prev)
                prevKey = _dayIndex[prev.Day] * 100 + prev.StartPeriod;

            var found = new List<(Placement P, int Score, int Day, int Cap)>();
            foreach (var day in _input.Days)
            {
                int di = _dayIndex[day];
                foreach (var period in _input.Periods)
                {
                    if (period.IsBreak) continue;
                    if (di * 100 + period.Number <= prevKey) continue;

                    foreach (var room in _roomsFor[a.Id])
                    {
                        var c = new Placement(a.Id, day, period.Number, a.PeriodsPerSession, room.Id);
                        if (_checker.CheckCandidate(c, placed).Count != 0) continue;
                        int score = sameDay[di] * 100 + sectionLoad[di] * 3 + teacherLoad[di];
                        found.Add((c, score, di, room.Capacity));
                    }
                }
            }

            return found
                .OrderBy(f => f.Score).ThenBy(f => f.Day).ThenBy(f => f.P.StartPeriod).ThenBy(f => f.Cap).ThenBy(f => f.P.RoomId)
                .Select(f => f.P)
                .ToList();
        }

        /// <summary>Plain-words reason why a session could not be placed.</summary>
        public string Explain(Unit u, List<Placement> placed)
        {
            var rooms = _roomsFor[u.A.Id];
            if (rooms.Count == 0)
                return "No room of the right type and size exists for this session.";

            var tally = new Dictionary<string, int>();
            foreach (var day in _input.Days)
                foreach (var period in _input.Periods)
                    foreach (var room in rooms)
                    {
                        var c = new Placement(u.A.Id, day, period.Number, u.A.PeriodsPerSession, room.Id);
                        foreach (var code in _checker.CheckCandidate(c, placed).Select(x => x.Code).Distinct())
                            tally[code] = tally.GetValueOrDefault(code) + 1;
                    }

            var top = tally.OrderByDescending(t => t.Value).Take(2).Select(t => Describe(t.Key)).ToList();
            return top.Count == 0
                ? "No free slot found."
                : "No free slot found. Main blocking reasons: " + string.Join("; ", top) + ".";
        }

        private static string Describe(string code) => code switch
        {
            "TEACHER_CLASH" => "the teacher is already teaching at those times",
            "SECTION_CLASH" => "the section already has classes at those times",
            "ROOM_CLASH" => "suitable rooms are already booked",
            "TEACHER_UNAVAILABLE" => "the teacher is not available",
            "BREAK" => "the session would overlap a scheduled break",
            "CONSECUTIVE_LIMIT" => "the teacher would exceed the limit of consecutive periods",
            "CAPACITY" => "room too small",
            "ROOM_TYPE" => "wrong room type",
            "DURATION_MISMATCH" => "session length does not match",
            "INVALID_PERIOD" => "the session would run past the last period",
            _ => code
        };
    }
}
