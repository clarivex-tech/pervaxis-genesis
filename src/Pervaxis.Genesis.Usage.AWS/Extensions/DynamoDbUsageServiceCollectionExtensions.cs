// Copyright © Clarivex Technologies. All rights reserved.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;
using Pervaxis.Genesis.Usage.AWS.Providers;

namespace Pervaxis.Genesis.Usage.AWS.Extensions;

/// <summary>Registration helpers for the DynamoDB tenant usage ledger.</summary>
public static class DynamoDbUsageServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ITenantUsageLedger"/> backed by DynamoDB, reading <see cref="DynamoDbUsageOptions"/> from configuration.
    /// The host must also register <c>IAmazonDynamoDB</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration section that holds the usage options.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddGenesisDynamoDbUsage(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DynamoDbUsageOptions>()
            .Bind(configuration)
            .Validate(options => options.Validate(), "Invalid DynamoDB usage options. Check TableName, MaxAttempts and ReservationTimeToLive.")
            .ValidateOnStart();

        return RegisterLedger(services);
    }

    /// <summary>
    /// Registers <see cref="ITenantUsageLedger"/> backed by DynamoDB, configured with a delegate.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureOptions">Sets the usage options.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddGenesisDynamoDbUsage(this IServiceCollection services, Action<DynamoDbUsageOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        services.AddOptions<DynamoDbUsageOptions>()
            .Configure(configureOptions)
            .Validate(options => options.Validate(), "Invalid DynamoDB usage options. Check TableName, MaxAttempts and ReservationTimeToLive.")
            .ValidateOnStart();

        return RegisterLedger(services);
    }

    private static IServiceCollection RegisterLedger(IServiceCollection services)
    {
        // Scoped, because the tenant comes from the request's tenant context.
        services.TryAddScoped<ITenantUsageLedger, DynamoDbTenantUsageLedger>();
        services.TryAddSingleton<DynamoDbUsageHoldReclaimer>();
        return services;
    }
}
