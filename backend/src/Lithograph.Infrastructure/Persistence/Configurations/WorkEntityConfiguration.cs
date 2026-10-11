using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lithograph.Infrastructure.Persistence.Configurations;

public sealed class OrderTypeConfiguration : IEntityTypeConfiguration<OrderType>
{
    public void Configure(EntityTypeBuilder<OrderType> entity)
    {
        entity.ToTable("order_types", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint("work_order_types_name_ck", "char_length(name) BETWEEN 1 AND 80");
            table.HasCheckConstraint("work_order_types_version_ck", "version > 0");
            table.HasCheckConstraint("work_order_types_calculator_ck", "calculator_template_id IS NULL");
        });
        entity.HasKey(type => type.Id);
        entity.Property(type => type.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(type => type.Name).HasColumnName("name").HasMaxLength(80).IsRequired();
        entity.Property(type => type.IsActive).HasColumnName("is_active");
        entity.Property(type => type.CalculatorTemplateId).HasColumnName("calculator_template_id");
        entity.Property(type => type.Version).HasColumnName("version").IsConcurrencyToken();
        entity.Property(type => type.CreatedAt).HasColumnName("created_at");
        entity.Property(type => type.UpdatedAt).HasColumnName("updated_at");
        entity.HasIndex(type => type.Name).HasDatabaseName("work_order_types_name_idx");
    }
}

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> entity)
    {
        entity.ToTable("projects", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint(
                "work_projects_customer_ck",
                "(customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL)");
            table.HasCheckConstraint("work_projects_title_ck", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("work_projects_description_ck", "description IS NULL OR char_length(description) BETWEEN 1 AND 4000");
            table.HasCheckConstraint("work_projects_cancel_ck", "cancelled_at IS NULL OR char_length(cancellation_reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint("work_projects_version_ck", "version > 0");
            table.HasCheckConstraint("work_projects_reference_ck", "reference_number ~ '^PRJ-[0-9]{4}-[0-9]{6}$'");
        });
        entity.HasKey(project => project.Id);
        entity.Property(project => project.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(project => project.ReferenceNumber).HasColumnName("reference_number").HasMaxLength(16).IsRequired();
        entity.Property(project => project.CustomerCompanyId).HasColumnName("customer_company_id");
        entity.Property(project => project.CustomerContactId).HasColumnName("customer_contact_id");
        entity.Property(project => project.RepresentativeContactId).HasColumnName("representative_contact_id");
        entity.Property(project => project.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        entity.Property(project => project.Description).HasColumnName("description").HasMaxLength(4000);
        entity.Property(project => project.Deadline).HasColumnName("deadline");
        entity.Property(project => project.IsUrgent).HasColumnName("is_urgent");
        entity.Property(project => project.WorkFinishedAt).HasColumnName("work_finished_at");
        entity.Property(project => project.CancelledAt).HasColumnName("cancelled_at");
        entity.Property(project => project.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(500);
        entity.Property(project => project.Version).HasColumnName("version").IsConcurrencyToken();
        entity.Property(project => project.CreatedAt).HasColumnName("created_at");
        entity.Property(project => project.UpdatedAt).HasColumnName("updated_at");
        entity.Property(project => project.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.HasIndex(project => project.ReferenceNumber).IsUnique().HasDatabaseName("work_projects_reference_uq");
    }
}

public sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> entity)
    {
        entity.ToTable("orders", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint(
                "work_orders_shape_ck",
                "(kind = 'standalone' AND project_id IS NULL AND ((customer_company_id IS NOT NULL AND customer_contact_id IS NULL) OR (customer_company_id IS NULL AND customer_contact_id IS NOT NULL))) OR (kind = 'project' AND project_id IS NOT NULL AND customer_company_id IS NULL AND customer_contact_id IS NULL)");
            table.HasCheckConstraint("work_orders_state_ck", "work_state IN ('needs_clarification', 'pricing', 'in_production', 'on_hold')");
            table.HasCheckConstraint("work_orders_quantity_ck", "quantity BETWEEN 1 AND 1000000");
            table.HasCheckConstraint("work_orders_title_ck", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("work_orders_description_ck", "description IS NULL OR char_length(description) BETWEEN 1 AND 4000");
            table.HasCheckConstraint("work_orders_cancel_ck", "cancelled_at IS NULL OR char_length(cancellation_reason) BETWEEN 1 AND 500");
            table.HasCheckConstraint("work_orders_version_ck", "version > 0");
            table.HasCheckConstraint("work_orders_reference_ck", "reference_number ~ '^ORD-[0-9]{4}-[0-9]{6}$'");
        });
        entity.HasKey(order => order.Id);
        entity.Property(order => order.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(order => order.ReferenceNumber).HasColumnName("reference_number").HasMaxLength(16).IsRequired();
        entity.Property(order => order.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
        entity.Property(order => order.ProjectId).HasColumnName("project_id");
        entity.Property(order => order.CustomerCompanyId).HasColumnName("customer_company_id");
        entity.Property(order => order.CustomerContactId).HasColumnName("customer_contact_id");
        entity.Property(order => order.RepresentativeContactId).HasColumnName("representative_contact_id");
        entity.Property(order => order.OrderTypeId).HasColumnName("order_type_id");
        entity.Property(order => order.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        entity.Property(order => order.Description).HasColumnName("description").HasMaxLength(4000);
        entity.Property(order => order.Quantity).HasColumnName("quantity");
        entity.Property(order => order.WorkState).HasColumnName("work_state").HasMaxLength(32).IsRequired();
        entity.Property(order => order.WorkFinishedAt).HasColumnName("work_finished_at");
        entity.Property(order => order.CancelledAt).HasColumnName("cancelled_at");
        entity.Property(order => order.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(500);
        entity.Property(order => order.Deadline).HasColumnName("deadline");
        entity.Property(order => order.IsUrgent).HasColumnName("is_urgent");
        entity.Property(order => order.Version).HasColumnName("version").IsConcurrencyToken();
        entity.Property(order => order.CreatedAt).HasColumnName("created_at");
        entity.Property(order => order.UpdatedAt).HasColumnName("updated_at");
        entity.Property(order => order.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.HasIndex(order => order.ReferenceNumber).IsUnique().HasDatabaseName("work_orders_reference_uq");
        entity.HasOne<Project>().WithMany().HasForeignKey(order => order.ProjectId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<OrderType>().WithMany().HasForeignKey(order => order.OrderTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TeamAssignmentConfiguration : IEntityTypeConfiguration<TeamAssignment>
{
    public void Configure(EntityTypeBuilder<TeamAssignment> entity)
    {
        entity.ToTable("team_assignments", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint(
                "work_team_target_ck",
                "(project_id IS NOT NULL AND order_id IS NULL) OR (project_id IS NULL AND order_id IS NOT NULL)");
            table.HasCheckConstraint("work_team_role_ck", "role IN ('owner', 'assignee', 'participant', 'observer')");
        });
        entity.HasKey(assignment => assignment.Id);
        entity.Property(assignment => assignment.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(assignment => assignment.ProjectId).HasColumnName("project_id");
        entity.Property(assignment => assignment.OrderId).HasColumnName("order_id");
        entity.Property(assignment => assignment.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
        entity.Property(assignment => assignment.EmployeeId).HasColumnName("employee_id");
        entity.HasIndex(assignment => new { assignment.ProjectId, assignment.Role, assignment.EmployeeId })
            .IsUnique()
            .HasFilter("project_id IS NOT NULL")
            .HasDatabaseName("work_team_project_member_uq");
        entity.HasIndex(assignment => new { assignment.OrderId, assignment.Role, assignment.EmployeeId })
            .IsUnique()
            .HasFilter("order_id IS NOT NULL")
            .HasDatabaseName("work_team_order_member_uq");
        entity.HasIndex(assignment => new { assignment.ProjectId, assignment.Role })
            .IsUnique()
            .HasFilter("project_id IS NOT NULL AND role IN ('owner', 'assignee')")
            .HasDatabaseName("work_team_project_singular_uq");
        entity.HasIndex(assignment => new { assignment.OrderId, assignment.Role })
            .IsUnique()
            .HasFilter("order_id IS NOT NULL AND role IN ('owner', 'assignee')")
            .HasDatabaseName("work_team_order_singular_uq");
        entity.HasOne<Project>().WithMany().HasForeignKey(assignment => assignment.ProjectId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<WorkOrder>().WithMany().HasForeignKey(assignment => assignment.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    public void Configure(EntityTypeBuilder<ActivityEntry> entity)
    {
        entity.ToTable("activity", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint(
                "work_activity_target_ck",
                "(project_id IS NOT NULL AND order_id IS NULL) OR (project_id IS NULL AND order_id IS NOT NULL)");
            table.HasCheckConstraint("work_activity_summary_ck", "char_length(summary) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "work_activity_action_ck",
                "action IN ('created', 'updated', 'finished', 'reopened', 'cancelled')");
        });
        entity.HasKey(entry => entry.Id);
        entity.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(entry => entry.ProjectId).HasColumnName("project_id");
        entity.Property(entry => entry.OrderId).HasColumnName("order_id");
        entity.Property(entry => entry.ActorUserId).HasColumnName("actor_user_id");
        entity.Property(entry => entry.Action).HasColumnName("action").HasMaxLength(20).IsRequired();
        entity.Property(entry => entry.Summary).HasColumnName("summary").HasMaxLength(500).IsRequired();
        entity.Property(entry => entry.At).HasColumnName("at");
        entity.HasIndex(entry => new { entry.ProjectId, entry.At, entry.Id }).HasDatabaseName("work_activity_project_idx");
        entity.HasIndex(entry => new { entry.OrderId, entry.At, entry.Id }).HasDatabaseName("work_activity_order_idx");
        entity.HasOne<Project>().WithMany().HasForeignKey(entry => entry.ProjectId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<WorkOrder>().WithMany().HasForeignKey(entry => entry.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class FolderLinkConfiguration : IEntityTypeConfiguration<FolderLink>
{
    public void Configure(EntityTypeBuilder<FolderLink> entity)
    {
        entity.ToTable("folder_links", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint("work_folder_links_label_ck", "char_length(label) BETWEEN 1 AND 80 AND label !~ '[[:cntrl:]]'");
            table.HasCheckConstraint("work_folder_links_path_ck", "char_length(folder_path) BETWEEN 1 AND 500 AND folder_path !~ '[[:cntrl:]]'");
            table.HasCheckConstraint(
                "work_folder_links_file_name_ck",
                "file_name IS NULL OR (char_length(file_name) BETWEEN 1 AND 200 AND file_name !~ '[[:cntrl:]]' AND strpos(file_name, chr(92)) = 0 AND strpos(file_name, '/') = 0)");
            table.HasCheckConstraint("work_folder_links_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint(
                "work_folder_links_owner_ck",
                "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");
        });
        entity.HasKey(link => link.Id);
        entity.Property(link => link.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(link => link.OrderId).HasColumnName("order_id");
        entity.Property(link => link.ProjectId).HasColumnName("project_id");
        entity.Property(link => link.Label).HasColumnName("label").HasMaxLength(FolderRules.LabelMax).IsRequired();
        entity.Property(link => link.FolderPath).HasColumnName("folder_path").HasMaxLength(FolderRules.PathMax).IsRequired();
        entity.Property(link => link.FileName).HasColumnName("file_name").HasMaxLength(FolderRules.FileNameMax);
        entity.Property(link => link.SortOrder).HasColumnName("sort_order");
        entity.HasIndex(link => new { link.OrderId, link.SortOrder }).HasDatabaseName("work_folder_links_order_idx");
        entity.HasIndex(link => new { link.ProjectId, link.SortOrder }).HasDatabaseName("work_folder_links_project_idx");
        entity.HasOne<WorkOrder>().WithMany().HasForeignKey(link => link.OrderId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Project>().WithMany().HasForeignKey(link => link.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ImageAttachmentConfiguration : IEntityTypeConfiguration<ImageAttachment>
{
    public void Configure(EntityTypeBuilder<ImageAttachment> entity)
    {
        entity.ToTable("image_attachments", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint(
                "work_image_attachments_owner_ck",
                "(order_id IS NOT NULL AND project_id IS NULL) OR (order_id IS NULL AND project_id IS NOT NULL)");
            table.HasCheckConstraint("work_image_attachments_sort_ck", "sort_order >= 0");
        });
        entity.HasKey(image => image.Id);
        entity.Property(image => image.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(image => image.OrderId).HasColumnName("order_id");
        entity.Property(image => image.ProjectId).HasColumnName("project_id");
        entity.Property(image => image.FileId).HasColumnName("file_id");
        entity.Property(image => image.SortOrder).HasColumnName("sort_order");
        entity.HasIndex(image => image.FileId).IsUnique().HasDatabaseName("work_image_attachments_file_uq");
        entity.HasIndex(image => new { image.OrderId, image.SortOrder }).HasDatabaseName("work_image_attachments_order_idx");
        entity.HasIndex(image => new { image.ProjectId, image.SortOrder }).HasDatabaseName("work_image_attachments_project_idx");
        entity.HasOne<WorkOrder>().WithMany().HasForeignKey(image => image.OrderId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Project>().WithMany().HasForeignKey(image => image.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ChecklistItemConfiguration : IEntityTypeConfiguration<ChecklistItem>
{
    public void Configure(EntityTypeBuilder<ChecklistItem> entity)
    {
        entity.ToTable("checklist_items", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint("work_checklist_items_text_ck", "char_length(text) BETWEEN 1 AND 200 AND text !~ '[[:cntrl:]]'");
            table.HasCheckConstraint("work_checklist_items_notes_ck", "notes IS NULL OR char_length(notes) BETWEEN 1 AND 2000");
            table.HasCheckConstraint(
                "work_checklist_items_path_ck",
                "folder_path IS NULL OR (char_length(folder_path) BETWEEN 1 AND 500 AND folder_path !~ '[[:cntrl:]]')");
            table.HasCheckConstraint(
                "work_checklist_items_file_name_ck",
                "file_name IS NULL OR (char_length(file_name) BETWEEN 1 AND 200 AND file_name !~ '[[:cntrl:]]' AND strpos(file_name, chr(92)) = 0 AND strpos(file_name, '/') = 0)");
            table.HasCheckConstraint("work_checklist_items_sort_ck", "sort_order >= 0");
            table.HasCheckConstraint("work_checklist_items_parent_ck", "parent_id IS NULL OR parent_id <> id");
        });
        entity.HasKey(item => item.Id);
        entity.Property(item => item.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(item => item.OrderId).HasColumnName("order_id");
        entity.Property(item => item.ParentId).HasColumnName("parent_id");
        entity.Property(item => item.SortOrder).HasColumnName("sort_order");
        entity.Property(item => item.Text).HasColumnName("text").HasMaxLength(ChecklistRules.TextMax).IsRequired();
        entity.Property(item => item.Completed).HasColumnName("completed");
        entity.Property(item => item.Notes).HasColumnName("notes").HasMaxLength(ChecklistRules.NotesMax);
        entity.Property(item => item.FolderPath).HasColumnName("folder_path").HasMaxLength(ChecklistRules.PathMax);
        entity.Property(item => item.FileName).HasColumnName("file_name").HasMaxLength(ChecklistRules.FileNameMax);
        entity.HasIndex(item => new { item.OrderId, item.ParentId, item.SortOrder }).HasDatabaseName("work_checklist_items_order_idx");
        entity.HasOne<WorkOrder>().WithMany().HasForeignKey(item => item.OrderId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<ChecklistItem>().WithMany().HasForeignKey(item => item.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ChecklistAssignmentConfiguration : IEntityTypeConfiguration<ChecklistAssignment>
{
    public void Configure(EntityTypeBuilder<ChecklistAssignment> entity)
    {
        entity.ToTable("checklist_assignments", LithographSchema.Work);
        entity.HasKey(assignment => assignment.Id);
        entity.Property(assignment => assignment.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(assignment => assignment.ChecklistItemId).HasColumnName("checklist_item_id");
        entity.Property(assignment => assignment.EmployeeId).HasColumnName("employee_id");
        entity.HasIndex(assignment => new { assignment.ChecklistItemId, assignment.EmployeeId }).IsUnique().HasDatabaseName("work_checklist_assignments_item_employee_uq");
        entity.HasOne<ChecklistItem>().WithMany().HasForeignKey(assignment => assignment.ChecklistItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReferenceCounterConfiguration : IEntityTypeConfiguration<ReferenceCounter>
{
    public void Configure(EntityTypeBuilder<ReferenceCounter> entity)
    {
        entity.ToTable("reference_counters", LithographSchema.Work, table =>
        {
            table.HasCheckConstraint("work_reference_kind_ck", "kind IN ('order', 'project')");
            table.HasCheckConstraint("work_reference_year_ck", "year BETWEEN 2000 AND 9999");
            table.HasCheckConstraint("work_reference_value_ck", "last_value > 0");
        });
        entity.HasKey(counter => new { counter.Kind, counter.Year });
        entity.Property(counter => counter.Kind).HasColumnName("kind").HasMaxLength(20);
        entity.Property(counter => counter.Year).HasColumnName("year");
        entity.Property(counter => counter.LastValue).HasColumnName("last_value");
    }
}
