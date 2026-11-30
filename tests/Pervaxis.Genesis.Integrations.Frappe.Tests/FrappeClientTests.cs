/*
 ************************************************************************
 * Copyright (C) 2026 Clarivex Technologies Private Limited
 * All Rights Reserved.
 *
 * Product:   Pervaxis Platform
 * Website:   https://clarivex.tech
 ************************************************************************
 */

using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Pervaxis.Genesis.Base.Exceptions;
using Pervaxis.Genesis.Base.Options;
using Pervaxis.Genesis.Integrations.Frappe.Contracts;
using Pervaxis.Genesis.Integrations.Frappe.Exceptions;
using Pervaxis.Genesis.Integrations.Frappe.Options;
using Pervaxis.Genesis.Integrations.Frappe.Providers;

namespace Pervaxis.Genesis.Integrations.Frappe.Tests;

public sealed class FrappeClientTests
{
    public sealed record SampleDocument(string Name, string Company);

    private static FrappeOptions ValidOptions(int retryCount = 2) => new()
    {
        BaseUrl = "https://frappe.test",
        ApiKey = "key123",
        ApiSecret = "secret456",
        Resilience = new ResilienceOptions { RetryCount = retryCount, RetryDelayMs = 1, MaxRetryDelayMs = 2 },
    };

    private static (FrappeClient Client, FakeFrappeHandler Handler) Create(FrappeOptions? options = null)
    {
        var handler = new FakeFrappeHandler();
        var optionsWrapper = Microsoft.Extensions.Options.Options.Create(options ?? ValidOptions());
        var credentials = new FrappeCredentialProvider(optionsWrapper, new FakeFrappeSecretReader(string.Empty));
        var httpClient = new HttpClient(new FrappeAuthenticationHandler(credentials) { InnerHandler = handler });
        var client = new FrappeClient(optionsWrapper, httpClient, NullLogger<FrappeClient>.Instance);
        return (client, handler);
    }

    [Fact]
    public async Task GetDocumentAsync_SendsTokenAuthAndReadsData()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"data":{"name":"L-1","company":"Acme"}}""");

        var document = await client.GetDocumentAsync<SampleDocument>("Loan Lead", "L-1");

        Assert.NotNull(document);
        Assert.Equal("Acme", document.Company);
        var request = handler.Requests.Single();
        Assert.Equal("token key123:secret456", request.Headers.Authorization?.ToString());
        Assert.Equal("https://frappe.test/api/resource/Loan%20Lead/L-1", request.RequestUri?.AbsoluteUri);
    }

    [Fact]
    public async Task GetDocumentAsync_ReturnsNullWhenFrappeSaysNotFound()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.NotFound, """{"exc_type":"DoesNotExistError"}""");

        var document = await client.GetDocumentAsync<SampleDocument>("Loan Lead", "missing");

        Assert.Null(document);
    }

    [Fact]
    public async Task ListDocumentsAsync_BuildsFieldsFiltersAndPagingQuery()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"data":[{"name":"L-1","company":"Acme"},{"name":"L-2","company":"Acme"}]}""");
        var query = new FrappeListQuery
        {
            Fields = ["name", "company"],
            Filters = [new FrappeFilter("company", "=", "Acme")],
            OrderBy = "modified desc",
            PageSize = 25,
            Offset = 50,
        };

        var rows = await client.ListDocumentsAsync<SampleDocument>("Loan Lead", query);

        Assert.Equal(2, rows.Count);
        var url = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("limit_page_length=25", url, StringComparison.Ordinal);
        Assert.Contains("limit_start=50", url, StringComparison.Ordinal);
        Assert.Contains("order_by=modified%20desc", url, StringComparison.Ordinal);
        Assert.Contains("filters=", url, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("[[\"company\",\"=\",\"Acme\"]]"), url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListDocumentsAsync_RejectsPageSizeOutOfRange()
    {
        var (client, _) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ListDocumentsAsync<SampleDocument>("Loan Lead", new FrappeListQuery { PageSize = 501 }));
    }

    [Fact]
    public async Task CreateDocumentAsync_PostsValuesAsJson()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"data":{"name":"L-9","company":"Acme"}}""");

        var created = await client.CreateDocumentAsync<SampleDocument>("Loan Lead", new { company = "Acme", first_name = "Ana" });

        Assert.Equal("L-9", created.Name);
        Assert.Equal(HttpMethod.Post, handler.Requests.Single().Method);
        Assert.Contains("\"first_name\":\"Ana\"", handler.RequestBodies.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteDocumentAsync_SendsDeleteRequest()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.OK, """{"message":"ok"}""");

        await client.DeleteDocumentAsync("Loan Lead", "L-1");

        Assert.Equal(HttpMethod.Delete, handler.Requests.Single().Method);
    }

    [Fact]
    public async Task PermanentErrors_ThrowApiExceptionWithoutTheResponseBody()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.BadRequest, """{"exc_type":"ValidationError","exception":"Ana Sharma phone 9876543210 is invalid"}""");

        var error = await Assert.ThrowsAsync<FrappeApiException>(() =>
            client.CreateDocumentAsync<SampleDocument>("Loan Lead", new { }));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal("ValidationError", error.ExceptionType);
        Assert.Equal("create", error.Operation);
        Assert.DoesNotContain("9876543210", error.Message, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task TransientErrors_AreRetriedAndThenSucceed()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "{}");
        handler.Enqueue(HttpStatusCode.TooManyRequests, "{}");
        handler.Enqueue(HttpStatusCode.OK, """{"data":{"name":"L-1","company":"Acme"}}""");

        var document = await client.GetDocumentAsync<SampleDocument>("Loan Lead", "L-1");

        Assert.NotNull(document);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task TransientErrors_ThrowUnavailableAfterRetriesRunOut()
    {
        var (client, handler) = Create(ValidOptions(retryCount: 2));
        for (var i = 0; i < 3; i++)
        {
            handler.Enqueue(HttpStatusCode.ServiceUnavailable, "{}");
        }

        var error = await Assert.ThrowsAsync<FrappeUnavailableException>(() =>
            client.GetDocumentAsync<SampleDocument>("Loan Lead", "L-1"));

        Assert.Equal("get", error.Operation);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task NetworkFailures_ThrowUnavailable()
    {
        var options = ValidOptions();
        options.Resilience.Enabled = false;
        var (client, handler) = Create(options);
        handler.EnqueueException(new HttpRequestException("connection reset"));

        await Assert.ThrowsAsync<FrappeUnavailableException>(() =>
            client.GetDocumentAsync<SampleDocument>("Loan Lead", "L-1"));
    }

    [Theory]
    [InlineData("", "secret")]
    [InlineData("key", "")]
    public void Constructor_RejectsMissingCredentials(string apiKey, string apiSecret)
    {
        var options = ValidOptions();
        options.ApiKey = apiKey;
        options.ApiSecret = apiSecret;

        Assert.Throws<GenesisConfigurationException>(() => Create(options));
    }

    [Fact]
    public void Constructor_RejectsNonHttpBaseUrls()
    {
        foreach (var candidate in new[] { "not-a-url", "ftp://frappe.test" })
        {
            var options = ValidOptions();
            options.BaseUrl = candidate;

            Assert.Throws<GenesisConfigurationException>(() => Create(options));
        }
    }
}
