using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The pass of the code guard that holds a lambda to the database it is
/// handed: no connection of its own, no context of Entity Framework on
/// anything but that connection, and no schema but its migrations.
/// </summary>
/// <remarks>
/// A database is a file, so it is held to the same rule as the others: a
/// lambda uses the connection <c>Database.GetConnectionAsync()</c> hands it
/// and makes none of its own - nor points one at another file, nor loads
/// native code into one. The names that would do that are refused as what is
/// written is read (<see cref="SyntaxGuard"/>); making a connection is refused
/// here (<see cref="InspectConstruction"/>), which needs the compiler to tell
/// what a target-typed <c>new()</c> makes. Entity Framework Core works on that
/// same connection: its public surface is there, its internals - where a
/// context's services and options could be pointed at another file - are not,
/// and <see cref="InspectEntityFramework"/> refuses a context configured with
/// anything but a connection.
/// </remarks>
internal static class DatabaseGuard
{

    /// <summary>
    /// What a lambda is told that configures a context with anything but a connection.
    /// </summary>
    internal const string ContextMessage =
        "A lambda's DbContext works on the connection Database.GetConnectionAsync() opens: options.UseDatabase(connection), " +
        "with the connection handed to the context from outside it - new Records(await Database.GetConnectionAsync()). A connection string would open a database of its own.";

    /// <summary>
    /// What a lambda is told that asks Entity Framework for its schema.
    /// </summary>
    internal const string SchemaMessage =
        "A lambda's schema is SQL migrations shipped in resources/migrations/ and applied by Evolve as it starts, not Entity Framework's EnsureCreated, EnsureDeleted or Migrate: " +
        "add the next file (V2__Add_due_date.sql) and map the context onto the tables it makes.";

    /// <summary>
    /// What a lambda is told that has Evolve read migrations from anywhere but its resources.
    /// </summary>
    internal const string MigrationsMessage =
        "Evolve reads a lambda's migrations from its resources and nowhere else: new Evolve(connection) { Locations = [Resources.Root + \"migrations\"] }, " +
        "set where Evolve is made, below Resources.Root and without '..'.";

    /// <summary>
    /// The names of what is refused about Entity Framework, and so are bound to see whether they are its.
    /// </summary>
    private static readonly HashSet<string> EntityFrameworkNames = new(StringComparer.Ordinal)
    {
        "UseSqlite", "EnsureCreated", "EnsureCreatedAsync", "EnsureDeleted", "EnsureDeletedAsync", "Migrate", "MigrateAsync"
    };

    #region Functionality

    /// <summary>
    /// Refuses code that makes a database connection of its own: with
    /// <c>new SqliteConnection(...)</c> or any other connection, with a
    /// target-typed <c>new(...)</c>, or through a class of its own derived
    /// from one.
    /// </summary>
    /// <remarks>
    /// Asked of the compilation rather than of the text, because
    /// <c>SqliteConnection connection = new("Data Source=/data/lambda.db");</c>
    /// names no type where the connection is made, and an alias or a derived
    /// class names another one. Every connection derives from
    /// <c>DbConnection</c>, whichever client library the lambda was handed.
    /// Only the object creations are bound, and only in files that have any -
    /// the rest is what the compiler binds anyway.
    /// </remarks>
    internal static IReadOnlyList<CompilationDiagnostic> InspectConstruction(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var connection = compilation.GetTypeByMetadataName("System.Data.Common.DbConnection");

        if (connection == null)
        {
            return [];
        }

        var findings = new List<CompilationDiagnostic>();

        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;

            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                INamedTypeSymbol? type = node switch
                {
                    BaseObjectCreationExpressionSyntax creation => (model ??= compilation.GetSemanticModel(tree)).GetTypeInfo(creation).Type as INamedTypeSymbol,
                    ClassDeclarationSyntax { BaseList: not null } declaration => (model ??= compilation.GetSemanticModel(tree)).GetDeclaredSymbol(declaration)?.BaseType,
                    _ => null
                };

                for (var current = type; current != null; current = current.BaseType)
                {
                    if (SymbolEqualityComparer.Default.Equals(current, connection))
                    {
                        var span = node.GetLocation().GetMappedLineSpan();

                        findings.Add(new CompilationDiagnostic("Error", "LAMBDA0001",
                            "A lambda does not make database connections of its own: Database.GetConnectionAsync() opens one to the lambda's own database.",
                            span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.HasMappedPath ? span.Path : null));

                        break;
                    }
                }
            }
        }

        return findings;
    }

    /// <summary>
    /// Refuses a context that is not on the lambda's connection, and the ways
    /// Entity Framework would make or drop the schema itself.
    /// </summary>
    /// <remarks>
    /// <c>UseSqlite</c> with a connection string, or with nothing and the
    /// string set later, has Entity Framework open a connection of its own -
    /// to whatever file the string names, and without what the platform does
    /// to the connections it hands out. Only the overloads that take a
    /// connection are left, and the only connection a lambda has is its own.
    ///
    /// The schema belongs to Evolve: <c>EnsureDeleted</c> deletes the file
    /// behind the connection, which only the owner does, by switching the
    /// database off; <c>EnsureCreated</c> and <c>Migrate</c> make tables
    /// Evolve knows nothing about, and the next migration then fails on them.
    ///
    /// Asked of the compilation, since Evolve's own <c>Migrate()</c> is the
    /// very thing a lambda is meant to call - only Entity Framework's is
    /// refused. Only the names in question are bound.
    /// </remarks>
    internal static IReadOnlyList<CompilationDiagnostic> InspectEntityFramework(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var connection = compilation.GetTypeByMetadataName("System.Data.Common.DbConnection");

        var findings = new List<CompilationDiagnostic>();

        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;

            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (!EntityFrameworkNames.Contains(name.Identifier.ValueText))
                {
                    continue;
                }

                // what does not bind does not compile either, and says so itself
                if ((model ??= compilation.GetSemanticModel(tree)).GetSymbolInfo(name).Symbol is not IMethodSymbol method
                    || method.ContainingNamespace?.ToDisplayString().StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) != true)
                {
                    continue;
                }

                var message = method.Name == "UseSqlite"
                    ? method.Parameters.Any(p => SymbolEqualityComparer.Default.Equals(p.Type, connection)) ? null : ContextMessage
                    : SchemaMessage;

                if (message != null)
                {
                    var span = name.GetLocation().GetMappedLineSpan();

                    findings.Add(new CompilationDiagnostic("Error", "LAMBDA0001", message,
                                                           span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                                                           span.HasMappedPath ? span.Path : null));
                }
            }
        }

        return findings;
    }

    /// <summary>
    /// Refuses Evolve reading migrations from anywhere but the lambda's
    /// resources: every Evolve the code makes sets its <c>Locations</c> where
    /// it is made, each to <c>Resources.Root</c> and a path below it, and
    /// they are set nowhere else.
    /// </summary>
    /// <remarks>
    /// Evolve applies every <c>V…__….sql</c> file of the directories it is
    /// given, which are paths of the host: given another lambda's
    /// directory, or the host's, it would read files that are not the
    /// lambda's and run them against its database. Without
    /// <c>Locations</c> it reads <c>Sql_Scripts</c> below the directory the
    /// server runs in. So the one form every lambda writes is what is
    /// accepted, decided on what the code resolves to - Evolve's property,
    /// the resources' <c>Root</c> - and anything else fails closed: a list
    /// built elsewhere, a path of a variable, <c>Locations</c> set later.
    /// Evolve's loader of files, which takes a configuration of the
    /// lambda's own, is refused by the code guard as a file of the host.
    /// </remarks>
    internal static IReadOnlyList<CompilationDiagnostic> InspectMigrations(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var evolve = compilation.GetTypeByMetadataName("EvolveDb.Evolve");

        var root = compilation.GetTypeByMetadataName("GenHTTP.Lambda.Capabilities.ILambdaResources")?.GetMembers("Root").OfType<IPropertySymbol>().FirstOrDefault();

        var findings = new List<CompilationDiagnostic>();

        if (evolve == null)
        {
            return findings;
        }

        var locations = evolve.GetMembers("Locations").OfType<IPropertySymbol>().FirstOrDefault();

        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;

            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (node is not (BaseObjectCreationExpressionSyntax or AssignmentExpressionSyntax) || !CodeReach.IsWritten(node.GetLocation()))
                {
                    continue;
                }

                var operation = (model ??= compilation.GetSemanticModel(tree)).GetOperation(node);

                var refused = operation switch
                {
                    // made: with its locations, each below the resources
                    IObjectCreationOperation creation when Derives(creation.Type, evolve)
                        => !(creation.Initializer?.Initializers.OfType<ISimpleAssignmentOperation>().Any(a => Sets(a, locations)) ?? false),

                    // set where it is made, to what is below the resources
                    ISimpleAssignmentOperation assignment when Sets(assignment, locations)
                        => assignment.Parent is not IObjectOrCollectionInitializerOperation { Parent: IObjectCreationOperation }
                        || !Below(assignment.Value, root),

                    _ => false
                };

                if (refused)
                {
                    var span = node.GetLocation().GetMappedLineSpan();

                    findings.Add(new CompilationDiagnostic("Error", "LAMBDA0001", MigrationsMessage,
                                                           span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                                                           span.HasMappedPath ? span.Path : null));
                }
            }
        }

        return findings;
    }

    #endregion

    #region Helpers

    private static bool Derives(ITypeSymbol? type, INamedTypeSymbol wanted)
    {
        for (var current = type as INamedTypeSymbol; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, wanted))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Sets(ISimpleAssignmentOperation assignment, IPropertySymbol? property)
        => property != null && assignment.Target is IPropertyReferenceOperation reference
        && SymbolEqualityComparer.Default.Equals(reference.Property.OriginalDefinition, property);

    /// <summary>
    /// Whether the locations given are a list written out, each of whose
    /// elements is the resources' root and a relative path below it.
    /// </summary>
    private static bool Below(IOperation value, IPropertySymbol? root)
    {
        var elements = Unwrap(value) switch
        {
            ICollectionExpressionOperation collection => collection.Elements,
            IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
            _ => default(System.Collections.Immutable.ImmutableArray<IOperation>?)
        };

        return elements is { Length: > 0 } written && written.All(e => Within(Unwrap(e), root));
    }

    private static bool Within(IOperation element, IPropertySymbol? root) => element switch
    {
        IPropertyReferenceOperation reference => IsRoot(reference, root),
        IBinaryOperation { OperatorKind: BinaryOperatorKind.Add } sum
            => Unwrap(sum.LeftOperand) is IPropertyReferenceOperation reference && IsRoot(reference, root)
            && sum.RightOperand.ConstantValue is { HasValue: true, Value: string path } && Relative(path),
        _ => false
    };

    private static bool IsRoot(IPropertyReferenceOperation reference, IPropertySymbol? root)
        => root != null && SymbolEqualityComparer.Default.Equals(reference.Property.OriginalDefinition, root);

    private static bool Relative(string path)
        => !path.StartsWith('/') && !path.StartsWith('\\') && !path.Contains(':')
        && !path.Split(['/', '\\']).Any(part => part == "..");

    private static IOperation Unwrap(IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    #endregion

}
