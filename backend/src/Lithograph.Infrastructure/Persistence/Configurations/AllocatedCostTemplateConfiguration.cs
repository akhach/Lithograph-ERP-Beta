using Lithograph.Domain.Modules.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class AllocatedCostTemplateConfiguration : IEntityTypeConfiguration<AllocatedCostTemplate>,
    IEntityTypeConfiguration<AllocatedCostVersion>, IEntityTypeConfiguration<AllocatedCostShare>
{
    public void Configure(EntityTypeBuilder<AllocatedCostTemplate> e)
    {
        e.ToTable("allocated_cost_templates", "reporting");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.Draft).HasColumnName("draft").HasColumnType("jsonb");
        e.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
        e.Property(x => x.PublishedVersion).HasColumnName("published_version");
    }

    public void Configure(EntityTypeBuilder<AllocatedCostVersion> e)
    {
        e.ToTable("allocated_cost_versions", "reporting", t => t.HasTrigger("immutable_version"));
        e.HasKey(x => new { x.TemplateId, x.Version });
        e.Property(x => x.TemplateId).HasColumnName("template_id");
        e.Property(x => x.Version).HasColumnName("version");
        e.Property(x => x.Definition).HasColumnName("definition").HasColumnType("jsonb");
        e.HasOne<AllocatedCostTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<AllocatedCostShare> e)
    {
        e.ToTable("allocated_cost_shares", "reporting");
        e.HasKey(x => new { x.TemplateId, x.UserId });
        e.Property(x => x.TemplateId).HasColumnName("template_id");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.HasOne<AllocatedCostTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
    }
}
