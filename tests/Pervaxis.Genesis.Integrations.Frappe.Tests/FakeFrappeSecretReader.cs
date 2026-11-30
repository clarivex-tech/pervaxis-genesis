/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Pervaxis.Genesis.Integrations.Frappe.Contracts;

namespace Pervaxis.Genesis.Integrations.Frappe.Tests;

/// <summary>
/// Returns a fixed secret string and counts the reads, so tests can check the secret is read once.
/// </summary>
internal sealed class FakeFrappeSecretReader : IFrappeSecretReader
{
    private readonly string _secret;

    public FakeFrappeSecretReader(string secret)
    {
        _secret = secret;
    }

    public int Reads { get; private set; }

    public string? LastSecretId { get; private set; }

    public async Task<string> ReadSecretStringAsync(string secretId, CancellationToken cancellationToken = default)
    {
        Reads++;
        LastSecretId = secretId;
        await Task.Yield();
        return _secret;
    }
}
