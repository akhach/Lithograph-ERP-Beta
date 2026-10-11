using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Domain.Modules.Probe;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Persistence;

public sealed class LithographDbContext(DbContextOptions<LithographDbContext> options, IOptions<PersistenceOptions> persistence)
    : DbContext(options)
{
    internal bool IncludeBoundaryProbe { get; } = persistence.Value.IncludeBoundaryProbe;

    public DbSet<UserAccount> Users => Set<UserAccount>();

    public DbSet<UserSession> Sessions => Set<UserSession>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<InstallationState> InstallationStates => Set<InstallationState>();

    public DbSet<AccessChange> AccessChanges => Set<AccessChange>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<PartnerCompany> PartnerCompanies => Set<PartnerCompany>();

    public DbSet<Contact> Contacts => Set<Contact>();

    public DbSet<OrderType> OrderTypes => Set<OrderType>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    public DbSet<TeamAssignment> TeamAssignments => Set<TeamAssignment>();

    public DbSet<ActivityEntry> Activity => Set<ActivityEntry>();

    public DbSet<FolderLink> FolderLinks => Set<FolderLink>();

    public DbSet<ImageAttachment> ImageAttachments => Set<ImageAttachment>();

    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();

    public DbSet<ChecklistAssignment> ChecklistAssignments => Set<ChecklistAssignment>();

    public DbSet<ReferenceCounter> ReferenceCounters => Set<ReferenceCounter>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LithographDbContext).Assembly);
        CrossModuleForeignKeys.Configure(modelBuilder);

        if (IncludeBoundaryProbe)
        {
            modelBuilder.Entity<BoundaryProbeRecord>(entity =>
            {
                entity.ToTable("boundary_records", "probe");
                entity.HasKey(record => record.Id);
                entity.Property(record => record.Id).ValueGeneratedNever();
            });
        }
    }
}
