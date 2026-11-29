using Microsoft.EntityFrameworkCore;
using Pervaxis.Core.Abstractions.MultiTenancy;
using Pervaxis.Core.Data.EntityFrameworkCore;

namespace Pervaxis.Genesis.Entitlements.Tests;

/// <summary>
/// The grants must pass the platform's tenant isolation validator when a print's TenantDbContext saves them.
/// Before they were classified, every save failed with "is not classified".
/// </summary>
public class TenantIsolationValidationTests
{
    private sealed class NoTenantContext : ITenantContext
    {
        public TenantId TenantId => default;
        public string TenantName => string.Empty;
        public TenantStatus Status => default;
        public bool IsResolved => false;
    }

    private sealed class PrintContext(DbContextOptions options, ITenantContext tenant)
        : TenantDbContext(options, tenant)
    {
        protected override void OnTenantModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ConfigureGenesisEntitlements();
    }

    [Fact]
    public void Grants_PassTheTenantIsolationValidator_WhenSaved()
    {
        var options = new DbContextOptionsBuilder()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        using var db = new PrintContext(options, new NoTenantContext());

        db.Add(new TenantModuleGrant { TenantId = Guid.NewGuid(), ModuleKey = "loans", Enabled = true, UpdatedAt = DateTimeOffset.UtcNow });
        db.Add(new RoleFeatureGrant { TenantId = Guid.NewGuid(), RoleName = "Loan Officer", FeatureKey = "loans.leads.view", Enabled = true, UpdatedAt = DateTimeOffset.UtcNow });

        var saved = db.SaveChanges();

        Assert.Equal(2, saved);
    }
}
