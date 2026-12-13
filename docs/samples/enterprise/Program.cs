using GenHTTP.Lambda;
using GenHTTP.Lambda.Administration;
using GenHTTP.Lambda.Rest;
using GenHTTP.Lambda.Landing;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Editing;
using GenHTTP.Lambda.Enterprise;
using GenHTTP.Lambda.Execution;
using GenHTTP.Lambda.Integrations.PostgreSql;
using GenHTTP.Lambda.Mcp;
using GenHTTP.Lambda.Server;
using GenHTTP.Lambda.Services.Hosting;
using GenHTTP.Lambda.Sources;

using GenHTTP.Modules.Layouting;

using Microsoft.Extensions.DependencyInjection;

// An installation of an organization's own: nothing is read from the
// environment, since whoever builds this knows what they run on - the values
// below are theirs to change, and the integrations theirs to choose. As it is,
// it runs in the image of docker-compose.yml, beside its PostgreSQL server.

// the organization's PostgreSQL server: its records, its analytics and a schema per app
const string Database = "Host=postgres;Database=lambda;Username=lambda;Password=change-me";

// the organization's own systems, which its capabilities take what they need from
await using var services = new ServiceCollection().AddSingleton<StaffDirectory>()
                                                  .BuildServiceProvider();

await using var platform = await LambdaPlatform.Create()
                                               .Options(new LambdaOptions
                                               {
                                                   PublicUrl = "http://localhost:8080",
                                                   Addressing = LambdaAddressing.Paths,
                                                   DataDirectory = "/data",
                                                   AdminToken = "change-me",
                                                   Branding = true,
                                                   Profile = InstallationProfile.Enterprise
                                               })
                                               .Database(PostgreSqlDatabase.Create(Database))
                                               .Services(services)
                                               // the staff directory, which apps may use once the operator lets them
                                               .Capability(ColleaguesCapability.Create())
                                               .BuildAsync();

var site = Layout.Create()
                 .Add(PlatformRoutes.Api, RestApi.Create(platform))
                 .Add(PlatformRoutes.Mcp, McpServer.Create(platform))
                 .Add(PlatformRoutes.Editor, Editor.Create(platform))
                 .Add(PlatformRoutes.Admin, AdminPanel.Create(platform).Add(OperatorMcp.Create(platform)))
                 .Add(SourcePages.Create(platform))
                 .Add(LandingPage.Create(platform));

return await LambdaServer.Create(platform)
                         .Settings(new ServerSettings { Port = 8080 })
                         .Handler(Runner.Create(platform).Site(site))
                         .RunAsync();
