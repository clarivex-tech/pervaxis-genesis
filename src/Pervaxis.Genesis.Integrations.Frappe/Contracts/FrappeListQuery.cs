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
/// One filter condition, sent to Frappe as <c>[field, operator, value]</c>.
/// </summary>
/// <param name="Field">The field name, for example <c>company</c>.</param>
/// <param name="Operator">A Frappe operator such as <c>=</c>, <c>like</c>, <c>in</c> or <c>&gt;=</c>.</param>
/// <param name="Value">The value to compare with. Serialized as JSON.</param>
public sealed record FrappeFilter(string Field, string Operator, object? Value);

/// <summary>
/// Fields, filters, ordering and paging for a Frappe list call.
/// </summary>
public sealed record FrappeListQuery
{
    /// <summary>Gets the fields to return. An empty list returns Frappe's default fields.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>Gets the filters, combined with AND.</summary>
    public IReadOnlyList<FrappeFilter> Filters { get; init; } = [];

    /// <summary>Gets the field to order by, followed by <c>asc</c> or <c>desc</c>, for example <c>modified desc</c>.</summary>
    public string? OrderBy { get; init; }

    /// <summary>Gets the page size. Default: 20. Must be between 1 and 500.</summary>
    public int PageSize { get; init; } = 20;

    /// <summary>Gets the row offset for paging. Default: 0.</summary>
    public int Offset { get; init; }
}
