using GenHTTP.Lambda.Api;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What the platform's data capabilities copy and delete by scope: the copies
/// a feature works on, always made from the lambda's own data.
/// </summary>
internal static class BuiltInScopes
{

    /// <summary>
    /// The feature a copy goes to, made from its lambda's own data.
    /// </summary>
    public static long CopyTarget(DataScope source, DataScope target)
    {
        if (source.FeatureId != null || target.FeatureId is not { } feature || target.LambdaId != source.LambdaId)
        {
            throw new ArgumentException($"The data of the platform is copied from a lambda into a feature of its own, not from {source} into {target}.", nameof(target));
        }

        return feature;
    }

    /// <summary>
    /// The feature whose copy is meant - a lambda's own data is deleted as a
    /// whole, with the copies.
    /// </summary>
    public static long Copy(DataScope scope)
        => scope.FeatureId ?? throw new ArgumentException($"Only the copy of a feature is deleted by itself, not the data of {scope}: that goes with its copies.", nameof(scope));

}
