using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal sealed record SecondFactor(Guid UserId, byte[] ProtectedKey, string RecoveryDigest, long LastStep);
internal sealed record Passkey(Guid Id, Guid UserId, string Label, byte[] CredentialId, string Lookup,
    byte[] UserHandle, byte[] PublicKey, long Counter, DateTime CreatedAt);
internal sealed record FactorUse(Guid Id, Guid UserId, DateTime ExpiresAt);

internal static class FactorModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<SecondFactor>(table =>
        {
            table.ToTable("second_factor", t => t.HasCheckConstraint("ck_factor_step", "last_step >= 0"));
            table.HasKey(f => f.UserId).HasName("pk_second_factor");
            table.Property(f => f.UserId).HasColumnName("user_id").ValueGeneratedNever();
            table.Property(f => f.ProtectedKey).HasColumnName("protected_key");
            table.Property(f => f.RecoveryDigest).HasColumnName("recovery_digest").HasMaxLength(64);
            table.Property(f => f.LastStep).HasColumnName("last_step").IsConcurrencyToken();
            table.HasOne<UserAccount>().WithOne().HasForeignKey<SecondFactor>(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_factor_user");
        });
        builder.Entity<Passkey>(table =>
        {
            table.ToTable("passkey", t =>
            {
                t.HasCheckConstraint("ck_passkey_counter", "counter BETWEEN 0 AND 4294967295");
                t.HasCheckConstraint("ck_passkey_data", "octet_length(credential_id) BETWEEN 1 AND 1023 AND octet_length(user_handle) = 32 AND octet_length(public_key) > 0");
            });
            table.HasKey(p => p.Id).HasName("pk_passkey");
            table.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(p => p.UserId).HasColumnName("user_id");
            table.Property(p => p.Label).HasColumnName("label").HasMaxLength(80);
            table.Property(p => p.CredentialId).HasColumnName("credential_id");
            table.Property(p => p.Lookup).HasColumnName("lookup").HasMaxLength(64);
            table.Property(p => p.UserHandle).HasColumnName("user_handle");
            table.Property(p => p.PublicKey).HasColumnName("public_key");
            table.Property(p => p.Counter).HasColumnName("counter").IsConcurrencyToken();
            table.Property(p => p.CreatedAt).HasColumnName("created_at");
            table.HasIndex(p => p.Lookup).IsUnique().HasDatabaseName("uq_passkey_lookup");
            table.HasIndex(p => p.UserId).HasDatabaseName("ix_passkey_user");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_passkey_user");
        });
        builder.Entity<FactorUse>(table =>
        {
            table.ToTable("factor_use");
            table.HasKey(u => u.Id).HasName("pk_factor_use");
            table.Property(u => u.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(u => u.UserId).HasColumnName("user_id");
            table.Property(u => u.ExpiresAt).HasColumnName("expires_at");
            table.HasIndex(u => new { u.UserId, u.ExpiresAt }).HasDatabaseName("ix_factor_expiry");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(u => u.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_use_user");
        });
    }
}
