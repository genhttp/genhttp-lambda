using System.Reflection;

using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// What the compiled lambdas of a platform were handed: what their workspace,
/// resources, secrets and database are, and what configures a context of
/// Entity Framework on their connections.
/// </summary>
/// <remarks>
/// Those are static fields of an assembly that stays in the process for good,
/// and each leads to the services of the platform - so a platform that is gone
/// would be held by every lambda it ever ran. Cutting the connections lets go
/// of it. A lambda that still runs something then is told that its secrets,
/// database or workspace are not available, as one that was never connected
/// is - and so is code that kept one of them in a field of its own, which is
/// severed (<see cref="ISeverable"/>).
///
/// Kept by field, since a lambda deployed again from the same code is the same
/// assembly and is handed new ones in the same fields. What was handed out
/// before is remembered weakly until it is severed: code may still hold it,
/// and nothing else does.
/// </remarks>
internal sealed class LambdaConnections
{
    private readonly Dictionary<FieldInfo, object> _connected = [];

    private readonly List<WeakReference<ISeverable>> _handed = [];

    private readonly Lock _lock = new();

    #region Functionality

    /// <summary>
    /// Hands a generated class what it reaches the platform through.
    /// </summary>
    /// <param name="type">The full name of the class, which a lambda may not have</param>
    internal void Connect(Assembly assembly, string type, string field, object source)
    {
        if (assembly.GetType(type)?.GetField(field, BindingFlags.Static | BindingFlags.NonPublic) is not { } target)
        {
            return;
        }

        lock (_lock)
        {
            target.SetValue(null, source);

            _connected[target] = source;

            if (source is ISeverable severable)
            {
                _handed.RemoveAll(h => !h.TryGetTarget(out _));

                _handed.Add(new WeakReference<ISeverable>(severable));
            }
        }
    }

    /// <summary>
    /// Takes back everything that was handed out - but for what another
    /// platform over the same data has replaced since, which is its own.
    /// </summary>
    internal void Cut()
    {
        lock (_lock)
        {
            foreach (var (field, source) in _connected)
            {
                if (ReferenceEquals(field.GetValue(null), source))
                {
                    field.SetValue(null, null);
                }
            }

            _connected.Clear();

            foreach (var handed in _handed)
            {
                if (handed.TryGetTarget(out var severable))
                {
                    severable.Sever();
                }
            }

            _handed.Clear();
        }
    }

    #endregion

}
