/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Microsoft.Extensions.DependencyInjection;
using Pervaxis.Genesis.Base.Exceptions;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;

namespace Pervaxis.Genesis.Integrations.Frappe.Providers;

/// <summary>
/// Reads the Frappe secret through <see cref="IAmazonSecretsManager"/>, which the host registers.
/// The client is resolved on first read, so deployments that use inline credentials never need it.
/// </summary>
public sealed class SecretsManagerFrappeSecretReader : IFrappeSecretReader
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretsManagerFrappeSecretReader"/> class.
    /// </summary>
    /// <param name="services">Resolves <see cref="IAmazonSecretsManager"/> when a secret is read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is null.</exception>
    public SecretsManagerFrappeSecretReader(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
    }

    /// <inheritdoc />
    public async Task<string> ReadSecretStringAsync(string secretId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretId);

        var client = _services.GetRequiredService<IAmazonSecretsManager>();
        var response = await client.GetSecretValueAsync(
            new GetSecretValueRequest { SecretId = secretId },
            cancellationToken).ConfigureAwait(false);

        return response.SecretString
            ?? throw new GenesisConfigurationException("Frappe", "The Frappe secret has no string value.");
    }
}
