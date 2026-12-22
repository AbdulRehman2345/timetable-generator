using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Constants;
using TimetableGenerator.Models;

namespace TimetableGenerator.Data;

/// <summary>Runs at startup: applies migrations, creates roles, a default coordinator and the daily periods.</summary>
public static class SeedData
{
    // CHANGE THIS PASSWORD before the demo if you like. Passwords are stored hashed by Identity.
    public const string CoordinatorEmail = "hod@uni.edu";
    public const string CoordinatorPassword = "Hod@12345";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        if (await userManager.FindByEmailAsync(CoordinatorEmail) is null)
        {
            var hod = new ApplicationUser
            {
                UserName = CoordinatorEmail,
                Email = CoordinatorEmail,
                EmailConfirmed = true,
                FullName = "Head of Department"
            };
            var result = await userManager.CreateAsync(hod, CoordinatorPassword);
            if (result.Succeeded) await userManager.AddToRoleAsync(hod, Roles.Coordinator);
        }

        // Fixed teaching periods. Period 5 is the scheduled lunch/prayer break (nothing is placed in it).
        if (!await db.Periods.AnyAsync())
        {
            db.Periods.AddRange(
                new Period { Number = 1, Label = "08:30 - 09:30" },
                new Period { Number = 2, Label = "09:30 - 10:30" },
                new Period { Number = 3, Label = "10:30 - 11:30" },
                new Period { Number = 4, Label = "11:30 - 12:30" },
                new Period { Number = 5, Label = "12:30 - 13:30 (Break)", IsBreak = true },
                new Period { Number = 6, Label = "13:30 - 14:30" },
                new Period { Number = 7, Label = "14:30 - 15:30" },
                new Period { Number = 8, Label = "15:30 - 16:30" });
            await db.SaveChangesAsync();
        }
    }
}
