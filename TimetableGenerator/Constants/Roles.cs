namespace TimetableGenerator.Constants;

/// <summary>The three user roles (FR-01). Used in [Authorize(Roles = ...)] and in service checks.</summary>
public static class Roles
{
    public const string Coordinator = "Coordinator";
    public const string Teacher = "Teacher";
    public const string Student = "Student";
    public static readonly string[] All = { Coordinator, Teacher, Student };
}
