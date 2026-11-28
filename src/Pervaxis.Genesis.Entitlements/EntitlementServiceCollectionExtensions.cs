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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Pervaxis.Genesis.Entitlements;

/// <summary>
/// Registration helpers for the entitlements service.
/// </summary>
public static class EntitlementServiceCollectionExtensions
{
    /// <summary>
    /// Registers the entitlement catalog and the EF Core-backed <see cref="IEntitlementService"/>.
    /// The host must also map the tables with <see cref="EntitlementModelBuilderExtensions.ConfigureGenesisEntitlements"/>.
    /// </summary>
    /// <typeparam name="TContext">The host's DbContext type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configureCatalog">Declares the product's modules and features.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public static IServiceCollection AddGenesisEntitlements<TContext>(
        this IServiceCollection services,
        Action<EntitlementCatalogBuilder> configureCatalog)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureCatalog);

        var builder = new EntitlementCatalogBuilder();
        configureCatalog(builder);
        var catalog = builder.Build();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(catalog);
        services.AddScoped<IEntitlementService>(provider => new EfEntitlementService(
            provider.GetRequiredService<TContext>(),
            provider.GetRequiredService<EntitlementCatalog>(),
            provider.GetRequiredService<TimeProvider>()));

        return services;
    }
}
