using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> entity)
    {
        entity.ToTable("employees", LithographSchema.People);
        entity.HasKey(employee => employee.Id);
        entity.Property(employee => employee.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(employee => employee.FullName).HasColumnName("full_name").HasMaxLength(EmployeeText.MaxNameLength).IsRequired();
        entity.Property(employee => employee.Initials).HasColumnName("initials").HasMaxLength(2).IsRequired();
        entity.Property(employee => employee.AvatarColor).HasColumnName("avatar_color").HasMaxLength(20).IsRequired();
        entity.Property(employee => employee.IsActive).HasColumnName("is_active").IsRequired();
        entity.Property(employee => employee.UserId).HasColumnName("user_id");
        entity.Property(employee => employee.CreatedAt).HasColumnName("created_at").IsRequired();
        entity.Property(employee => employee.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(employee => employee.UserId).IsUnique().HasDatabaseName("employees_user_id_uq");
    }
}
