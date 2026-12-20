using System.ComponentModel.DataAnnotations;

namespace TimetableGenerator.Models;

/// <summary>
/// FR-04: Teacher + Course + Section, with how many sessions per week and how many
/// consecutive periods each session needs (lab sessions are usually 2 or 3).
/// </summary>
public class CourseAssignment
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    public int CourseId { get; set; }
    public Course? Course { get; set; }

    public int SectionId { get; set; }
    public Section? Section { get; set; }

    [Range(1, 6, ErrorMessage = "Sessions per week must be 1 to 6.")]
    public int SessionsPerWeek { get; set; } = 1;

    [Range(1, 4, ErrorMessage = "Duration must be 1 to 4 periods.")]
    public int PeriodsPerSession { get; set; } = 1;
}

/// <summary>EDITABLE draft timetable (mutable). Published ones are copied into PublishedTimetable (immutable).</summary>
public class Timetable
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    public TimetableStatus Status { get; set; } = TimetableStatus.Draft;

    /// <summary>False when some required sessions are still unallocated. Incomplete drafts cannot be published.</summary>
    public bool IsComplete { get; set; }

    /// <summary>Plain-text generation report: unallocated sessions, input conflicts, search-limit message.</summary>
    public string? Report { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TimetableEntry> Entries { get; set; } = new List<TimetableEntry>();
}

/// <summary>One placed session of a draft: which assignment, which day, start period, how long, which room.</summary>
public class TimetableEntry
{
    public int Id { get; set; }

    public int TimetableId { get; set; }
    public Timetable? Timetable { get; set; }

    public int CourseAssignmentId { get; set; }
    public CourseAssignment? CourseAssignment { get; set; }

    public WorkDay Day { get; set; }

    /// <summary>Period NUMBER (not Id) where the session starts.</summary>
    public int StartPeriod { get; set; }

    /// <summary>How many consecutive periods it occupies.</summary>
    public int Duration { get; set; } = 1;

    public int RoomId { get; set; }
    public Room? Room { get; set; }

    /// <summary>Optional extension: locked entries are kept when regenerating.</summary>
    public bool IsLocked { get; set; }
}
