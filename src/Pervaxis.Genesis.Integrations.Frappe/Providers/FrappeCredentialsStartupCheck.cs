/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Microsoft.Extensions.Hosting;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;

namespace Pervaxis.Genesis.Integrations.Frappe.Providers;

/// <summary>
/// Reads the Frappe credentials when the host starts, so a missing or malformed secret stops startup
/// instead of failing the first Frappe call. Requests that arrive earlier wait on the same read.
/// </summary>
internal sealed class FrappeCredentialsStartupCheck : IHostedService
{
    private readonly IFrappeCredentialProvider _credentials;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeCredentialsStartupCheck"/> class.
    /// </summary>
    /// <param name="credentials">The credential provider to warm up.</param>
    public FrappeCredentialsStartupCheck(IFrappeCredentialProvider credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        _credentials = credentials;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _credentials.GetCredentialsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
