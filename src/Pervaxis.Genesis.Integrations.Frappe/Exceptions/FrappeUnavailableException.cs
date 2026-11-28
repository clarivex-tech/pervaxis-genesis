/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using Pervaxis.Genesis.Base.Exceptions;

namespace Pervaxis.Genesis.Integrations.Frappe.Exceptions;

/// <summary>
/// Frappe could not be reached, timed out, or kept returning transient errors after all retries.
/// Callers should treat this as a temporary outage, not as a bad request.
/// </summary>
public sealed class FrappeUnavailableException : GenesisException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeUnavailableException"/> class.
    /// </summary>
    /// <param name="operation">The connector operation that failed.</param>
    /// <param name="doctype">The Frappe DocType involved.</param>
    /// <param name="innerException">The underlying transport or transient HTTP failure.</param>
    public FrappeUnavailableException(string operation, string doctype, Exception innerException)
        : base(
            "Frappe",
            $"Frappe {operation} on '{doctype}' is unavailable. Retry later.",
            innerException,
            "FRAPPE_UNAVAILABLE",
            new Dictionary<string, object>
            {
                ["operation"] = operation,
                ["doctype"] = doctype,
            })
    {
        Operation = operation;
        DocType = doctype;
    }

    /// <summary>Gets the connector operation that failed.</summary>
    public string Operation { get; }

    /// <summary>Gets the Frappe DocType involved.</summary>
    public string DocType { get; }
}
