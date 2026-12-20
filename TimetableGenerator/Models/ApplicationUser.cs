using Microsoft.AspNetCore.Identity;

namespace TimetableGenerator.Models;

/// <summary>Login account. Passwords are hashed by ASP.NET Core Identity (never stored as plain text).</summary>
public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Only for Student accounts: the section whose timetable the student may view.</summary>
    public int? SectionId { get; set; }
    public Section? Section { get; set; }
}
