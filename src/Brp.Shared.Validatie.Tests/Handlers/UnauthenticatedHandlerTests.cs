using Brp.Shared.Infrastructure.Autorisatie;
using Brp.Shared.Infrastructure.Logging;
using Brp.Shared.Validatie.Handlers;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using System.Text.Json;

namespace Brp.Shared.Validatie.Tests.Handlers;

/// <summary>
/// De IdP wordt alleen geraadpleegd als de configuratie en signing keys nog niet in de cache staan.
/// Dat is in een acceptatietest lastig na te bootsen, daarom wordt het gedrag hier met een unit test beschreven.
/// </summary>
public class UnauthenticatedHandlerTests
{
    private const string Authority = "http://keycloak:8080/realms/brp-api/";

    private static DefaultHttpContext CreateHttpContext() =>
        new()
        {
            Response = { Body = new MemoryStream() }
        };

    // Zo meldt Microsoft.IdentityModel dat de OpenID Connect configuratie niet kan worden opgehaald
    private static InvalidOperationException IdpNietBereikbaarException() =>
        new("IDX20803: Unable to obtain configuration from: '[PII of type 'System.String' is hidden.]'.",
            new IOException("IDX20804: Unable to retrieve document from: '[PII of type 'System.String' is hidden.]'.",
                new HttpRequestException("Connection refused (keycloak:8080)")));

    private static async Task<JsonElement> LeesResponse(HttpContext httpContext)
    {
        httpContext.Response.Body.Position = 0;
        return await JsonSerializer.DeserializeAsync<JsonElement>(httpContext.Response.Body);
    }

    private static List<Melding> Meldingen(HttpContext httpContext) =>
        httpContext.Items[LogConstants.Meldingen] as List<Melding> ?? [];

    [Fact]
    public async Task IdpNietBeschikbaarGeeft503()
    {
        var httpContext = CreateHttpContext();

        AuthenticatieFoutHandler.HandleAuthenticationFailed(httpContext, IdpNietBereikbaarException(), Authority);
        var isGeauthenticeerd = await httpContext.HandleNotAuthenticated();

        isGeauthenticeerd.Should().BeFalse();
        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        (await LeesResponse(httpContext)).GetProperty("title").GetString().Should().Be("Bronservice is tijdelijk niet beschikbaar.");
    }

    [Fact]
    public void IdpNietBeschikbaarNoemtDeIdpInDeMelding()
    {
        var httpContext = CreateHttpContext();

        AuthenticatieFoutHandler.HandleAuthenticationFailed(httpContext, IdpNietBereikbaarException(), Authority);

        Meldingen(httpContext).Should().ContainSingle()
            .Which.Tekst.Should().Contain(Authority);
    }

    [Fact]
    public async Task OngeldigTokenGeeft401()
    {
        var httpContext = CreateHttpContext();

        AuthenticatieFoutHandler.HandleAuthenticationFailed(httpContext, new Exception("IDX10223: Lifetime validation failed. The token is expired."), Authority);
        await httpContext.HandleNotAuthenticated();

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        Meldingen(httpContext).Should().ContainSingle()
            .Which.Tekst.Should().Be("IDX10223: Lifetime validation failed. The token is expired.");
    }

    [Fact]
    public async Task GeenAuthorizationHeaderGeeft401()
    {
        var httpContext = CreateHttpContext();

        await httpContext.HandleNotAuthenticated();

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
    }
}
