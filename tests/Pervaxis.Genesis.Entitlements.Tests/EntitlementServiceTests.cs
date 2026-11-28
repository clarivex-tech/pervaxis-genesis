/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Microsoft.EntityFrameworkCore;

namespace Pervaxis.Genesis.Entitlements.Tests;

public sealed class EntitlementServiceTests
{
    private static readonly Guid TenantA = Guid.Parse("a58cda7a-a424-4327-99b8-a9cc611972f7");
    private static readonly Guid TenantB = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private const string LeadsView = "loans.leads.view";

    private sealed class TestContext(DbContextOptions<TestContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ConfigureGenesisEntitlements();
    }

    private static EntitlementCatalog Catalog() => new EntitlementCatalogBuilder()
        .AddModule("loans", "Loans")
        .AddModule("reports", "Reports")
        .AddFeature(LeadsView, "loans", "View leads")
        .AddFeature("loans.leads.edit", "loans", "Edit leads")
        .AddFeature("reports.export", "reports", "Export reports")
        .Build();

    private static (EfEntitlementService Service, TestContext Db) Create()
    {
        var options = new DbContextOptionsBuilder<TestContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new TestContext(options);
        return (new EfEntitlementService(db, Catalog(), TimeProvider.System), db);
    }

    [Fact]
    public void Catalog_RejectsFeatureForUnknownModule()
    {
        Assert.Throws<InvalidOperationException>(() => new EntitlementCatalogBuilder()
            .AddFeature("x.y", "missing", "Bad")
            .Build());
    }

    [Fact]
    public void Catalog_RejectsDuplicateModuleKeys()
    {
        Assert.Throws<InvalidOperationException>(() => new EntitlementCatalogBuilder()
            .AddModule("loans", "Loans")
            .AddModule("loans", "Loans again")
            .Build());
    }

    [Fact]
    public async Task Feature_IsOffByDefault()
    {
        var (service, _) = Create();

        Assert.False(await service.IsEnabledAsync(TenantA, ["Loan Officer"], LeadsView));
    }

    [Fact]
    public async Task Feature_NeedsModuleOnAndRoleGranted()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);

        Assert.True(await service.IsEnabledAsync(TenantA, ["Loan Officer"], LeadsView));
        Assert.False(await service.IsEnabledAsync(TenantA, ["Auditor"], LeadsView));
    }

    [Fact]
    public async Task ModuleOff_BlocksAFeatureThatIsGrantedToTheRole()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);
        await service.SetModuleEnabledAsync(TenantA, "loans", false);

        Assert.False(await service.IsEnabledAsync(TenantA, ["Loan Officer"], LeadsView));
    }

    [Fact]
    public async Task RevokingRoleFeature_RemovesAccess()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, false);

        Assert.False(await service.IsEnabledAsync(TenantA, ["Loan Officer"], LeadsView));
    }

    [Fact]
    public async Task Grants_DoNotLeakAcrossTenants()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);

        Assert.False(await service.IsEnabledAsync(TenantB, ["Loan Officer"], LeadsView));
    }

    [Fact]
    public async Task UnknownFeature_AndEmptyRoles_ReturnFalse()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);

        Assert.False(await service.IsEnabledAsync(TenantA, ["Loan Officer"], "not.registered"));
        Assert.False(await service.IsEnabledAsync(TenantA, [], LeadsView));
    }

    [Fact]
    public async Task Setters_RejectKeysThatAreNotInTheCatalog()
    {
        var (service, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SetModuleEnabledAsync(TenantA, "unknown", true));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SetRoleFeatureAsync(TenantA, "Loan Officer", "unknown", true));
    }

    [Fact]
    public async Task GetTenantEntitlements_ReturnsOnlyThatTenantsSwitches()
    {
        var (service, _) = Create();
        await service.SetModuleEnabledAsync(TenantA, "loans", true);
        await service.SetModuleEnabledAsync(TenantB, "reports", true);
        await service.SetRoleFeatureAsync(TenantA, "Loan Officer", LeadsView, true);

        var entitlements = await service.GetTenantEntitlementsAsync(TenantA);

        Assert.Single(entitlements.Modules);
        Assert.Equal("loans", entitlements.Modules[0].ModuleKey);
        Assert.Single(entitlements.RoleFeatures);
        Assert.Equal(LeadsView, entitlements.RoleFeatures[0].FeatureKey);
    }
}
