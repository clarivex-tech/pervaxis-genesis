/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;
using Pervaxis.Genesis.Integrations.Frappe.Options;
using Pervaxis.Genesis.Integrations.Frappe.Providers;

namespace Pervaxis.Genesis.Integrations.Frappe.Extensions;

/// <summary>
/// Registration helpers for the Frappe connector.
/// </summary>
public static class FrappeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Frappe connector, reading <see cref="FrappeOptions"/> from configuration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration section that holds the Frappe options.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    public static IServiceCollection AddGenesisFrappe(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<FrappeOptions>(configuration);
        return RegisterClient(services);
    }

    /// <summary>
    /// Registers the Frappe connector, configuring <see cref="FrappeOptions"/> with a delegate.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureOptions">Sets the Frappe options.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configureOptions"/> is null.</exception>
    public static IServiceCollection AddGenesisFrappe(this IServiceCollection services, Action<FrappeOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        services.Configure(configureOptions);
        return RegisterClient(services);
    }

    private static IServiceCollection RegisterClient(IServiceCollection services)
    {
        services.AddOptions<FrappeOptions>()
            .Validate(options => options.Validate(), "Invalid Frappe connector options. Check BaseUrl and the credentials source.")
            .ValidateOnStart();
        services.TryAddSingleton<IFrappeSecretReader, SecretsManagerFrappeSecretReader>();
        services.TryAddSingleton<IFrappeCredentialProvider, FrappeCredentialProvider>();
        services.AddHttpClient<IFrappeClient, FrappeClient>()
            .AddHttpMessageHandler<FrappeAuthenticationHandler>();
        services.AddTransient<FrappeAuthenticationHandler>();
        services.AddHostedService<FrappeCredentialsStartupCheck>();
        return services;
    }
}
