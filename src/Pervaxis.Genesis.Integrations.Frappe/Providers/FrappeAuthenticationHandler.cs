/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using System.Net.Http.Headers;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;

namespace Pervaxis.Genesis.Integrations.Frappe.Providers;

/// <summary>
/// Adds the Frappe token header, <c>Authorization: token {ApiKey}:{ApiSecret}</c>, to every request.
/// It runs inside the Frappe <see cref="HttpClient"/> pipeline, so retries are signed too.
/// </summary>
public sealed class FrappeAuthenticationHandler : DelegatingHandler
{
    private readonly IFrappeCredentialProvider _credentials;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeAuthenticationHandler"/> class.
    /// </summary>
    /// <param name="credentials">Supplies the API key and secret.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="credentials"/> is null.</exception>
    public FrappeAuthenticationHandler(IFrappeCredentialProvider credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        _credentials = credentials;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var credentials = await _credentials.GetCredentialsAsync(cancellationToken).ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("token", $"{credentials.ApiKey}:{credentials.ApiSecret}");

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
