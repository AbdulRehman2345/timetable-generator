using TimetableGenerator.Models;

namespace TimetableGenerator.Scheduling;

/// <summary>
/// The test dataset used by the validation page, the sample-data button and the tests:
/// 3 sections, 6 courses (2 with labs), 6 teachers, 5 rooms, 8 periods (period 5 is the break).
/// </summary>
public static class SampleDepartment
{
    public static SchedulingInput Create()
    {
        var periods = Enumerable.Range(1, 8).Select(n => new PeriodInfo(n, n == 5)).ToList();
        TeacherInfo T(int id, string name, int max, params (WorkDay Day, int Period)[] off) =>
            new(id, name, max, off.ToHashSet());

        var teachers = new List<TeacherInfo>
        {
            T(1, "Dr. Ayesha Khan", 2, (WorkDay.Monday, 1), (WorkDay.Monday, 2)),
            T(2, "Engr. Bilal Ahmed", 3),
            T(3, "Ms. Sana Riaz", 2, (WorkDay.Friday, 6), (WorkDay.Friday, 7), (WorkDay.Friday, 8)),
            T(4, "Mr. Hamza Ali", 3),
            T(5, "Engr. Nida Shah", 3),
            T(6, "Mr. Usman Tariq", 3, (WorkDay.Wednesday, 1))
        };
        var courses = new List<CourseInfo>
        {
            new(1, "SEN-311", "Software Construction", false),
            new(2, "SEN-321", "Software Design", false),
            new(3, "SEN-331", "Web Engineering", false),
            new(4, "SEN-341", "Human Computer Interaction", false),
            new(5, "SEN-311L", "Software Construction Lab", true),
            new(6, "SEN-331L", "Web Engineering Lab", true)
        };
        var sections = new List<SectionInfo> { new(1, "BSE-5A", 45), new(2, "BSE-5B", 40), new(3, "BSE-5C", 35) };
        var rooms = new List<RoomInfo>
        {
            new(1, "CR-1", 60, RoomType.Lecture), new(2, "CR-2", 50, RoomType.Lecture), new(3, "CR-3", 40, RoomType.Lecture),
            new(4, "Lab-1", 50, RoomType.Lab), new(5, "Lab-2", 45, RoomType.Lab)
        };

        var assignments = new List<AssignmentInfo>();
        int id = 1;
        foreach (var s in sections)
            foreach (var c in courses)
                assignments.Add(new AssignmentInfo(id++, c.Id, c.Id, s.Id, c.IsLab ? 1 : 3, c.IsLab ? 3 : 1));

        return new SchedulingInput
        {
            Periods = periods, Teachers = teachers, Courses = courses,
            Sections = sections, Rooms = rooms, Assignments = assignments
        };
    }
}
