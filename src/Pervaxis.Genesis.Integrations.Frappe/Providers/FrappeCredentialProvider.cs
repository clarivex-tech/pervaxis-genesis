/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using System.Text.Json;
using Microsoft.Extensions.Options;
using Pervaxis.Genesis.Base.Exceptions;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;
using Pervaxis.Genesis.Integrations.Frappe.Options;

namespace Pervaxis.Genesis.Integrations.Frappe.Providers;

/// <summary>
/// Reads the Frappe credentials from Secrets Manager once and caches them for the life of the process.
/// The secret is a JSON object with <c>apiKey</c> and <c>apiSecret</c> fields, matched case-insensitively.
/// </summary>
public sealed class FrappeCredentialProvider : IFrappeCredentialProvider
{
    private readonly FrappeOptions _options;
    private readonly IFrappeSecretReader _secrets;
    private FrappeCredentials? _cached;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeCredentialProvider"/> class.
    /// </summary>
    /// <param name="options">The Frappe connector options.</param>
    /// <param name="secrets">Reads the secret when <see cref="FrappeOptions.SecretId"/> is set.</param>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public FrappeCredentialProvider(IOptions<FrappeOptions> options, IFrappeSecretReader secrets)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(secrets);

        _options = options.Value;
        _secrets = secrets;
    }

    /// <remarks>
    /// Two calls that arrive before the first read finishes may both read the secret. Both get the same value,
    /// so this is harmless and avoids holding a lock across the network call.
    /// </remarks>
    /// <inheritdoc />
    public async Task<FrappeCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default)
    {
        var cached = _cached;
        if (cached is not null)
        {
            return cached;
        }

        if (string.IsNullOrWhiteSpace(_options.SecretId))
        {
            return new FrappeCredentials(_options.ApiKey, _options.ApiSecret);
        }

        var loaded = Parse(await _secrets.ReadSecretStringAsync(_options.SecretId, cancellationToken).ConfigureAwait(false));
        _cached = loaded;
        return loaded;
    }

    /// <summary>
    /// Parses the secret JSON. Error messages name the fields, never their values.
    /// </summary>
    internal static FrappeCredentials Parse(string secretString)
    {
        const string Expected = "The Frappe secret must be a JSON object with non-empty apiKey and apiSecret fields.";

        try
        {
            using var document = JsonDocument.Parse(secretString);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new GenesisConfigurationException("Frappe", Expected);
            }

            var apiKey = ReadField(document.RootElement, "apiKey");
            var apiSecret = ReadField(document.RootElement, "apiSecret");
            if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
            {
                throw new GenesisConfigurationException("Frappe", Expected);
            }

            return new FrappeCredentials(apiKey, apiSecret);
        }
        catch (JsonException)
        {
            throw new GenesisConfigurationException("Frappe", Expected);
        }
    }

    private static string? ReadField(JsonElement root, string name)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }
}
