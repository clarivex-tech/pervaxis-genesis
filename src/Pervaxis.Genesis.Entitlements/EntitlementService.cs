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

namespace Pervaxis.Genesis.Entitlements;

/// <summary>
/// Checks and changes module and feature switches for tenants and roles.
/// Default is off: a feature is available only when its module is on for the tenant
/// and at least one of the user's roles is granted the feature.
/// </summary>
public interface IEntitlementService
{
    /// <summary>
    /// Returns true when the feature is available to a user with the given roles in the given tenant.
    /// Unknown feature keys return false.
    /// </summary>
    /// <param name="tenantId">The tenant identifier from the verified token.</param>
    /// <param name="roles">The user's role names from the verified token.</param>
    /// <param name="featureKey">The feature key from the catalog.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    Task<bool> IsEnabledAsync(Guid tenantId, IEnumerable<string> roles, string featureKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns a module on or off for a tenant. Platform admin operation.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="moduleKey">The module key. Must exist in the catalog.</param>
    /// <param name="enabled">The new state.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="ArgumentException">Thrown when the module is not in the catalog.</exception>
    Task SetModuleEnabledAsync(Guid tenantId, string moduleKey, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>
    /// Grants or revokes a feature for a role within a tenant. Tenant admin operation.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="roleName">The role name.</param>
    /// <param name="featureKey">The feature key. Must exist in the catalog.</param>
    /// <param name="enabled">The new state.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="ArgumentException">Thrown when the feature is not in the catalog.</exception>
    Task SetRoleFeatureAsync(Guid tenantId, string roleName, string featureKey, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads every recorded switch for a tenant.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    Task<TenantEntitlements> GetTenantEntitlementsAsync(Guid tenantId, CancellationToken cancellationToken = default);
}

/// <summary>
/// EF Core implementation. The host's DbContext must include the entitlement tables
/// (see <see cref="EntitlementModelBuilderExtensions.ConfigureGenesisEntitlements"/>).
/// </summary>
public sealed class EfEntitlementService : IEntitlementService
{
    private readonly DbContext _db;
    private readonly EntitlementCatalog _catalog;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="EfEntitlementService"/> class.
    /// </summary>
    /// <param name="db">The host's DbContext.</param>
    /// <param name="catalog">The modules and features the product registered.</param>
    /// <param name="clock">The time source used for change timestamps.</param>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public EfEntitlementService(DbContext db, EntitlementCatalog catalog, TimeProvider clock)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public async Task<bool> IsEnabledAsync(
        Guid tenantId,
        IEnumerable<string> roles,
        string featureKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roles);
        if (!_catalog.TryGetFeature(featureKey, out var feature))
        {
            return false;
        }

        var roleList = roles.Where(role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.Ordinal).ToArray();
        if (roleList.Length == 0)
        {
            return false;
        }

        var moduleOn = await _db.Set<TenantModuleGrant>()
            .AnyAsync(grant => grant.TenantId == tenantId && grant.ModuleKey == feature.ModuleKey && grant.Enabled, cancellationToken)
            .ConfigureAwait(false);
        if (!moduleOn)
        {
            return false;
        }

        return await _db.Set<RoleFeatureGrant>()
            .AnyAsync(grant => grant.TenantId == tenantId
                && grant.FeatureKey == featureKey
                && grant.Enabled
                && roleList.Contains(grant.RoleName), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetModuleEnabledAsync(Guid tenantId, string moduleKey, bool enabled, CancellationToken cancellationToken = default)
    {
        if (!_catalog.HasModule(moduleKey))
        {
            throw new ArgumentException($"Module '{moduleKey}' is not in the catalog.", nameof(moduleKey));
        }

        var set = _db.Set<TenantModuleGrant>();
        var grant = await set.FindAsync([tenantId, moduleKey], cancellationToken).ConfigureAwait(false);
        if (grant is null)
        {
            grant = new TenantModuleGrant { TenantId = tenantId, ModuleKey = moduleKey };
            set.Add(grant);
        }

        grant.Enabled = enabled;
        grant.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetRoleFeatureAsync(
        Guid tenantId,
        string roleName,
        string featureKey,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        if (!_catalog.TryGetFeature(featureKey, out _))
        {
            throw new ArgumentException($"Feature '{featureKey}' is not in the catalog.", nameof(featureKey));
        }

        var set = _db.Set<RoleFeatureGrant>();
        var grant = await set.FindAsync([tenantId, roleName, featureKey], cancellationToken).ConfigureAwait(false);
        if (grant is null)
        {
            grant = new RoleFeatureGrant { TenantId = tenantId, RoleName = roleName, FeatureKey = featureKey };
            set.Add(grant);
        }

        grant.Enabled = enabled;
        grant.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TenantEntitlements> GetTenantEntitlementsAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var modules = await _db.Set<TenantModuleGrant>()
            .AsNoTracking()
            .Where(grant => grant.TenantId == tenantId)
            .OrderBy(grant => grant.ModuleKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var roleFeatures = await _db.Set<RoleFeatureGrant>()
            .AsNoTracking()
            .Where(grant => grant.TenantId == tenantId)
            .OrderBy(grant => grant.RoleName).ThenBy(grant => grant.FeatureKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new TenantEntitlements(modules, roleFeatures);
    }
}

/// <summary>
/// Maps the entitlement tables. Call from the host's <c>OnModelCreating</c>.
/// </summary>
public static class EntitlementModelBuilderExtensions
{
    /// <summary>
    /// Adds the entitlement tables to the model.
    /// </summary>
    /// <param name="modelBuilder">The host model builder.</param>
    /// <returns>The model builder, for chaining.</returns>
    public static ModelBuilder ConfigureGenesisEntitlements(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<TenantModuleGrant>(entity =>
        {
            entity.ToTable("entitlement_tenant_modules");
            entity.HasKey(grant => new { grant.TenantId, grant.ModuleKey });
            entity.Property(grant => grant.ModuleKey).HasMaxLength(100);
            entity.Property(grant => grant.Enabled).IsRequired();
            entity.Property(grant => grant.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<RoleFeatureGrant>(entity =>
        {
            entity.ToTable("entitlement_role_features");
            entity.HasKey(grant => new { grant.TenantId, grant.RoleName, grant.FeatureKey });
            entity.Property(grant => grant.RoleName).HasMaxLength(100);
            entity.Property(grant => grant.FeatureKey).HasMaxLength(150);
            entity.Property(grant => grant.Enabled).IsRequired();
            entity.Property(grant => grant.UpdatedAt).IsRequired();
        });

        return modelBuilder;
    }
}
