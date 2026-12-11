using Microsoft.EntityFrameworkCore;
using SpendTrack.Domain;

namespace SpendTrack.Infrastructure;

public sealed class SpendTrackDb(DbContextOptions<SpendTrackDb> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Category>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.MonthlyLimit).HasPrecision(18, 2);
            e.ToTable(t => t.HasCheckConstraint("CK_Category_Limit", "\"MonthlyLimit\" IS NULL OR \"MonthlyLimit\" >= 0"));
        });
        model.Entity<Transaction>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Category).WithMany(x => x.Transactions).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Source, x.ExternalId }).IsUnique().HasFilter("\"ExternalId\" IS NOT NULL");
            e.HasIndex(x => x.Date);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.ExternalId).HasMaxLength(100);
            e.Property(x => x.Source).HasMaxLength(100);
            e.ToTable(t => t.HasCheckConstraint("CK_Transaction_Amount", "\"Amount\" > 0"));
        });
        model.Entity<ImportBatch>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.FileHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
        });
    }
}
