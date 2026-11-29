/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Pervaxis.Core.Data.EntityFrameworkCore;

namespace Pervaxis.Genesis.Entitlements;

/// <summary>
/// Platform admin switch: whether a module is on for a tenant. A missing row means off.
/// Classified as shared so the tenant model validator accepts it. Tenant isolation is enforced in
/// <see cref="EfEntitlementService"/>, which filters every query and key lookup by tenant.
/// </summary>
[SharedEntity]
public sealed class TenantModuleGrant
{
    /// <summary>Gets or sets the tenant identifier.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the module key from the catalog.</summary>
    public string ModuleKey { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the module is on for the tenant.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets when the switch last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Tenant admin switch: whether a feature is granted to a role within a tenant. A missing row means not granted.
/// Classified as shared so the tenant model validator accepts it. Tenant isolation is enforced in
/// <see cref="EfEntitlementService"/>, which filters every query and key lookup by tenant.
/// </summary>
[SharedEntity]
public sealed class RoleFeatureGrant
{
    /// <summary>Gets or sets the tenant identifier.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the role name, matched exactly as it appears in the user's token.</summary>
    public string RoleName { get; set; } = string.Empty;

    /// <summary>Gets or sets the feature key from the catalog.</summary>
    public string FeatureKey { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the feature is granted to the role.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets when the switch last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// The grants recorded for one tenant, for display in the admin screen.
/// </summary>
/// <param name="Modules">Module switches recorded for the tenant.</param>
/// <param name="RoleFeatures">Role-feature switches recorded for the tenant.</param>
public sealed record TenantEntitlements(
    IReadOnlyList<TenantModuleGrant> Modules,
    IReadOnlyList<RoleFeatureGrant> RoleFeatures);
