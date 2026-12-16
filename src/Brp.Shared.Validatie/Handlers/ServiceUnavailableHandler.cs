using Brp.Shared.Infrastructure.Http;
using Brp.Shared.Infrastructure.ProblemDetails;
using Microsoft.AspNetCore.Http;

namespace Brp.Shared.Validatie.Handlers;

public static class ServiceUnavailableHandler
{
    public static async ValueTask<bool> HandleServiceIsAvailable(this HttpContext context, Stream? orgBodyStream = null)
    {
        // Ocelot geeft een 502 als de downstream api niet bereikbaar is en een 503 bij een time-out.
        // Voor de consumer is dat hetzelfde: de bron is tijdelijk niet beschikbaar.
        if (context.Response.StatusCode is StatusCodes.Status502BadGateway or StatusCodes.Status503ServiceUnavailable)
        {
            var problemDetails = context.Request.CreateProblemDetailsFor(StatusCodes.Status503ServiceUnavailable);

            if (orgBodyStream != null)
            {
                context.Response.Body = orgBodyStream;
            }
            await context.Response.WriteProblemDetailsAsync(problemDetails);

            return false;
        }

        return true;
    }
}
