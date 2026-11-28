/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

namespace Pervaxis.Genesis.Entitlements;

/// <summary>
/// A module a product offers, such as "loans". Registered in code, so the code is the record of what exists.
/// </summary>
/// <param name="Key">Stable identifier, for example <c>loans</c>. Never reuse a key for a different module.</param>
/// <param name="DisplayName">Name shown in the admin screen.</param>
public sealed record EntitlementModule(string Key, string DisplayName);

/// <summary>
/// A feature inside a module, such as "loans.leads.view". A feature can be granted to roles only if its module is on.
/// </summary>
/// <param name="Key">Stable identifier, for example <c>loans.leads.view</c>.</param>
/// <param name="ModuleKey">The module this feature belongs to.</param>
/// <param name="DisplayName">Name shown in the admin screen.</param>
public sealed record EntitlementFeature(string Key, string ModuleKey, string DisplayName);

/// <summary>
/// The set of modules and features a product registers at startup. Read-only after startup.
/// </summary>
public sealed class EntitlementCatalog
{
    private readonly Dictionary<string, EntitlementModule> _modules;
    private readonly Dictionary<string, EntitlementFeature> _features;

    /// <summary>
    /// Initializes a new instance of the <see cref="EntitlementCatalog"/> class.
    /// </summary>
    /// <param name="modules">The registered modules.</param>
    /// <param name="features">The registered features.</param>
    /// <exception cref="InvalidOperationException">Thrown on duplicate keys or features that reference unknown modules.</exception>
    public EntitlementCatalog(IEnumerable<EntitlementModule> modules, IEnumerable<EntitlementFeature> features)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(features);

        _modules = new Dictionary<string, EntitlementModule>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            if (!_modules.TryAdd(module.Key, module))
            {
                throw new InvalidOperationException($"Duplicate module key '{module.Key}'.");
            }
        }

        _features = new Dictionary<string, EntitlementFeature>(StringComparer.Ordinal);
        foreach (var feature in features)
        {
            if (!_modules.ContainsKey(feature.ModuleKey))
            {
                throw new InvalidOperationException(
                    $"Feature '{feature.Key}' references unknown module '{feature.ModuleKey}'.");
            }

            if (!_features.TryAdd(feature.Key, feature))
            {
                throw new InvalidOperationException($"Duplicate feature key '{feature.Key}'.");
            }
        }
    }

    /// <summary>Gets every registered module.</summary>
    public IReadOnlyCollection<EntitlementModule> Modules => _modules.Values;

    /// <summary>Gets every registered feature.</summary>
    public IReadOnlyCollection<EntitlementFeature> Features => _features.Values;

    /// <summary>Returns true when the module key is registered.</summary>
    public bool HasModule(string moduleKey) => _modules.ContainsKey(moduleKey);

    /// <summary>
    /// Finds a feature by key.
    /// </summary>
    /// <param name="featureKey">The feature key.</param>
    /// <param name="feature">The feature, when found.</param>
    /// <returns>True when the feature is registered.</returns>
    public bool TryGetFeature(string featureKey, out EntitlementFeature feature) =>
        _features.TryGetValue(featureKey, out feature!);
}

/// <summary>
/// Fluent builder used by a product to declare its modules and features at startup.
/// </summary>
public sealed class EntitlementCatalogBuilder
{
    private readonly List<EntitlementModule> _modules = [];
    private readonly List<EntitlementFeature> _features = [];

    /// <summary>Declares a module.</summary>
    /// <param name="key">Stable module key.</param>
    /// <param name="displayName">Name shown to admins.</param>
    /// <returns>The builder, for chaining.</returns>
    public EntitlementCatalogBuilder AddModule(string key, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        _modules.Add(new EntitlementModule(key, displayName));
        return this;
    }

    /// <summary>Declares a feature inside a module.</summary>
    /// <param name="key">Stable feature key.</param>
    /// <param name="moduleKey">The owning module key.</param>
    /// <param name="displayName">Name shown to admins.</param>
    /// <returns>The builder, for chaining.</returns>
    public EntitlementCatalogBuilder AddFeature(string key, string moduleKey, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        _features.Add(new EntitlementFeature(key, moduleKey, displayName));
        return this;
    }

    /// <summary>Builds the immutable catalog.</summary>
    /// <returns>The catalog.</returns>
    public EntitlementCatalog Build() => new(_modules, _features);
}
