using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Cross-module foreign keys are configured here, without navigation properties.
/// People and Files may point at an Access user. Access does not point back.
/// The company profile may point at its logo file. A stored file's owner is not a foreign key:
/// one column can point at a future row in another module (architecture §3.2).
/// </summary>
public static class CrossModuleForeignKeys
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(employee => employee.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("employees_user_id_fkey");

        modelBuilder.Entity<StoredFile>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(file => file.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("stored_files_uploaded_by_user_id_fkey");

        modelBuilder.Entity<CompanyProfile>()
            .HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(profile => profile.LogoFileId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("company_profile_logo_file_id_fkey");

        modelBuilder.Entity<ImageAttachment>()
            .HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(image => image.FileId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("image_attachments_file_id_fkey");

        modelBuilder.Entity<IdempotencyRecord>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(record => record.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("idempotency_records_actor_user_id_fkey");

        // The customer is one of two foreign keys. A single id cannot reference both companies and contacts.
        modelBuilder.Entity<Project>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(project => project.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_customer_company_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(project => project.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_customer_contact_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(project => project.RepresentativeContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_representative_contact_id_fkey");
        modelBuilder.Entity<Project>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(project => project.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("projects_created_by_user_id_fkey");

        modelBuilder.Entity<WorkOrder>()
            .HasOne<PartnerCompany>()
            .WithMany()
            .HasForeignKey(order => order.CustomerCompanyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_customer_company_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(order => order.CustomerContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_customer_contact_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<Contact>()
            .WithMany()
            .HasForeignKey(order => order.RepresentativeContactId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_representative_contact_id_fkey");
        modelBuilder.Entity<WorkOrder>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(order => order.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("orders_created_by_user_id_fkey");

        modelBuilder.Entity<TeamAssignment>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(assignment => assignment.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("team_assignments_employee_id_fkey");

        modelBuilder.Entity<ChecklistAssignment>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(assignment => assignment.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("checklist_assignments_employee_id_fkey");

        modelBuilder.Entity<ActivityEntry>()
            .HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(entry => entry.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("activity_actor_user_id_fkey");
    }
}
