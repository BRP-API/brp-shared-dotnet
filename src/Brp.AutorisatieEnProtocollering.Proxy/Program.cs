using Brp.AutorisatieEnProtocollering.Proxy.Autorisatie;
using Brp.AutorisatieEnProtocollering.Proxy.Data;
using Brp.AutorisatieEnProtocollering.Proxy.Middleware;
using Brp.AutorisatieEnProtocollering.Proxy.Protocollering;
using Brp.AutorisatieEnProtocollering.Proxy.Settings;
using Brp.Shared.Infrastructure.Autorisatie;
using Brp.Shared.Infrastructure.HealthCheck;
using Brp.Shared.Infrastructure.Logging;
using Brp.Shared.Infrastructure.Utils;
using Brp.Shared.Validatie;
using Microsoft.EntityFrameworkCore;
using Microsoft.FeatureManagement;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Serilog;

Log.Logger = SerilogHelpers.SetupSerilogBootstrapLogger();

try
{
    Log.Information("Starting {AppName} v{AppVersion}. TimeZone: {TimeZone}. Now: {TimeNow}",
                    AssemblyHelpers.Name, AssemblyHelpers.Version, TimeZoneInfo.Local.StandardName, DateTime.Now);

    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddHttpContextAccessor();

    builder.SetupSerilog(Log.Logger);

    builder.Configuration.AddJsonFile(Path.Combine("configuration", "ocelot.json"))
                         .AddJsonFile(Path.Combine("configuration", $"ocelot.{builder.Environment.EnvironmentName}.json"), true)
                         .AddEnvironmentVariables();

    builder.Services.AddFeatureManagement();

    builder.SetupAuthentication(Log.Logger);
    builder.SetupAuthorisation();
    builder.SetupProtocollering();
    builder.SetupRequestValidation();

    var dbSection = builder.Configuration.GetSection("Db");
    var connectionString = $"Host={dbSection["Host"]};Username={dbSection["Username"]};Password={dbSection["Password"]};Database={dbSection["Database"]};GSS Encryption Mode=Disable";
    var wellKnownEndpoint = builder.Configuration["OAuth:Authority:WellKnown"] ?? "nam/.well-known/openid-configuration";

    builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

    builder.Services.AddOcelot();
    var oauthAuthority = builder.Configuration["OAuth:Authority"]
    ?? throw new InvalidOperationException("OAuth:Authority Heeft geen waarde");
    builder.Services.AddHealthChecks()
                    .AddNpgSql(connectionString, name: "Database")
                    .AddOcelotDownstreamEndpointCheck(builder.Configuration)
                    .AddOpenIdConnectServer(new Uri(oauthAuthority), discoverConfigurationSegment: wellKnownEndpoint, name: "IDP");

    builder.Services.Configure<ReisdocumentenAutorisatieConfig>(builder.Configuration.GetSection(nameof(ReisdocumentenAutorisatieConfig)));

    var app = builder.Build();

    app.SetupSerilogRequestLogging();

    app.UseAuthentication();

    app.UseRouting();

    app.UseAuthorization();

    app.SetupHealthCheckEndpoints(builder.Configuration, Log.Logger);

    // short-circuit gemapte endpoints zoals de healthcheck endpoints, zodat deze niet door de AutorisatieEnProtocolleringMiddleware en Ocelot worden afgehandeld
    app.UseEndpoints(e => { });

    app.UseMiddleware<AutorisatieEnProtocolleringMiddleware>();

    app.UseOcelot().Wait();

    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "{AppName} terminated unexpectedly", AssemblyHelpers.Name);
}
finally
{
    await Log.CloseAndFlushAsync();
}
