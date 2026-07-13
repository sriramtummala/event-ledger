using AccountService.Models;
using Microsoft.EntityFrameworkCore;

namespace AccountService.Data;

public class AccountDbContext(DbContextOptions<AccountDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountTransaction> Transactions => Set<AccountTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>().HasKey(a => a.AccountId);

        modelBuilder.Entity<AccountTransaction>()
            .HasIndex(t => t.EventId)
            .IsUnique();

        modelBuilder.Entity<AccountTransaction>()
            .HasIndex(t => t.AccountId);
    }
}
