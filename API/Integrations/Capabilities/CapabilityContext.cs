using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Api.Files;
using GenHTTP.Lambda.Api.Secrets;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What the platform hands a capability as it is built.
/// </summary>
/// <remarks>
/// A capability wraps what is there rather than bringing infrastructure of its
/// own: the integrations of the installation, or what the host registered with
/// its services - the client of another system, configured once for every
/// lambda.
/// </remarks>
/// <param name="DataDirectory">The directory the installation keeps its data in</param>
/// <param name="Loggers">Where the capability logs to, which is where the platform does</param>
/// <param name="Services">
/// The host's services (<c>LambdaPlatformBuilder.Services</c>) - never the platform's own - or none, where the
/// host registered nothing
/// </param>
/// <param name="Database">Where the installation keeps the records of its lambdas</param>
/// <param name="Files">Where it keeps their files</param>
/// <param name="Secrets">Where it keeps their secrets</param>
/// <param name="Limits">The limits as they stand, read live</param>
public sealed record CapabilityContext(
    string DataDirectory,
    ILoggerFactory Loggers,
    IServiceProvider Services,
    IDatabaseProvider Database,
    IFileProvider Files,
    ISecretProvider Secrets,
    ICapabilityLimits Limits
);
