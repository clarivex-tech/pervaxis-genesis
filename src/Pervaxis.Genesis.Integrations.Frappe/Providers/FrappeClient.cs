/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Pervaxis.Core.Observability.Metrics;
using Pervaxis.Core.Observability.Tracing;
using Pervaxis.Genesis.Base.Exceptions;
using Pervaxis.Genesis.Base.Resilience;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;
using Pervaxis.Genesis.Integrations.Frappe.Exceptions;
using Pervaxis.Genesis.Integrations.Frappe.Options;

namespace Pervaxis.Genesis.Integrations.Frappe.Providers;

/// <summary>
/// Frappe REST connector. Adds token authentication, retries, timeouts, error mapping and
/// tracing to calls against <c>/api/resource/{doctype}</c>.
/// </summary>
public sealed class FrappeClient : IFrappeClient
{
    private const int MaxPageSize = 500;

    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Counter<long> OperationsCounter = PervaxisMeter.CreateCounter<long>(
        "genesis.frappe.operations",
        "1",
        "Total number of Frappe connector operations");

    private static readonly Histogram<double> OperationDuration = PervaxisMeter.CreateHistogram<double>(
        "genesis.frappe.operation.duration",
        "ms",
        "Duration of Frappe connector operations in milliseconds");

    private readonly ILogger<FrappeClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly ResiliencePipeline _pipeline;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrappeClient"/> class.
    /// </summary>
    /// <param name="options">The Frappe connector options.</param>
    /// <param name="httpClient">The HTTP client, normally created by <see cref="IHttpClientFactory"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    /// <exception cref="GenesisConfigurationException">Thrown when the options are invalid.</exception>
    public FrappeClient(
        IOptions<FrappeOptions> options,
        HttpClient httpClient,
        ILogger<FrappeClient> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(logger);

        var settings = options.Value;
        if (!settings.Validate())
        {
            throw new GenesisConfigurationException("Frappe", "Invalid Frappe connector options.");
        }

        _logger = logger;
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(settings.BaseUrl, UriKind.Absolute);
        _httpClient.Timeout = TimeSpan.FromSeconds(settings.RequestTimeoutSeconds);
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("token", $"{settings.ApiKey}:{settings.ApiSecret}");

        _pipeline = GenesisResiliencePipelineBuilder.BuildPipeline(settings.Resilience, _logger, "Frappe");

        _logger.LogInformation(
            "FrappeClient initialized for {BaseUrl}, resilience: {Resilience}",
            settings.BaseUrl,
            settings.Resilience.Enabled);
    }

    /// <inheritdoc />
    public async Task<T?> GetDocumentAsync<T>(string doctype, string name, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doctype);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var path = ResourceUri(doctype, name);
        var response = await ExecuteAsync(
            "get",
            doctype,
            ct => _httpClient.GetAsync(path, ct),
            allowNotFound: true,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == (int)HttpStatusCode.NotFound)
        {
            return null;
        }

        return ReadData<T>(response.Body);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<T>> ListDocumentsAsync<T>(
        string doctype,
        FrappeListQuery query,
        CancellationToken cancellationToken = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doctype);
        ArgumentNullException.ThrowIfNull(query);
        if (query.PageSize is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(query), $"PageSize must be between 1 and {MaxPageSize}.");
        }

        var path = ResourceUri(doctype, null, BuildListQueryString(query));
        var response = await ExecuteAsync(
            "list",
            doctype,
            ct => _httpClient.GetAsync(path, ct),
            allowNotFound: false,
            cancellationToken).ConfigureAwait(false);

        return ReadData<List<T>>(response.Body) ?? [];
    }

    /// <inheritdoc />
    public async Task<T> CreateDocumentAsync<T>(string doctype, object values, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doctype);
        ArgumentNullException.ThrowIfNull(values);

        var path = ResourceUri(doctype, null);
        var response = await ExecuteAsync(
            "create",
            doctype,
            ct => _httpClient.PostAsJsonAsync(path, values, ct),
            allowNotFound: false,
            cancellationToken).ConfigureAwait(false);

        return ReadData<T>(response.Body)
            ?? throw new FrappeApiException("create", doctype, response.StatusCode, "EmptyResponse");
    }

    /// <inheritdoc />
    public async Task<T> UpdateDocumentAsync<T>(
        string doctype,
        string name,
        object values,
        CancellationToken cancellationToken = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doctype);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(values);

        var path = ResourceUri(doctype, name);
        var response = await ExecuteAsync(
            "update",
            doctype,
            ct => _httpClient.PutAsJsonAsync(path, values, ct),
            allowNotFound: false,
            cancellationToken).ConfigureAwait(false);

        return ReadData<T>(response.Body)
            ?? throw new FrappeApiException("update", doctype, response.StatusCode, "EmptyResponse");
    }

    /// <inheritdoc />
    public async Task DeleteDocumentAsync(string doctype, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(doctype);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var path = ResourceUri(doctype, name);
        await ExecuteAsync(
            "delete",
            doctype,
            ct => _httpClient.DeleteAsync(path, ct),
            allowNotFound: false,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends one logical operation through the retry pipeline, records metrics and tracing, and maps failures
    /// to <see cref="FrappeApiException"/> (permanent) or <see cref="FrappeUnavailableException"/> (transient).
    /// </summary>
    private async Task<FrappeResponse> ExecuteAsync(
        string operation,
        string doctype,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        bool allowNotFound,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var activity = PervaxisActivitySource.StartActivity("frappe.request", ActivityKind.Client);
        activity?.SetTag("frappe.operation", operation);
        activity?.SetTag("frappe.doctype", doctype);

        var outcome = "success";
        try
        {
            var response = await _pipeline.ExecuteAsync(async token =>
            {
                using var httpResponse = await send(token).ConfigureAwait(false);
                if (IsTransient(httpResponse.StatusCode))
                {
                    // Thrown so the retry pipeline treats it as a transient failure.
                    throw new HttpRequestException(
                        $"Frappe returned transient HTTP {(int)httpResponse.StatusCode}.",
                        null,
                        httpResponse.StatusCode);
                }

                var body = await httpResponse.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                return new FrappeResponse((int)httpResponse.StatusCode, body);
            }, cancellationToken).ConfigureAwait(false);

            activity?.SetTag("http.response.status_code", response.StatusCode);

            var succeeded = response.StatusCode is >= 200 and < 300;
            if (succeeded || (allowNotFound && response.StatusCode == (int)HttpStatusCode.NotFound))
            {
                return response;
            }

            outcome = "api_error";
            var exceptionType = ReadExceptionType(response.Body);
            _logger.LogWarning(
                "Frappe {Operation} on {DocType} returned HTTP {StatusCode} ({ExceptionType})",
                operation,
                doctype,
                response.StatusCode,
                exceptionType ?? "unknown");
            throw new FrappeApiException(operation, doctype, response.StatusCode, exceptionType);
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            outcome = "unavailable";
            activity?.SetStatus(ActivityStatusCode.Error, "Frappe unavailable");
            _logger.LogWarning(
                exception,
                "Frappe {Operation} on {DocType} is unavailable after retries",
                operation,
                doctype);
            throw new FrappeUnavailableException(operation, doctype, exception);
        }
        finally
        {
            var tags = new KeyValuePair<string, object?>[]
            {
                new("frappe.operation", operation),
                new("outcome", outcome),
            };
            OperationsCounter.Add(1, tags);
            OperationDuration.Record(stopwatch.Elapsed.TotalMilliseconds, tags);
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return code is 408 or 429 || code >= 500;
    }

    /// <summary>
    /// Decides whether a failure should be reported as unavailable. Caller cancellation is not an outage,
    /// so it passes through unchanged.
    /// </summary>
    private static bool IsUnavailable(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is FrappeApiException)
        {
            return false;
        }

        if (exception is TaskCanceledException or OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        return exception is HttpRequestException
            or TaskCanceledException
            or TimeoutException
            or BrokenCircuitException;
    }

    /// <summary>
    /// Builds a relative resource URI. The base address (the Frappe site) is set in the constructor.
    /// </summary>
    private static Uri ResourceUri(string doctype, string? name, string query = "")
    {
        var path = $"/api/resource/{Uri.EscapeDataString(doctype)}";
        if (name is not null)
        {
            path = $"{path}/{Uri.EscapeDataString(name)}";
        }

        return new Uri(path + query, UriKind.Relative);
    }

    private static string BuildListQueryString(FrappeListQuery query)
    {
        var parts = new List<string>
        {
            $"limit_page_length={query.PageSize}",
            $"limit_start={query.Offset}",
        };

        if (query.Fields.Count > 0)
        {
            parts.Add("fields=" + Uri.EscapeDataString(JsonSerializer.Serialize(query.Fields)));
        }

        if (query.Filters.Count > 0)
        {
            var filters = query.Filters.Select(filter => new object?[] { filter.Field, filter.Operator, filter.Value }).ToArray();
            parts.Add("filters=" + Uri.EscapeDataString(JsonSerializer.Serialize(filters)));
        }

        if (!string.IsNullOrWhiteSpace(query.OrderBy))
        {
            parts.Add("order_by=" + Uri.EscapeDataString(query.OrderBy));
        }

        return "?" + string.Join('&', parts);
    }

    private static T? ReadData<T>(string body) where T : class
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return data.Deserialize<T>(ReadOptions);
    }

    private static string? ReadExceptionType(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("exc_type", out var excType) && excType.ValueKind == JsonValueKind.String
                ? excType.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record FrappeResponse(int StatusCode, string Body);
}
