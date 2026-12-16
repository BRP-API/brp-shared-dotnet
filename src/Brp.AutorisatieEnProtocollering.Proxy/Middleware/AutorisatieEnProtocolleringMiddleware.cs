using Brp.Shared.Infrastructure.Autorisatie;
using Brp.Shared.Infrastructure.Http;
using Brp.Shared.Infrastructure.Logging;
using Brp.Shared.Infrastructure.ProblemDetails;
using Brp.Shared.Infrastructure.Protocollering;
using Brp.Shared.Infrastructure.Stream;
using Brp.Shared.Infrastructure.Utils;
using Brp.Shared.Validatie;
using Brp.Shared.Validatie.Handlers;
using Npgsql;
using Ocelot.Middleware;

namespace Brp.AutorisatieEnProtocollering.Proxy.Middleware;

public class AutorisatieEnProtocolleringMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;

    public AutorisatieEnProtocolleringMiddleware(RequestDelegate next, IServiceProvider serviceProvider, IConfiguration configuration)
    {
        _next = next;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
    }

    public async Task Invoke(HttpContext httpContext)
    {
        if (!await httpContext.HandleNotAuthenticated())
        {
            return;
        }

        var orgBodyStream = httpContext.Response.Body;
        try
        {
            await AutoriseerEnProtocolleer(httpContext, orgBodyStream);
        }
        catch (Exception ex) when (IsDatabaseNietBeschikbaar(ex))
        {
            // De database is nodig om de autorisatie te lezen en om te protocolleren. Zonder protocollering mogen geen
            // gegevens worden geleverd, dus ook een eventueel al ontvangen response van de downstream api wordt vervangen.
            httpContext.AddMeldingNietBeschikbaar(DatabaseOorzaak(ex), "database", DatabaseNaam());

            httpContext.Response.Body = orgBodyStream;
            httpContext.Response.Clear();
            await httpContext.Response.WriteProblemDetailsAsync(
                httpContext.Request.CreateProblemDetailsFor(StatusCodes.Status503ServiceUnavailable));
        }
    }

    private async Task AutoriseerEnProtocolleer(HttpContext httpContext, Stream orgBodyStream)
    {
        var requestBody = await httpContext.Request.ReadBodyAsync();

        if (!await httpContext.ValidateRequest(_serviceProvider, requestBody))
        {
            return;
        }

        if (!await AuthoriseRequest(httpContext, requestBody))
        {
            return;
        }

        SetAcceptGezagVersionHeaderVoorNieuweAfnemer(httpContext);

        using MemoryStream newBodyStream = new();
        httpContext.Response.Body = newBodyStream;

        await _next(httpContext);

        VoegOcelotFoutenToeAanMeldingen(httpContext);

        var responseBody = await newBodyStream.ReadAsync(httpContext.Response.UseGzip());

        if (await ValidateResponse(httpContext))
        {
            if (!Protocolleer(httpContext, requestBody))
            {
                responseBody = await newBodyStream.ReadAsync(httpContext.Response.UseGzip());
            }
        }
        else
        {
            responseBody = await newBodyStream.ReadAsync(httpContext.Response.UseGzip());
        }

        using var bodyStream = responseBody.ToMemoryStream(httpContext.Response.UseGzip());

        httpContext.Response.ContentLength = bodyStream.Length;
        await bodyStream.CopyToAsync(orgBodyStream);
    }

    private async Task<bool> AuthoriseRequest(HttpContext httpContext, string requestBody)
    {
        (int afnemerId, int? gemeenteCode) = GetClaimValues(httpContext);

        IAuthorisation? authorisation = _serviceProvider.GetServiceForRequestedResource<IAuthorisation>(httpContext.Request);

        return await httpContext.HandleNotAuthorized(authorisation!.Authorize(afnemerId, gemeenteCode, requestBody));
    }

    private static async Task<bool> ValidateResponse(HttpContext httpContext)
    {
        if (!await httpContext.HandleNotFound())
        {
            return false;
        }
        if (httpContext.Response.StatusCode == StatusCodes.Status500InternalServerError)
        {
            await httpContext.HandleInternalServerError();

            return false;
        }
        if (!await httpContext.HandleServiceIsAvailable())
        {
            return false;
        }

        return true;
    }

    private bool Protocolleer(HttpContext httpContext, string requestBody)
    {
        var geleverdePls = httpContext.Response.Headers["x-geleverde-pls"];
        if (string.IsNullOrWhiteSpace(geleverdePls))
        {
            return true;
        }

        httpContext.Response.Headers.Remove("x-geleverde-pls");

        (int afnemerId, int? _) = GetClaimValues(httpContext);

        IProtocollering? protocollering = _serviceProvider.GetServiceForRequestedResource<IProtocollering>(httpContext.Request);
        if (!protocollering!.Protocolleer(afnemerId, geleverdePls!, requestBody))
        {
            return false;
        }

        httpContext.Items.Add(LogConstants.Protocollering, geleverdePls.ToString().Split(','));

        return true;
    }

    /// <summary>
    /// Ocelot zet fouten bij het aanroepen van de downstream api (bijv. niet bereikbaar) in de HttpContext.
    /// Deze worden als melding in de requestlog opgenomen. De melding noemt altijd de downstream api zoals die in ocelot.json staat.
    /// </summary>
    private static void VoegOcelotFoutenToeAanMeldingen(HttpContext httpContext)
    {
        var fouten = httpContext.Items.Errors();
        if (fouten == null || fouten.Count == 0)
        {
            return;
        }

        var downstreamRequest = httpContext.Items.DownstreamRequest();
        var downstream = downstreamRequest != null
            ? $"{downstreamRequest.Host}:{downstreamRequest.Port}"
            : null;

        foreach (var fout in fouten)
        {
            httpContext.AddMeldingNietBeschikbaar(fout.Exception?.Message ?? fout.Message, "downstream api", downstream);
        }
    }

    // Alleen fouten in de verbinding met de database. Een fout die de database zelf meldt (PostgresException) telt alleen mee
    // als het een verbindingsfout (SQLSTATE-klasse 08) of een ingreep van de beheerder is, zoals een shutdown (klasse 57).
    // Een fout in een SQL-statement is geen onbeschikbaarheid.
    private static bool IsDatabaseNietBeschikbaar(Exception exception)
    {
        for (var e = exception; e != null; e = e.InnerException)
        {
            switch (e)
            {
                case PostgresException pe when pe.SqlState.StartsWith("08") || pe.SqlState.StartsWith("57"):
                    return true;
                case PostgresException:
                    return false;
                case NpgsqlException:
                    return true;
            }
        }
        return false;
    }

    // De oorzaak staat in de NpgsqlException; Entity Framework verpakt die in een algemene exception.
    private static string DatabaseOorzaak(Exception exception)
    {
        for (var e = exception; e != null; e = e.InnerException)
        {
            if (e is NpgsqlException)
            {
                return e.InnerException != null ? $"{e.Message} {e.InnerException.Message}" : e.Message;
            }
        }
        return exception.Message;
    }

    // Bewust opgebouwd uit de losse instellingen en niet uit de connection string: die bevat het wachtwoord.
    private string DatabaseNaam()
    {
        var db = _configuration.GetSection("Db");
        return $"{db["Database"]} op {db["Host"]}";
    }

    private static (int afnemerId, int? gemeenteCode) GetClaimValues(HttpContext httpContext)
    {
        var isValidAfnemerId = int.TryParse(httpContext.User.Claims.FirstOrDefault(c => c.Type == "afnemerID")?.Value, out int afnemerId);

        var isValidGemeenteCode = int.TryParse(httpContext.User.Claims.FirstOrDefault(c => c.Type == "gemeenteCode")?.Value, out int gemeenteCode);

        return (isValidAfnemerId ? afnemerId : 0,
                isValidGemeenteCode ? gemeenteCode : null);
    }

    private static string? GetOin(HttpContext httpContext) => httpContext.User.Claims.FirstOrDefault(c => c.Type == "OIN")?.Value;

    private void SetAcceptGezagVersionHeaderVoorNieuweAfnemer(HttpContext httpContext)
    {
        var bestaandeGezagConsumers = _configuration.GetSection("BestaandeGezagConsumers").Get<string[]>() ?? Array.Empty<string>();
        var oin = GetOin(httpContext);

        if (!string.IsNullOrWhiteSpace(oin) &&
            !bestaandeGezagConsumers.Contains(oin) &&
            !httpContext.Request.Headers.ContainsKey("accept-gezag-version"))
        {
            httpContext.Request.Headers.Append("accept-gezag-version", "2");
        }
    }
}
