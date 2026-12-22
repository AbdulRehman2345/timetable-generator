using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Models;

namespace TimetableGenerator.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<TeacherUnavailability> TeacherUnavailabilities => Set<TeacherUnavailability>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Period> Periods => Set<Period>();
    public DbSet<WorkingDay> WorkingDays => Set<WorkingDay>();
    public DbSet<CourseAssignment> CourseAssignments => Set<CourseAssignment>();
    public DbSet<Timetable> Timetables => Set<Timetable>();
    public DbSet<TimetableEntry> TimetableEntries => Set<TimetableEntry>();
    public DbSet<PublishedTimetable> PublishedTimetables => Set<PublishedTimetable>();
    public DbSet<PublishedEntry> PublishedEntries => Set<PublishedEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Safe default: deleting a teacher/course/room/section that is still in use is blocked
        // (keeps related data consistent). Only the two "parent -> entries" links cascade.
        foreach (var fk in builder.Model.GetEntityTypes()
                     .Where(t => t.ClrType.Namespace == "TimetableGenerator.Models" && t.ClrType != typeof(ApplicationUser))
                     .SelectMany(t => t.GetForeignKeys()))
        {
            fk.DeleteBehavior = DeleteBehavior.Restrict;
        }

        builder.Entity<TimetableEntry>().HasOne(e => e.Timetable).WithMany(t => t.Entries)
            .HasForeignKey(e => e.TimetableId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PublishedEntry>().HasOne(e => e.PublishedTimetable).WithMany(t => t.Entries)
            .HasForeignKey(e => e.PublishedTimetableId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TeacherUnavailability>().HasOne(u => u.Teacher).WithMany(t => t.Unavailable)
            .HasForeignKey(u => u.TeacherId).OnDelete(DeleteBehavior.Cascade);

        // Same teacher cannot be marked unavailable twice for the same slot.
        builder.Entity<TeacherUnavailability>().HasIndex(u => new { u.TeacherId, u.Day, u.PeriodId }).IsUnique();
        builder.Entity<Course>().HasIndex(c => c.Code).IsUnique();
        builder.Entity<Section>().HasIndex(s => s.Name).IsUnique();
        builder.Entity<Room>().HasIndex(r => r.Name).IsUnique();
        builder.Entity<Period>().HasIndex(p => p.Number).IsUnique();
        builder.Entity<WorkingDay>().HasIndex(d => d.Day).IsUnique();
        // One assignment per teacher+course+section.
        builder.Entity<CourseAssignment>().HasIndex(a => new { a.TeacherId, a.CourseId, a.SectionId }).IsUnique();
        builder.Entity<PublishedTimetable>().HasIndex(p => p.VersionNumber).IsUnique();
    }
}
