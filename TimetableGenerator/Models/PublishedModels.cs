using System.ComponentModel.DataAnnotations;

namespace TimetableGenerator.Models;

/// <summary>
/// IMMUTABLE snapshot created when a draft is published. All names are copied as text, so later
/// edits to teachers/rooms/courses never change history. Rows are inserted once and never updated.
/// Publishing a revision creates a NEW version; the older one is only marked IsCurrent = false.
/// </summary>
public class PublishedTimetable
{
    public int Id { get; set; }
    public int VersionNumber { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    public DateTime PublishedAtUtc { get; set; }

    [StringLength(100)]
    public string? PublishedBy { get; set; }

    /// <summary>Only one version is current; older versions stay in the database as history.</summary>
    public bool IsCurrent { get; set; }

    public ICollection<PublishedEntry> Entries { get; set; } = new List<PublishedEntry>();
}

public class PublishedEntry
{
    public int Id { get; set; }
    public int PublishedTimetableId { get; set; }
    public PublishedTimetable? PublishedTimetable { get; set; }

    // Copied values (not foreign keys) -> snapshot cannot change later.
    public int TeacherId { get; set; }
    public int SectionId { get; set; }
    public int RoomId { get; set; }

    [StringLength(100)] public string TeacherName { get; set; } = string.Empty;
    [StringLength(50)]  public string SectionName { get; set; } = string.Empty;
    [StringLength(50)]  public string RoomName { get; set; } = string.Empty;
    [StringLength(20)]  public string CourseCode { get; set; } = string.Empty;
    [StringLength(150)] public string CourseTitle { get; set; } = string.Empty;
    public bool IsLab { get; set; }

    public WorkDay Day { get; set; }
    public int StartPeriod { get; set; }
    public int Duration { get; set; }
}
