namespace GenHTTP.Lambda.Services.Git;

/// <summary>
/// How the platform has laid a lambda out in the trees of its commits.
/// </summary>
/// <remarks>
/// A commit is made once and kept, so the commits made before the platform
/// laid a lambda out differently keep the layout they were made in: the
/// files the lambda served in <c>assets/</c>, where they are in
/// <c>resources/</c> now, and the platform's files of then. They are the
/// history and are served as they are. Only a commit somebody builds on - the
/// tip of main or of a feature - is laid out anew, by a commit on top of it
/// holding the same files the way they are laid out now, which a clone
/// fetches like any other and rebases onto - git follows the files it moves.
/// A push is read in today's layout, so one that builds on a commit of
/// before is refused, saying so.
///
/// What the platform writes into <c>Platform/</c> and the project file are
/// part of the layout: a clone builds with them, so files of the platform's
/// that no longer match what it compiles lambdas with are laid out anew like
/// a folder that moved.
/// </remarks>
public static class GitLayouts
{

    /// <summary>The files to serve in <c>assets/</c>: what a commit kept without a layout of its own was laid out in.</summary>
    public const int Assets = 1;

    /// <summary>The files to serve in <c>resources/</c>, and the rest of the code where the lambda has it - with the platform's files of before the capabilities.</summary>
    public const int Resources = 2;

    /// <summary>As <see cref="Resources"/>, with what stands in for the capabilities the code uses in <c>Platform/Capabilities/</c>.</summary>
    public const int Capabilities = 3;

    /// <summary>As <see cref="Capabilities"/>, with the implicit <c>Serializer</c> capability in <c>Platform/Capabilities/LocalSerializer.cs</c> and updated imports.</summary>
    public const int Serializer = 4;

    /// <summary>As <see cref="Serializer"/>, with a project file that builds as the platform compiles: nullable annotations on, no source generator, the same warnings quiet.</summary>
    public const int ProjectFile = 5;
    /// <summary>As <see cref="ProjectFile"/>, with the resources served from their directory in <c>Platform/Capabilities/LocalResources.cs</c> - <c>Website</c>, and <c>App</c> no longer from a tree.</summary>
    public const int Current = 6;

}
