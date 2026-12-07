using MediAssist.Domain.Entities;
using MediAssist.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MediAssist.Infrastructure.Persistence;

public sealed class MediAssistDbContext(DbContextOptions<MediAssistDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<SymptomSession> SymptomSessions => Set<SymptomSession>();
    public DbSet<SymptomEntry> SymptomEntries => Set<SymptomEntry>();
    public DbSet<SymptomAnalysis> SymptomAnalyses => Set<SymptomAnalysis>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.CreatedAt).IsRequired();
            entity.Property(user => user.UpdatedAt).IsRequired();
            entity.HasIndex(user => user.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex");
            entity.HasMany(user => user.Conversations).WithOne().HasForeignKey(conversation => conversation.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(user => user.SymptomSessions).WithOne().HasForeignKey(session => session.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(user => user.RefreshTokens).WithOne(token => token.User).HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Conversation>(entity =>
        {
            ConfigureTracked(entity);
            entity.Property(conversation => conversation.Title).HasMaxLength(200).IsRequired();
            entity.HasIndex(conversation => conversation.UserId);
        });

        builder.Entity<Message>(entity =>
        {
            ConfigureTracked(entity);
            entity.Property(message => message.Role).HasMaxLength(32).IsRequired();
            entity.Property(message => message.Text).HasMaxLength(10000).IsRequired();
            entity.Property(message => message.StructuredResponseJson).HasColumnType("text");
            entity.HasIndex(message => new { message.ConversationId, message.Sequence }).IsUnique();
            entity.HasOne(message => message.Conversation).WithMany(conversation => conversation.Messages)
                .HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SymptomSession>(entity =>
        {
            ConfigureTracked(entity);
            entity.HasIndex(session => session.UserId);
            entity.Property(session => session.Status).HasMaxLength(16).IsRequired();
            entity.ToTable(table => table.HasCheckConstraint("CK_SymptomSessions_Status", "\"Status\" IN ('Active', 'Completed', 'Archived')"));
            entity.HasMany(session => session.Entries).WithOne(entry => entry.SymptomSession)
                .HasForeignKey(entry => entry.SymptomSessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(session => session.Analyses).WithOne(analysis => analysis.SymptomSession)
                .HasForeignKey(analysis => analysis.SymptomSessionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SymptomAnalysis>(entity =>
        {
            ConfigureTracked(entity);
            entity.Property(analysis => analysis.ResponseJson).HasColumnType("text").IsRequired();
            entity.HasIndex(analysis => new { analysis.SymptomSessionId, analysis.CreatedAt });
        });

        builder.Entity<SymptomEntry>(entity =>
        {
            ConfigureTracked(entity);
            entity.Property(entry => entry.SymptomName).HasMaxLength(200).IsRequired();
            entity.Property(entry => entry.Description).HasMaxLength(2000).IsRequired();
            entity.Property(entry => entry.Severity).IsRequired();
            entity.Property(entry => entry.Onset).IsRequired();
            entity.Property(entry => entry.Duration).HasMaxLength(100).IsRequired();
            entity.HasIndex(entry => entry.SymptomSessionId);
            entity.ToTable(table => table.HasCheckConstraint("CK_SymptomEntries_Severity", "\"Severity\" >= 1 AND \"Severity\" <= 10"));
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.UserId, token.FamilyId });
            entity.Property(token => token.ExpiresAt).IsRequired();
            entity.Property(token => token.CreatedAt).IsRequired();
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        UpdateTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        UpdateTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void UpdateTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries().Where(entry => entry.Entity is TrackedEntity or ApplicationUser))
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property("CreatedAt").CurrentValue = now;
                entry.Property("UpdatedAt").CurrentValue = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property("UpdatedAt").CurrentValue = now;
            }
        }
    }

    private static void ConfigureTracked<TEntity>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity)
        where TEntity : TrackedEntity
    {
        entity.HasKey(item => item.Id);
        entity.Property(item => item.CreatedAt).IsRequired();
        entity.Property(item => item.UpdatedAt).IsRequired();
    }
}
