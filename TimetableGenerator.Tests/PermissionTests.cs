using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TimetableGenerator.Constants;
using TimetableGenerator.Controllers;
using TimetableGenerator.Hubs;
using Xunit;
namespace TimetableGenerator.Tests;

/// <summary>FR-01: permissions are enforced on the server. These tests fail if a page is left unprotected.</summary>
public class PermissionTests
{
    static readonly Type[] CoordinatorOnly =
    {
        typeof(TeachersController), typeof(CoursesController), typeof(SectionsController), typeof(RoomsController),
        typeof(PeriodsController), typeof(AssignmentsController), typeof(UsersController), typeof(TimetablesController),
        typeof(WorkingDaysController), typeof(ValidationController), typeof(DemoDataController)
    };

    static string? RolesOf(Type t) => t.GetCustomAttribute<AuthorizeAttribute>(inherit: true)?.Roles;

    static IEnumerable<MethodInfo> Actions(Type t) =>
        t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
         .Where(m => !m.IsSpecialName && m.DeclaringType!.Namespace == "TimetableGenerator.Controllers");

    static IEnumerable<Type> Controllers() =>
        typeof(HomeController).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(Controller).IsAssignableFrom(t));

    [Fact]
    public void ManagementPages_AllowOnlyTheCoordinator()
    {
        foreach (var c in CoordinatorOnly)
        {
            Assert.True(RolesOf(c) == Roles.Coordinator, c.Name + " must be coordinator-only");
            Assert.True(Actions(c).All(m => m.GetCustomAttribute<AllowAnonymousAttribute>() == null), c.Name + " must not open an action to everyone");
        }
    }

    [Fact]
    public void MyTimetable_IsForTeachersAndStudents() =>
        Assert.True(RolesOf(typeof(MyTimetableController)) == Roles.Teacher + "," + Roles.Student);

    [Fact]
    public void EveryOtherController_IsKnown()
    {
        var known = CoordinatorOnly.Append(typeof(MyTimetableController))
            .Append(typeof(HomeController)).Append(typeof(AccountController)).ToHashSet();
        Assert.True(Controllers().All(known.Contains), "A new controller was added without a permission test.");
    }

    [Fact]
    public void EveryFormPost_ChecksTheAntiForgeryToken()
    {
        foreach (var c in Controllers())
            foreach (var m in Actions(c).Where(m => m.GetCustomAttribute<HttpPostAttribute>() != null))
                Assert.True(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>() != null, $"{c.Name}.{m.Name}");
    }

    [Fact]
    public void NotificationSocket_RequiresSignIn() =>
        Assert.True(typeof(TimetableHub).GetCustomAttribute<AuthorizeAttribute>() != null);
}
