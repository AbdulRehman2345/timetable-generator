using System.ComponentModel.DataAnnotations;

namespace TimetableGenerator.Models;

public class Teacher
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [EmailAddress, StringLength(150)]
    public string? Email { get; set; }

    /// <summary>Hard rule: a teacher may not teach more than this many periods in a row (real-life break rule).</summary>
    [Range(1, 8, ErrorMessage = "Must be between 1 and 8.")]
    public int MaxConsecutivePeriods { get; set; } = 3;

    /// <summary>Link to the login account so a Teacher user sees only their own schedule.</summary>
    public string? ApplicationUserId { get; set; }
    public ApplicationUser? ApplicationUser { get; set; }

    public ICollection<TeacherUnavailability> Unavailable { get; set; } = new List<TeacherUnavailability>();
}

/// <summary>A slot (day + period) in which a teacher is NOT available (FR-03).</summary>
public class TeacherUnavailability
{
    public int Id { get; set; }
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }
    public WorkDay Day { get; set; }
    public int PeriodId { get; set; }
    public Period? Period { get; set; }
}

public class Course
{
    public int Id { get; set; }

    [Required, StringLength(20)]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Lab courses may only be placed in Lab rooms.</summary>
    public bool IsLab { get; set; }
}

public class Section
{
    public int Id { get; set; }

    [Required, StringLength(50)]
    public string Name { get; set; } = string.Empty;   // e.g. "BSE-5A"

    [Range(1, 500, ErrorMessage = "Student count must be between 1 and 500.")]
    public int StudentCount { get; set; }
}

public class Room
{
    public int Id { get; set; }

    [Required, StringLength(50)]
    public string Name { get; set; } = string.Empty;

    [Range(1, 500, ErrorMessage = "Capacity must be between 1 and 500.")]
    public int Capacity { get; set; }

    public RoomType RoomType { get; set; }
}

/// <summary>A day on which classes are held (FR-03). No rows = the default Monday to Friday.</summary>
public class WorkingDay
{
    public int Id { get; set; }
    public WorkDay Day { get; set; }

    public static readonly IReadOnlyList<WorkDay> Default =
        new[] { WorkDay.Monday, WorkDay.Tuesday, WorkDay.Wednesday, WorkDay.Thursday, WorkDay.Friday };
}

/// <summary>A teaching period of the day (fixed periods). IsBreak = scheduled break (nothing can be placed in it).</summary>
public class Period
{
    public int Id { get; set; }

    /// <summary>1, 2, 3 ... order within the day. Consecutive means Number and Number+1.</summary>
    [Range(1, 12)]
    public int Number { get; set; }

    [Required, StringLength(30)]
    public string Label { get; set; } = string.Empty;   // e.g. "08:30 - 09:30"

    public bool IsBreak { get; set; }
}
