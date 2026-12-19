using Lithograph.Domain.Modules.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> entity)
    {
        entity.ToTable("users", LithographSchema.Access);
        entity.HasKey(user => user.Id);
        entity.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(user => user.Username).HasColumnName("username").HasMaxLength(Usernames.MaxLength).IsRequired();
        entity.Property(user => user.NormalizedUsername).HasColumnName("normalized_username").HasMaxLength(Usernames.MaxLength).IsRequired();
        entity.Property(user => user.PasswordHash).HasColumnName("password_hash").IsRequired();
        entity.Property(user => user.IsActive).HasColumnName("is_active").IsRequired();
        entity.Property(user => user.LastLoginAt).HasColumnName("last_login_at");
        entity.Property(user => user.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(user => user.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(user => user.NormalizedUsername).IsUnique().HasDatabaseName("users_normalized_username_uq");
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> entity)
    {
        entity.ToTable("sessions", LithographSchema.Access);
        entity.HasKey(session => session.Id);
        entity.Property(session => session.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(session => session.UserId).HasColumnName("user_id");
        entity.Property(session => session.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        entity.Property(session => session.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(session => session.ExpiresAt).HasColumnName("expires_at").IsRequired();
        entity.Property(session => session.LastActivityAt).HasColumnName("last_activity_at").IsRequired();
        entity.Property(session => session.RevokedAt).HasColumnName("revoked_at");
        entity.HasIndex(session => session.TokenHash).IsUnique().HasDatabaseName("sessions_token_hash_uq");
        entity.HasIndex(session => session.UserId).HasDatabaseName("sessions_user_id_idx");
        entity.HasOne(session => session.User)
            .WithMany(user => user.Sessions)
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sessions_user_id_fkey");
    }
}

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> entity)
    {
        entity.ToTable("roles", LithographSchema.Access);
        entity.HasKey(role => role.Id);
        entity.Property(role => role.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(role => role.Name).HasColumnName("name").HasMaxLength(Usernames.MaxLength).IsRequired();
        entity.Property(role => role.NormalizedName).HasColumnName("normalized_name").HasMaxLength(Usernames.MaxLength).IsRequired();
        entity.Property(role => role.Description).HasColumnName("description");
        entity.Property(role => role.IsSystem).HasColumnName("is_system").IsRequired();
        entity.Property(role => role.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.HasIndex(role => role.NormalizedName).IsUnique().HasDatabaseName("roles_normalized_name_uq");
    }
}

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> entity)
    {
        entity.ToTable("permissions", LithographSchema.Access);
        entity.HasKey(permission => permission.Id);
        entity.Property(permission => permission.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(permission => permission.Code).HasColumnName("code").HasMaxLength(150).IsRequired();
        entity.Property(permission => permission.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        entity.Property(permission => permission.Description).HasColumnName("description");
        entity.Property(permission => permission.Module).HasColumnName("module").HasMaxLength(100).IsRequired();
        entity.Property(permission => permission.SensitivityClass).HasColumnName("sensitivity_class").HasMaxLength(50);
        entity.Property(permission => permission.Enforced).HasColumnName("enforced").IsRequired();
        entity.Property(permission => permission.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.HasIndex(permission => permission.Code).IsUnique().HasDatabaseName("permissions_code_uq");
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> entity)
    {
        entity.ToTable("user_roles", LithographSchema.Access);
        entity.HasKey(assignment => new { assignment.UserId, assignment.RoleId });
        entity.Property(assignment => assignment.UserId).HasColumnName("user_id");
        entity.Property(assignment => assignment.RoleId).HasColumnName("role_id");
        entity.Property(assignment => assignment.AssignedAt).HasColumnName("assigned_at").IsRequired();
        entity.HasIndex(assignment => assignment.RoleId).HasDatabaseName("user_roles_role_id_idx");
        entity.HasOne(assignment => assignment.User)
            .WithMany(user => user.RoleAssignments)
            .HasForeignKey(assignment => assignment.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("user_roles_user_id_fkey");
        entity.HasOne(assignment => assignment.Role)
            .WithMany(role => role.UserAssignments)
            .HasForeignKey(assignment => assignment.RoleId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("user_roles_role_id_fkey");
    }
}

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> entity)
    {
        entity.ToTable("role_permissions", LithographSchema.Access);
        entity.HasKey(assignment => new { assignment.RoleId, assignment.PermissionId });
        entity.Property(assignment => assignment.RoleId).HasColumnName("role_id");
        entity.Property(assignment => assignment.PermissionId).HasColumnName("permission_id");
        entity.Property(assignment => assignment.AssignedAt).HasColumnName("assigned_at").IsRequired();
        entity.HasIndex(assignment => assignment.PermissionId).HasDatabaseName("role_permissions_permission_id_idx");
        entity.HasOne(assignment => assignment.Role)
            .WithMany(role => role.PermissionAssignments)
            .HasForeignKey(assignment => assignment.RoleId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("role_permissions_role_id_fkey");
        entity.HasOne(assignment => assignment.Permission)
            .WithMany(permission => permission.RoleAssignments)
            .HasForeignKey(assignment => assignment.PermissionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("role_permissions_permission_id_fkey");
    }
}

public sealed class AccessChangeConfiguration : IEntityTypeConfiguration<AccessChange>
{
    public void Configure(EntityTypeBuilder<AccessChange> entity)
    {
        entity.ToTable("changes", LithographSchema.Access);
        entity.HasKey(change => change.Id);
        entity.Property(change => change.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(change => change.OccurredAt).HasColumnName("occurred_at").IsRequired();
        entity.Property(change => change.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(change => change.SubjectType).HasColumnName("subject_type").HasMaxLength(20).IsRequired();
        entity.Property(change => change.SubjectId).HasColumnName("subject_id").IsRequired();
        entity.Property(change => change.Action).HasColumnName("action").HasMaxLength(40).IsRequired();
        entity.Property(change => change.Summary).HasColumnName("summary").IsRequired();
        entity.HasIndex(change => new { change.SubjectId, change.OccurredAt }).HasDatabaseName("changes_subject_occurred_idx");
        entity.HasOne(change => change.Actor)
            .WithMany()
            .HasForeignKey(change => change.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("changes_actor_user_id_fkey");
    }
}

public sealed class InstallationStateConfiguration : IEntityTypeConfiguration<InstallationState>
{
    public void Configure(EntityTypeBuilder<InstallationState> entity)
    {
        entity.ToTable("installation_state", LithographSchema.Access, table =>
            table.HasCheckConstraint("installation_state_singleton", "id = 1"));
        entity.HasKey(state => state.Id);
        entity.Property(state => state.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(state => state.InitializedAt).HasColumnName("initialized_at");
        entity.Property(state => state.InitialLocalDirectorId).HasColumnName("initial_local_director_id");
        entity.Property(state => state.LocalFinanceEmployeeId).HasColumnName("local_finance_employee_id");
    }
}
