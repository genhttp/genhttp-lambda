namespace GenHTTP.Lambda.Services.Deployment;

/// <summary>
/// What a lambda has online, or a preview, does not build: thrown at whatever
/// asked to serve it, which the deployment service told the log about already.
/// </summary>
/// <remarks>
/// An <see cref="InvalidOperationException"/>, as it was before it had a type of
/// its own: what reads it - the error page of a lambda - still reads it so.
/// What asks for many lambdas, the warm-up, tells it apart from what else
/// may fail, so the log does not say it twice.
/// </remarks>
public sealed class LambdaBuildException(string message) : InvalidOperationException(message);
