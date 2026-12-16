using Brp.Shared.Infrastructure.Autorisatie;
using Brp.Shared.Infrastructure.Http;
using Brp.Shared.Infrastructure.ProblemDetails;
using Microsoft.AspNetCore.Http;

namespace Brp.Shared.Validatie.Handlers;

public static class UnauthenticatedHandler
{
    public static async ValueTask<bool> HandleNotAuthenticated(this HttpContext context)
    {
        if (context.User.Identity == null || !context.User.Identity.IsAuthenticated)
        {
            if (context.Items["AuthenticationFailedException"] is Exception notAuthenticatedException)
            {
                context.Items.Add("Autorisatie", notAuthenticatedException.Message);
            }
            if (context.Items["Forbidden"] is string forbiddenReason)
            {
                context.Items.Add("Autorisatie", forbiddenReason);
            }
            if (!context.Request.Headers.ContainsKey("Authorization"))
            {
                context.Items.Add("Autorisatie", "geen Authorization header");
            }

            // Kon de IdP niet worden bereikt, dan ligt het probleem niet bij de consumer
            var statusCode = context.IsIdpNietBeschikbaarVoor()
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status401Unauthorized;

            var problemDetails = context.Request.CreateProblemDetailsFor(statusCode);

            await context.Response.WriteProblemDetailsAsync(problemDetails);

            return false;
        }

        return true;
    }
}
