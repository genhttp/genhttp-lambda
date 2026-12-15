namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// Configures a capability, which the platform builds once its services are
/// there.
/// </summary>
/// <remarks>
/// A host makes the builder with what only the host knows - an address, the
/// account of a system it connects to - and hands it to the platform's builder
/// (<c>LambdaPlatformBuilder.Capability</c>). Building configures and reaches
/// nothing: a capability has no lifecycle of its own, since infrastructure is
/// an integration's to prepare and let go of. What it needs of the host - a
/// client of another system, say - it takes from the host's services
/// (<see cref="CapabilityContext.Services"/>).
/// </remarks>
public interface ICapabilityBuilder
{

    ICapability Build(CapabilityContext context);

}
