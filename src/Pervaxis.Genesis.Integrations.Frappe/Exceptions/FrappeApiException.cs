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
/// A Frappe call was rejected with a non-transient HTTP status, such as 400, 401, 403, 404 or 417.
/// The response body is deliberately not included, because it can contain personal data.
/// </summary>
public sealed class FrappeApiException : GenesisException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeApiException"/> class.
    /// </summary>
    /// <param name="operation">The connector operation that failed, for example <c>get</c> or <c>create</c>.</param>
    /// <param name="doctype">The Frappe DocType involved.</param>
    /// <param name="statusCode">The HTTP status code returned by Frappe.</param>
    /// <param name="exceptionType">The Frappe exception class name, if Frappe returned one (for example <c>ValidationError</c>).</param>
    public FrappeApiException(string operation, string doctype, int statusCode, string? exceptionType)
        : base(
            "Frappe",
            $"Frappe {operation} on '{doctype}' failed with HTTP {statusCode}.",
            "FRAPPE_API_ERROR",
            new Dictionary<string, object>
            {
                ["operation"] = operation,
                ["doctype"] = doctype,
                ["statusCode"] = statusCode,
                ["exceptionType"] = exceptionType ?? string.Empty,
            })
    {
        Operation = operation;
        DocType = doctype;
        StatusCode = statusCode;
        ExceptionType = exceptionType;
    }

    /// <summary>Gets the connector operation that failed.</summary>
    public string Operation { get; }

    /// <summary>Gets the Frappe DocType involved.</summary>
    public string DocType { get; }

    /// <summary>Gets the HTTP status code returned by Frappe.</summary>
    public int StatusCode { get; }

    /// <summary>Gets the Frappe exception class name, when Frappe supplied one.</summary>
    public string? ExceptionType { get; }
}
