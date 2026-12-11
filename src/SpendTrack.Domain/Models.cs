namespace SpendTrack.Domain;

public enum TransactionType { Income, Expense }

public sealed class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public decimal? MonthlyLimit { get; set; }
    public List<Transaction> Transactions { get; set; } = [];
}

public sealed class Transaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public Guid? ImportBatchId { get; set; }
    public ImportBatch? ImportBatch { get; set; }
    public decimal Amount { get; set; }
    public TransactionType Type { get; set; }
    public DateOnly Date { get; set; }
    public required string Description { get; set; }
    public string? ExternalId { get; set; }
    public string? Source { get; set; }
}

public sealed class ImportBatch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string FileHash { get; set; }
    public required string Status { get; set; }
    public int ImportedCount { get; set; }
    public int DuplicateCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
