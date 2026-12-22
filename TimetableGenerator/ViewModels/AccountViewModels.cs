using TimetableGenerator.Models;
using System.ComponentModel.DataAnnotations;

namespace TimetableGenerator.ViewModels;

public class LoginViewModel
{
    [Required(ErrorMessage = "Please enter your email."), EmailAddress]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }
}

public record StatItem(string Label, int Count, string Controller);

public class HomeViewModel
{
    public List<StatItem> Stats { get; set; } = new();
    public PublishedTimetable? CurrentVersion { get; set; }
}
