/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * NOTICE: All intellectual and technical concepts contained
 * herein are proprietary to Clarivex Technologies Private Limited
 * and may be covered by Indian and Foreign Patents,
 * patents in process, and are protected by trade secret or
 * copyright law. Dissemination of this information or reproduction
 * of this material is strictly forbidden unless prior written
 * permission is obtained from Clarivex Technologies Private Limited.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Pervaxis.Core.Abstractions.Genesis;
using Pervaxis.Genesis.Base.Options;

namespace Pervaxis.Genesis.Integrations.Frappe.Options;

/// <summary>
/// Configuration for the generic Frappe REST connector. Contains no product or business settings.
/// </summary>
public sealed class FrappeOptions : GenesisOptionsBase
{
    /// <summary>
    /// Base URL of the Frappe site, for example <c>https://example.frappe.cloud</c>. Must be absolute HTTP or HTTPS.
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Secrets Manager secret (ARN or name) that holds the integration user's credentials as JSON with
    /// <c>apiKey</c> and <c>apiSecret</c> fields. Read once at startup. When set, it takes precedence over
    /// <see cref="ApiKey"/> and <see cref="ApiSecret"/>. Use this in deployed environments.
    /// </summary>
    public string SecretId { get; set; } = string.Empty;

    /// <summary>
    /// API key of the integration user. Frappe token auth sends <c>token {ApiKey}:{ApiSecret}</c>.
    /// Only for local development. Deployed environments use <see cref="SecretId"/>; never commit keys to appsettings.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// API secret of the integration user. See <see cref="ApiKey"/>.
    /// </summary>
    public string ApiSecret { get; set; } = string.Empty;

    /// <summary>
    /// Per-request timeout in seconds. Default: 30.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Retry and circuit-breaker settings shared with the other Genesis providers. Transient failures
    /// (network errors, timeouts, HTTP 408, 429 and 5xx) are retried according to <c>Resilience.RetryCount</c>.
    /// </summary>
    public ResilienceOptions Resilience { get; set; } = new();

    /// <inheritdoc />
    public override bool Validate()
    {
        if (!base.Validate())
        {
            return false;
        }

        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        var hasSecret = !string.IsNullOrWhiteSpace(SecretId);
        var hasInlineCredentials = !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
        if (!hasSecret && !hasInlineCredentials)
        {
            return false;
        }

        if (RequestTimeoutSeconds <= 0)
        {
            return false;
        }

        return Resilience.Validate();
    }
}
