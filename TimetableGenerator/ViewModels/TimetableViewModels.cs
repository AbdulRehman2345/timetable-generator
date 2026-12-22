using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;
using TimetableGenerator.Models;

namespace TimetableGenerator.ViewModels;

public sealed record PeriodRow(int Number, string Label, bool IsBreak);

/// <summary>One box in the weekly grid.</summary>
public sealed record GridItem(WorkDay Day, int Start, int Duration, string Title, string Line2, string Line3,
    int? EntryId, bool Locked, bool IsLab);

public sealed class GridVm
{
    public List<WorkDay> Days { get; init; } = WorkingDay.Default.ToList();
    public List<PeriodRow> Periods { get; init; } = new();
    public List<GridItem> Items { get; init; } = new();
    public bool Editable { get; init; }
    public string Filter { get; init; } = "";
}

public sealed record FilterOption(string Value, string Label, string Group);
public sealed record FilterBarVm(List<FilterOption> Filters, string Selected);
public sealed record MissingSession(int AssignmentId, string Label, string Reason);

public sealed class DraftVm
{
    public required Timetable Timetable { get; init; }
    public required GridVm Grid { get; init; }
    public List<FilterOption> Filters { get; init; } = new();
    public string Selected { get; init; } = "";
    public List<MissingSession> Missing { get; init; } = new();
}

public sealed class PublishedVm
{
    public required PublishedTimetable Timetable { get; init; }
    public required GridVm Grid { get; init; }
    public List<FilterOption> Filters { get; init; } = new();
    public string Selected { get; init; } = "";
}

public sealed record TimetablesIndexVm(List<Timetable> Drafts, List<PublishedTimetable> Published);

public sealed class PlacementFormVm
{
    public int TimetableId { get; set; }
    public int AssignmentId { get; set; }
    public string Label { get; set; } = "";
    public WorkDay Day { get; set; }
    public int StartPeriod { get; set; }
    public int RoomId { get; set; }
    public List<SelectListItem> Periods { get; set; } = new();
    public List<SelectListItem> Rooms { get; set; } = new();
    public List<SelectListItem> Days { get; set; } = new();
    public bool IsMove { get; set; }
}

public sealed record AvailabilityVm(Teacher Teacher, List<Period> Periods, HashSet<string> Blocked, List<WorkDay> Days);

public sealed class CreateUserVm
{
    [Required, StringLength(100)] public string FullName { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    [Required] public string Role { get; set; } = "";
    public int? TeacherId { get; set; }
    public int? SectionId { get; set; }
    public List<SelectListItem> Teachers { get; set; } = new();
    public List<SelectListItem> Sections { get; set; } = new();
}

public sealed record UserRow(string Email, string FullName, string Roles, string Link);

public sealed class MyTimetableVm
{
    public PublishedTimetable? Version { get; init; }
    public string Owner { get; init; } = "";
    public bool IsLinked { get; init; }
    public List<PublishedEntry> Entries { get; init; } = new();
    public required GridVm Grid { get; init; }
}
