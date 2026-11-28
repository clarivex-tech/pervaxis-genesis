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
/// Generic access to Frappe's REST resource API (<c>/api/resource/{doctype}</c>).
/// The connector knows nothing about business DocTypes. Callers supply the DocType name and the
/// shape of the data they expect. Tenant scoping is the caller's responsibility, usually by adding a
/// company filter to every query.
/// </summary>
public interface IFrappeClient
{
    /// <summary>
    /// Reads one document by name.
    /// </summary>
    /// <typeparam name="T">The shape to deserialize the document into.</typeparam>
    /// <param name="doctype">The Frappe DocType name, for example <c>Loan Lead</c>.</param>
    /// <param name="name">The document name (primary key).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The document, or <c>null</c> when Frappe returns no data.</returns>
    Task<T?> GetDocumentAsync<T>(string doctype, string name, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>
    /// Lists documents using fields, filters, ordering and paging.
    /// </summary>
    /// <typeparam name="T">The shape to deserialize each row into.</typeparam>
    /// <param name="doctype">The Frappe DocType name.</param>
    /// <param name="query">Fields, filters, ordering and paging.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The matching rows. Empty when nothing matches.</returns>
    Task<IReadOnlyList<T>> ListDocumentsAsync<T>(
        string doctype,
        FrappeListQuery query,
        CancellationToken cancellationToken = default) where T : class;

    /// <summary>
    /// Creates a document.
    /// </summary>
    /// <typeparam name="T">The shape of the created document in Frappe's response.</typeparam>
    /// <param name="doctype">The Frappe DocType name.</param>
    /// <param name="values">The field values, serialized as a JSON object.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The created document as returned by Frappe.</returns>
    Task<T> CreateDocumentAsync<T>(string doctype, object values, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>
    /// Updates the given fields of an existing document.
    /// </summary>
    /// <typeparam name="T">The shape of the updated document in Frappe's response.</typeparam>
    /// <param name="doctype">The Frappe DocType name.</param>
    /// <param name="name">The document name (primary key).</param>
    /// <param name="values">The fields to change, serialized as a JSON object.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated document as returned by Frappe.</returns>
    Task<T> UpdateDocumentAsync<T>(
        string doctype,
        string name,
        object values,
        CancellationToken cancellationToken = default) where T : class;

    /// <summary>
    /// Deletes a document by name.
    /// </summary>
    /// <param name="doctype">The Frappe DocType name.</param>
    /// <param name="name">The document name (primary key).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task DeleteDocumentAsync(string doctype, string name, CancellationToken cancellationToken = default);
}
