using System;
using CellarS.Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();

    public DbSet<Reader> Readers => Set<Reader>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Educator> Educators => Set<Educator>();
    public DbSet<Publisher> Publishers => Set<Publisher>();
    public DbSet<Admin> Admins => Set<Admin>();

    public DbSet<Book> Books => Set<Book>();
    public DbSet<Class> Classes => Set<Class>();
    public DbSet<StudentClass> StudentClasses => Set<StudentClass>();
    public DbSet<ClassBook> ClassBooks => Set<ClassBook>();

    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<ReaderLibrary> ReaderLibraries => Set<ReaderLibrary>();
    public DbSet<DownloadEvent> DownloadEvents => Set<DownloadEvent>();

    public DbSet<ReadingProgress> ReadingProgressEntries => Set<ReadingProgress>();
    public DbSet<Recommendation> Recommendations => Set<Recommendation>();
    public DbSet<BookApprovalHistory> BookApprovalHistories => Set<BookApprovalHistory>();

    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>()
            .Property(user => user.Email)
            .HasMaxLength(320)
            .IsRequired();

        modelBuilder.Entity<User>()
            .HasIndex(user => user.Email)
            .IsUnique();

        modelBuilder.Entity<User>()
            .Property(user => user.FontPreference)
            .HasMaxLength(32)
            .HasDefaultValue(ReaderFonts.System)
            .IsRequired();

        modelBuilder.Entity<User>().Property(user => user.EmailVerified).HasDefaultValue(true);
        modelBuilder.Entity<User>().Property(user => user.EmailVerificationTokenHash).HasMaxLength(64);
        modelBuilder.Entity<User>().Property(user => user.PasswordResetTokenHash).HasMaxLength(64);
        modelBuilder.Entity<Book>().Property(book => book.RightsType).HasMaxLength(32);
        modelBuilder.Entity<Book>().Property(book => book.LicenseName).HasMaxLength(128);
        modelBuilder.Entity<Book>().Property(book => book.RightsEvidenceUrl).HasMaxLength(2048);
        modelBuilder.Entity<Book>().Property(book => book.RightsHolderName).HasMaxLength(200);

        // ---------- 1:1 Profile Entities (shared PK = UserId) ----------

        modelBuilder.Entity<Role>().HasData(
            new Role { RoleId = 1, Name = "Reader", Description = "Regular reader" },
            new Role { RoleId = 2, Name = "Student", Description = "Student user" },
            new Role { RoleId = 3, Name = "Educator", Description = "Teacher/Educator" },
            new Role { RoleId = 4, Name = "Publisher", Description = "Publisher account" },
            new Role { RoleId = 5, Name = "Admin", Description = "Administrator" }
        );

        modelBuilder.Entity<Reader>()
            .HasKey(r => r.UserId);

        modelBuilder.Entity<Reader>()
            .HasOne(r => r.User)
            .WithOne(u => u.ReaderProfile)
            .HasForeignKey<Reader>(r => r.UserId);

        modelBuilder.Entity<Student>()
            .HasKey(s => s.UserId);

        modelBuilder.Entity<Student>()
            .HasOne(s => s.User)
            .WithOne(u => u.StudentProfile)
            .HasForeignKey<Student>(s => s.UserId);

        modelBuilder.Entity<Educator>()
            .HasKey(e => e.UserId);

        modelBuilder.Entity<Educator>()
            .HasOne(e => e.User)
            .WithOne(u => u.EducatorProfile)
            .HasForeignKey<Educator>(e => e.UserId);

        modelBuilder.Entity<Publisher>()
            .HasKey(p => p.UserId);

        modelBuilder.Entity<Publisher>()
            .HasOne(p => p.User)
            .WithOne(u => u.PublisherProfile)
            .HasForeignKey<Publisher>(p => p.UserId);

        modelBuilder.Entity<Admin>()
            .HasKey(a => a.UserId);

        modelBuilder.Entity<Admin>()
            .HasOne(a => a.User)
            .WithOne(u => u.AdminProfile)
            .HasForeignKey<Admin>(a => a.UserId);

        // ---------- Many-to-many Student ↔ Class via StudentClass ----------

        modelBuilder.Entity<StudentClass>()
            .HasKey(sc => new { sc.StudentId, sc.ClassId });

        modelBuilder.Entity<StudentClass>()
            .HasOne(sc => sc.Student)
            .WithMany(s => s.StudentClasses)
            .HasForeignKey(sc => sc.StudentId);

        modelBuilder.Entity<StudentClass>()
            .HasOne(sc => sc.Class)
            .WithMany(c => c.StudentClasses)
            .HasForeignKey(sc => sc.ClassId);

        // ---------- Many-to-many Class ↔ Book via ClassBook ----------

        modelBuilder.Entity<ClassBook>()
            .HasKey(cb => new { cb.ClassId, cb.BookId });

        modelBuilder.Entity<ClassBook>()
            .HasOne(cb => cb.Class)
            .WithMany(c => c.ClassBooks)
            .HasForeignKey(cb => cb.ClassId);

        modelBuilder.Entity<ClassBook>()
            .HasOne(cb => cb.Book)
            .WithMany(b => b.ClassBooks)
            .HasForeignKey(cb => cb.BookId);

        modelBuilder.Entity<ClassBook>()
            .HasOne(cb => cb.AssignedBy)
            .WithMany(e => e.AssignedClassBooks)
            .HasForeignKey(cb => cb.AssignedById);

        // ---------- Reader ↔ Book via ReaderLibrary (personal library) ----------

        modelBuilder.Entity<ReaderLibrary>()
            .HasKey(rl => new { rl.ReaderId, rl.BookId });

        modelBuilder.Entity<ReaderLibrary>()
            .HasOne(rl => rl.Reader)
            .WithMany(r => r.ReaderLibraryEntries)
            .HasForeignKey(rl => rl.ReaderId);

        modelBuilder.Entity<ReaderLibrary>()
            .HasOne(rl => rl.Book)
            .WithMany(b => b.ReaderLibraryEntries)
            .HasForeignKey(rl => rl.BookId);

        // ---------- ReadingProgress (user & book composite key) ----------

        modelBuilder.Entity<ReadingProgress>()
            .HasKey(rp => new { rp.UserId, rp.BookId });

        modelBuilder.Entity<ReadingProgress>()
            .HasOne(rp => rp.User)
            .WithMany(u => u.ReadingProgressEntries)
            .HasForeignKey(rp => rp.UserId);

        modelBuilder.Entity<ReadingProgress>()
            .HasOne(rp => rp.Book)
            .WithMany(b => b.ReadingProgressEntries)
            .HasForeignKey(rp => rp.BookId);

        // ---------- BookApprovalHistory ----------

        modelBuilder.Entity<BookApprovalHistory>()
            .HasOne(bah => bah.Book)
            .WithMany(b => b.ApprovalHistory)
            .HasForeignKey(bah => bah.BookId);

        modelBuilder.Entity<BookApprovalHistory>()
            .HasOne(bah => bah.Admin)
            .WithMany(a => a.BookApprovalActions)
            .HasForeignKey(bah => bah.AdminId);

        // ---------- Book ↔ Publisher (1-to-many) ----------

        modelBuilder.Entity<Book>()
            .HasOne(b => b.Publisher)
            .WithMany(p => p.PublishedBooks)
            .HasForeignKey(b => b.PublisherId);

        // ---------- Book ↔ Admin (ApprovedBy is optional) ----------

        modelBuilder.Entity<Book>()
            .HasOne(b => b.ApprovedBy)
            .WithMany()                      // no navigation collection for this one
            .HasForeignKey(b => b.ApprovedById)
            .IsRequired(false);

        // ---------- Loan (Reader ↔ Book) – conventions handle this, optional explicit setup ----------

        modelBuilder.Entity<Loan>()
            .HasOne(l => l.Reader)
            .WithMany(r => r.Loans)
            .HasForeignKey(l => l.ReaderId);

        modelBuilder.Entity<Loan>()
            .HasOne(l => l.Book)
            .WithMany(b => b.Loans)
            .HasForeignKey(l => l.BookId);

        // ---------- DownloadEvent (Reader ↔ Book) ----------

        modelBuilder.Entity<DownloadEvent>()
            .HasOne(de => de.Reader)
            .WithMany(r => r.DownloadEvents)
            .HasForeignKey(de => de.ReaderId);

        modelBuilder.Entity<DownloadEvent>()
            .HasOne(de => de.Book)
            .WithMany(b => b.DownloadEvents)
            .HasForeignKey(de => de.BookId);

        // ---------- Recommendation (User ↔ Book) ----------

        modelBuilder.Entity<Recommendation>()
            .HasOne(r => r.User)
            .WithMany(u => u.Recommendations)
            .HasForeignKey(r => r.UserId);

        modelBuilder.Entity<Recommendation>()
            .HasOne(r => r.Book)
            .WithMany(b => b.Recommendations)
            .HasForeignKey(r => r.BookId);

        // ---------- RevokedToken ----------
        modelBuilder.Entity<RevokedToken>()
            .Property(rt => rt.Token)
            .HasMaxLength(850);

        modelBuilder.Entity<RevokedToken>()
            .HasIndex(rt => rt.Token)
            .IsUnique();
    }
}
