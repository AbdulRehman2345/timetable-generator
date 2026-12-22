namespace TimetableGenerator.Models;

public enum RoomType { Lecture = 0, Lab = 1 }

/// <summary>Working days. Monday..Friday (five working days, as in the project scope).</summary>
public enum WorkDay { Monday = 0, Tuesday = 1, Wednesday = 2, Thursday = 3, Friday = 4, Saturday = 5 }

/// <summary>Draft = editable (mutable). Published = frozen snapshot. Archived = older published version.</summary>
public enum TimetableStatus { Draft = 0, Published = 1, Archived = 2 }
