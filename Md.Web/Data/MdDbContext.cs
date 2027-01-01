using Microsoft.EntityFrameworkCore;

namespace Md.Web.Data;

/// <summary>AmspecMDM, schema md. Legacy schemas (mdm, dbo, clc) are never mapped here.</summary>
public class MdDbContext : DbContext
{
    public MdDbContext(DbContextOptions<MdDbContext> options) : base(options) { }

    public DbSet<Location> Locations => Set<Location>();
    public DbSet<LocationSource> Sources => Set<LocationSource>();
    public DbSet<LocationDivision> Divisions => Set<LocationDivision>();
    public DbSet<LocationTeam> LocationTeams => Set<LocationTeam>();
    public DbSet<LocationAlias> Aliases => Set<LocationAlias>();
    public DbSet<CountryGeo> CountryGeos => Set<CountryGeo>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Region> Regions => Set<Region>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<GeoNode> GeoNodes => Set<GeoNode>();
    public DbSet<LegalEntity> LegalEntities => Set<LegalEntity>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<SourceSystem> SourceSystems => Set<SourceSystem>();
    public DbSet<Survivorship> Survivorship => Set<Survivorship>();
    public DbSet<DqRule> DqRules => Set<DqRule>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AppUserRole> UserRoles => Set<AppUserRole>();
    public DbSet<ChangeLog> ChangeLogs => Set<ChangeLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Location>(e =>
        {
            e.ToTable("inf_location", "md", t =>
            {
                // 001 script: system versioning, history in md.inf_location_history (HIDDEN period columns)
                t.IsTemporal(tt =>
                {
                    tt.HasPeriodStart("ValidFrom").HasColumnName("ValidFrom");
                    tt.HasPeriodEnd("ValidTo").HasColumnName("ValidTo");
                    tt.UseHistoryTable("inf_location_history", "md");
                });
                t.HasCheckConstraint("CK_md_loc_format", "[location_code] like 'LOC-[0-9][0-9][0-9][0-9][0-9]'");
            });
            e.HasAlternateKey(x => x.LocationCode);
            e.Property(x => x.LoadedUtc).ValueGeneratedOnAdd();
            e.Property(x => x.CountryIso3).IsFixedLength();
            e.Property(x => x.HomeCurrency).IsFixedLength();
        });
        b.Entity<LocationSource>(e =>
        {
            e.Property(x => x.LoadedUtc).ValueGeneratedOnAdd();
        });
        b.Entity<LocationDivision>().HasKey(x => new { x.LocationCode, x.DivisionCode, x.ValidFrom });
        b.Entity<LocationTeam>().HasKey(x => new { x.LocationCode, x.TeamCode, x.ValidFrom });
        b.Entity<CountryGeo>(e =>
        {
            e.HasKey(x => new { x.Iso3, x.ValidFrom });
            e.Property(x => x.Iso3).IsFixedLength();
        });
        b.Entity<Country>(e => { e.Property(x => x.Iso3).IsFixedLength(); e.Property(x => x.Iso2).IsFixedLength(); });
        b.Entity<Region>().Property(x => x.CountryIso3).IsFixedLength();
        b.Entity<LegalEntity>(e => { e.Property(x => x.CountryIso3).IsFixedLength(); e.Property(x => x.LedgerCurrency).IsFixedLength(); });
        b.Entity<LocationAlias>().Property(x => x.CreatedUtc).ValueGeneratedOnAdd();
        b.Entity<AppUser>(e =>
        {
            e.HasMany(x => x.Roles).WithOne().HasForeignKey(r => r.UserId);
            e.Property(x => x.CreatedUtc).ValueGeneratedOnAdd();
        });
        b.Entity<AppUserRole>(e =>
        {
            e.HasKey(x => new { x.UserId, x.RoleCode, x.Scope });
            e.Property(x => x.GrantedUtc).ValueGeneratedOnAdd();
        });
        b.Entity<ChangeLog>().Property(x => x.ChangedUtc).ValueGeneratedOnAdd();
    }

    /// <summary>Next LOC-nnnnn from md.seq_location_code (never typed by a user).</summary>
    public async Task<string> NextLocationCodeAsync()
    {
        var n = await Database.SqlQueryRaw<int>("SELECT NEXT VALUE FOR md.seq_location_code AS [Value]").ToListAsync();
        return $"LOC-{n[0]:00000}";
    }
}
