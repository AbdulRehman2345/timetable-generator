using TimetableGenerator.Models;

namespace TimetableGenerator.Scheduling;

// ---------------------------------------------------------------------------------------------
// The scheduling engine works on these small IMMUTABLE records (they never change after creation).
// It knows nothing about the database or the web, so it is easy to unit test and to explain.
// A mapper (Step 4) converts the database entities into a SchedulingInput.
// ---------------------------------------------------------------------------------------------

public sealed record PeriodInfo(int Number, bool IsBreak);

public sealed record TeacherInfo(int Id, string Name, int MaxConsecutivePeriods,
    IReadOnlySet<(WorkDay Day, int Period)> Unavailable);

public sealed record RoomInfo(int Id, string Name, int Capacity, RoomType Type);

public sealed record SectionInfo(int Id, string Name, int Size);

public sealed record CourseInfo(int Id, string Code, string Title, bool IsLab);

/// <summary>Teacher + course + section, with weekly session count and periods per session (FR-04).</summary>
public sealed record AssignmentInfo(int Id, int TeacherId, int CourseId, int SectionId,
    int SessionsPerWeek, int PeriodsPerSession);

/// <summary>One placed session: which assignment, which day, start period number, length, room.</summary>
public sealed record Placement(int AssignmentId, WorkDay Day, int StartPeriod, int Duration, int RoomId)
{
    public int EndPeriod => StartPeriod + Duration - 1;
}

public sealed class SchedulingInput
{
    public IReadOnlyList<WorkDay> Days { get; init; } =
        new[] { WorkDay.Monday, WorkDay.Tuesday, WorkDay.Wednesday, WorkDay.Thursday, WorkDay.Friday };
    public IReadOnlyList<PeriodInfo> Periods { get; init; } = Array.Empty<PeriodInfo>();
    public IReadOnlyList<TeacherInfo> Teachers { get; init; } = Array.Empty<TeacherInfo>();
    public IReadOnlyList<RoomInfo> Rooms { get; init; } = Array.Empty<RoomInfo>();
    public IReadOnlyList<SectionInfo> Sections { get; init; } = Array.Empty<SectionInfo>();
    public IReadOnlyList<CourseInfo> Courses { get; init; } = Array.Empty<CourseInfo>();
    public IReadOnlyList<AssignmentInfo> Assignments { get; init; } = Array.Empty<AssignmentInfo>();
}

public sealed class SchedulingOptions
{
    /// <summary>Search limit 1: maximum number of placement attempts.</summary>
    public int MaxSteps { get; init; } = 500_000;

    /// <summary>Search limit 2: maximum running time.</summary>
    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Optional extension: allocations the coordinator locked. They are kept as they are.</summary>
    public IReadOnlyList<Placement> LockedPlacements { get; init; } = Array.Empty<Placement>();
}

/// <summary>A broken hard rule. Code is a short machine name (used in tests), Message is for the user.</summary>
public sealed record Violation(string Code, string Message);

public sealed record UnallocatedSession(int AssignmentId, int SessionNumber, string Reason);

public enum SearchOutcome
{
    /// <summary>All required sessions were placed and every hard rule is satisfied.</summary>
    Complete,

    /// <summary>The search finished completely (no limit hit) and found no full timetable.</summary>
    NoSolutionExists,

    /// <summary>The search stopped at its limit. We do NOT know if a full timetable exists.</summary>
    SearchLimitReached
}

public sealed class SchedulingResult
{
    public IReadOnlyList<Placement> Placements { get; init; } = Array.Empty<Placement>();
    public IReadOnlyList<UnallocatedSession> Unallocated { get; init; } = Array.Empty<UnallocatedSession>();
    public IReadOnlyList<string> InputConflicts { get; init; } = Array.Empty<string>();
    public SearchOutcome Outcome { get; init; }
    public int Steps { get; init; }
    public TimeSpan Elapsed { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool IsComplete => Outcome == SearchOutcome.Complete;
}
