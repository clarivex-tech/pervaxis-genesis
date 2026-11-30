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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pervaxis.Genesis.Integrations.Frappe.Extensions;
using Pervaxis.Genesis.Base.Exceptions;
using Pervaxis.Genesis.Integrations.Frappe.Options;
using Pervaxis.Genesis.Integrations.Frappe.Providers;

namespace Pervaxis.Genesis.Integrations.Frappe.Tests;

public sealed class FrappeCredentialTests
{
    private const string SecretId = "arn:aws:secretsmanager:us-east-1:123456789012:secret:frappe-abc";

    private static FrappeOptions SecretOptions() => new()
    {
        BaseUrl = "https://frappe.test",
        SecretId = SecretId,
    };

    private static FrappeCredentialProvider ProviderFor(FrappeOptions options, FakeFrappeSecretReader reader) =>
        new(Microsoft.Extensions.Options.Options.Create(options), reader);

    [Fact]
    public void Validate_AcceptsSecretIdWithoutInlineKeys()
    {
        Assert.True(SecretOptions().Validate());
    }

    [Fact]
    public void Validate_AcceptsInlineKeysWithoutSecretId()
    {
        var options = new FrappeOptions { BaseUrl = "https://frappe.test", ApiKey = "k", ApiSecret = "s" };

        Assert.True(options.Validate());
    }

    [Fact]
    public void Validate_RejectsNeitherSecretIdNorInlineKeys()
    {
        var options = new FrappeOptions { BaseUrl = "https://frappe.test", ApiKey = "k" };

        Assert.False(options.Validate());
    }

    [Fact]
    public async Task GetCredentials_UsesInlineKeysWithoutReadingASecret()
    {
        var reader = new FakeFrappeSecretReader("unused");
        var provider = ProviderFor(new FrappeOptions { BaseUrl = "https://frappe.test", ApiKey = "k", ApiSecret = "s" }, reader);

        var credentials = await provider.GetCredentialsAsync();

        Assert.Equal("k", credentials.ApiKey);
        Assert.Equal("s", credentials.ApiSecret);
        Assert.Equal(0, reader.Reads);
    }

    [Fact]
    public async Task GetCredentials_ReadsTheSecretOnceAndCachesIt()
    {
        var reader = new FakeFrappeSecretReader("""{"apiKey":"key123","apiSecret":"secret456"}""");
        var provider = ProviderFor(SecretOptions(), reader);

        var first = await provider.GetCredentialsAsync();
        var second = await provider.GetCredentialsAsync();

        Assert.Equal("key123", first.ApiKey);
        Assert.Equal("secret456", first.ApiSecret);
        Assert.Equal(first, second);
        Assert.Equal(1, reader.Reads);
        Assert.Equal(SecretId, reader.LastSecretId);
    }

    [Fact]
    public async Task GetCredentials_MatchesFieldNamesCaseInsensitively()
    {
        var reader = new FakeFrappeSecretReader("""{"APIKEY":"key123","apisecret":"secret456"}""");
        var provider = ProviderFor(SecretOptions(), reader);

        var credentials = await provider.GetCredentialsAsync();

        Assert.Equal("key123", credentials.ApiKey);
        Assert.Equal("secret456", credentials.ApiSecret);
    }

    [Theory]
    [InlineData("""{"apiKey":"key123"}""")]
    [InlineData("""{"apiKey":"key123","apiSecret":""}""")]
    [InlineData("""{"apiKey":"key123","apiSecret":42}""")]
    [InlineData("""["key123","secret456"]""")]
    [InlineData("not json")]
    public async Task GetCredentials_RejectsAMalformedSecretWithoutEchoingIt(string secret)
    {
        var provider = ProviderFor(SecretOptions(), new FakeFrappeSecretReader(secret));

        var error = await Assert.ThrowsAsync<GenesisConfigurationException>(() => provider.GetCredentialsAsync());

        Assert.DoesNotContain("key123", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret456", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_RejectsAnInvalidSiteUrl()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddGenesisFrappe(options =>
        {
            options.BaseUrl = "not a url";
            options.ApiKey = "key123";
            options.ApiSecret = "secret456";
        });
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
    }

    [Fact]
    public async Task Client_SendsTokenHeaderBuiltFromTheSecret()
    {
        var handler = new FakeFrappeHandler();
        handler.Enqueue(HttpStatusCode.OK, """{"data":{"name":"L-1","company":"Acme"}}""");
        var options = SecretOptions();
        var optionsWrapper = Microsoft.Extensions.Options.Options.Create(options);
        var credentials = new FrappeCredentialProvider(
            optionsWrapper,
            new FakeFrappeSecretReader("""{"apiKey":"key123","apiSecret":"secret456"}"""));
        var httpClient = new HttpClient(new FrappeAuthenticationHandler(credentials) { InnerHandler = handler });
        var client = new FrappeClient(optionsWrapper, httpClient, NullLogger<FrappeClient>.Instance);

        var document = await client.GetDocumentAsync<FrappeClientTests.SampleDocument>("Loan Lead", "L-1");

        Assert.NotNull(document);
        Assert.Equal("token key123:secret456", handler.Requests.Single().Headers.Authorization?.ToString());
    }
}
