using CellarS.Backend.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CellarS.Backend.Data;

public sealed class SqlServerDbContext : AppDbContext
{
    public SqlServerDbContext(DbContextOptions<SqlServerDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // SQL Server does not allow the two cascading paths from Users through
        // Student and Educator/Class into StudentClass. Keep join cleanup explicit.
        modelBuilder.Entity<StudentClass>()
            .HasOne(sc => sc.Student)
            .WithMany(s => s.StudentClasses)
            .HasForeignKey(sc => sc.StudentId)
            .OnDelete(DeleteBehavior.NoAction);

        modelBuilder.Entity<StudentClass>()
            .HasOne(sc => sc.Class)
            .WithMany(c => c.StudentClasses)
            .HasForeignKey(sc => sc.ClassId)
            .OnDelete(DeleteBehavior.NoAction);

        modelBuilder.Entity<BookApprovalHistory>()
            .HasOne(h => h.Book)
            .WithMany(b => b.ApprovalHistory)
            .HasForeignKey(h => h.BookId)
            .OnDelete(DeleteBehavior.NoAction);

        modelBuilder.Entity<ClassBook>()
            .HasOne(cb => cb.Class)
            .WithMany(c => c.ClassBooks)
            .HasForeignKey(cb => cb.ClassId)
            .OnDelete(DeleteBehavior.NoAction);

        // SQL Server rejects multiple cascade paths, which occur in this model
        // through shared User/profile/book relationships. Retain EF's tracked
        // delete behavior while emitting NO ACTION constraints in the database.
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes()
                     .SelectMany(entity => entity.GetForeignKeys())
                     .Where(foreignKey => foreignKey.DeleteBehavior == DeleteBehavior.Cascade))
        {
            foreignKey.DeleteBehavior = DeleteBehavior.ClientCascade;
        }
    }
}

public sealed class SqlServerDbContextFactory : IDesignTimeDbContextFactory<SqlServerDbContext>
{
    public SqlServerDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=localhost;Database=CellarS;User ID=design-time;Password=design-time;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<SqlServerDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new SqlServerDbContext(options);
    }
}
