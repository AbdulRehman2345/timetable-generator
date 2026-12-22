using TimetableGenerator.Scheduling;
using Xunit;
namespace TimetableGenerator.Tests;

/// <summary>The six required validation scenarios.</summary>
public class ScenarioTests
{
    private static void Check(ScenarioResult r) => Assert.True(r.Passed, r.Name + ": " + string.Join(" | ", r.Observed));

    [Fact] public void ValidTimetable() => Check(ValidationScenarios.ValidTimetable());
    [Fact] public void Clashes() => Check(ValidationScenarios.Clashes());
    [Fact] public void InsufficientCapacity() => Check(ValidationScenarios.Capacity());
    [Fact] public void UnavailableTeacher() => Check(ValidationScenarios.UnavailableTeacher());
    [Fact] public void ConsecutiveLabPeriods() => Check(ValidationScenarios.ConsecutiveLab());
    [Fact] public void UnallocatedSessions() => Check(ValidationScenarios.Unallocated());
}
