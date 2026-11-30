/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

namespace Pervaxis.Genesis.Integrations.Frappe.Contracts;

/// <summary>
/// The integration user's Frappe API key and secret.
/// </summary>
/// <param name="ApiKey">The API key.</param>
/// <param name="ApiSecret">The API secret.</param>
public sealed record FrappeCredentials(string ApiKey, string ApiSecret);

/// <summary>
/// Supplies the Frappe credentials. Inline options are used as given. A Secrets Manager secret is read once and cached.
/// </summary>
public interface IFrappeCredentialProvider
{
    /// <summary>
    /// Returns the credentials, reading the secret on first use.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The credentials.</returns>
    /// <exception cref="Pervaxis.Genesis.Base.Exceptions.GenesisConfigurationException">Thrown when the secret is missing a field or is not valid JSON.</exception>
    Task<FrappeCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the raw string value of a secret. Kept separate from the AWS client so the parsing rules can be tested.
/// </summary>
public interface IFrappeSecretReader
{
    /// <summary>
    /// Returns the secret's string value.
    /// </summary>
    /// <param name="secretId">The secret ARN or name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The secret string.</returns>
    Task<string> ReadSecretStringAsync(string secretId, CancellationToken cancellationToken = default);
}
