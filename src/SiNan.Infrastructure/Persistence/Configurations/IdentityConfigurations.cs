using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SiNan.Domain.Identity;

namespace SiNan.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", SiNanDbContext.IdentitySchema);

        builder.HasKey(user => user.Id);
        builder.Ignore(user => user.DomainEvents);

        builder.Property(user => user.Username).HasMaxLength(64).IsRequired();
        builder.Property(user => user.DisplayName).HasMaxLength(128).IsRequired();
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.PasswordHash).HasMaxLength(512).IsRequired();

        builder.HasIndex(user => user.Username).IsUnique();
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", SiNanDbContext.IdentitySchema);

        builder.HasKey(role => role.Id);
        builder.Ignore(role => role.DomainEvents);

        builder.Property(role => role.Name).HasMaxLength(64).IsRequired();
        builder.Property(role => role.Description).HasMaxLength(256);

        builder.HasIndex(role => role.Name).IsUnique();

        builder.HasMany(role => role.Permissions)
            .WithOne()
            .HasForeignKey(permission => permission.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(role => role.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", SiNanDbContext.IdentitySchema);

        builder.HasKey(permission => new { permission.RoleId, permission.PermissionCode });
        builder.Property(permission => permission.PermissionCode).HasMaxLength(64).IsRequired();
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles", SiNanDbContext.IdentitySchema);

        builder.HasKey(userRole => new { userRole.UserId, userRole.RoleId });
        builder.HasIndex(userRole => userRole.RoleId);
    }
}

internal sealed class AccessKeyConfiguration : IEntityTypeConfiguration<AccessKey>
{
    public void Configure(EntityTypeBuilder<AccessKey> builder)
    {
        builder.ToTable("access_keys", SiNanDbContext.IdentitySchema);

        builder.HasKey(accessKey => accessKey.Id);

        builder.Property(accessKey => accessKey.Key).HasMaxLength(128).IsRequired();
        builder.Property(accessKey => accessKey.SecretHash).HasMaxLength(512).IsRequired();
        builder.Property(accessKey => accessKey.Description).HasMaxLength(256);

        builder.HasIndex(accessKey => accessKey.Key).IsUnique();
        builder.HasIndex(accessKey => accessKey.UserId);
    }
}
