using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The account of what the code of a lambda reaches, as the compiler resolved
/// it: every member called, read, written or subscribed to, every operator and
/// conversion, every type an expression has or the code names - whether the
/// code names it or the compiler brings it in.
/// </summary>
/// <remarks>
/// <para>
/// Read off the operations of the compilation rather than off the text, so
/// how a name is spelled decides nothing: <c>var</c>, a target-typed
/// <c>new()</c>, an alias, <c>global::</c>, a name of the author's own that
/// shadows another, an extension method called either way - all resolve to
/// the same symbol, and that symbol is what is reached.
/// </para>
/// <para>
/// Only what the author wrote is accounted for: the generated files map their
/// code back onto the author's files with line directives, and what is not
/// mapped - the scaffolding around the code - is the platform's. What the
/// compiler calls on the code's behalf is read where it is called: the
/// enumerator of a <c>foreach</c>, the awaiter of an <c>await</c>, the
/// <c>Dispose</c> of a <c>using</c>, the <c>Deconstruct</c> of a
/// deconstruction, the operator behind <c>+</c>.
/// </para>
/// </remarks>
internal static class CodeReach
{

    #region Functionality

    /// <summary>
    /// Everything the code of the compilation reaches, where it does.
    /// </summary>
    internal static IReadOnlyList<Reach> Of(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var found = new List<Reach>();

        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);

            var walker = new Walker(compilation, model, found);

            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (IsCodeBlock(node) && model.GetOperation(node) is { } operation)
                {
                    walker.Visit(operation);
                }

                walker.Declare(node);
            }
        }

        return found;
    }

    /// <summary>
    /// Whether a location is in what the author wrote, rather than in the
    /// scaffolding generated around it.
    /// </summary>
    internal static bool IsWritten(Location location)
        => location.IsInSource && location.GetMappedLineSpan().HasMappedPath;

    /// <summary>
    /// Whether a symbol of the compilation's own is declared by the
    /// scaffolding, not by the author.
    /// </summary>
    /// <remarks>
    /// Members the compiler declares for a type of the author's own - a
    /// record's <c>EqualityContract</c> - are the author's.
    /// </remarks>
    internal static bool IsGenerated(ISymbol symbol)
    {
        if (symbol.IsImplicitlyDeclared)
        {
            return symbol.ContainingType is { } owner && IsGenerated(owner);
        }

        // where its name is: the wrapper puts what it adds to a declaration
        // of the author's - a type made public - ahead of the line directive
        var locations = symbol.Locations.Where(l => l.IsInSource).ToList();

        return locations.Count > 0 && locations.All(l => !IsWritten(l));
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The syntax a body of code starts at, whose operation holds all of it:
    /// a method's or accessor's body, an initializer, a call to a base
    /// constructor, an attribute.
    /// </summary>
    /// <remarks>
    /// Local functions and lambdas are part of the body they are written in,
    /// so they are not started at again - but their parameters' defaults and
    /// attributes are not part of it, and are.
    /// </remarks>
    private static bool IsCodeBlock(SyntaxNode node) => node switch
    {
        BlockSyntax { Parent: BaseMethodDeclarationSyntax or AccessorDeclarationSyntax } => true,
        ArrowExpressionClauseSyntax { Parent: BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax } => true,
        ConstructorInitializerSyntax => true,
        PrimaryConstructorBaseTypeSyntax => true,
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } } => true,
        EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax or ParameterSyntax or EnumMemberDeclarationSyntax } => true,
        AttributeSyntax => true,
        _ => false
    };

    #endregion

    /// <summary>
    /// Walks the operations of one file, and its declarations.
    /// </summary>
    private sealed class Walker(Microsoft.CodeAnalysis.Compilation compilation, SemanticModel model, List<Reach> found)
    {

        internal void Visit(IOperation operation)
        {
            // nameof reaches nothing: it is the name, as a constant
            if (operation is INameOfOperation)
            {
                return;
            }

            if (IsWritten(operation.Syntax.GetLocation()))
            {
                Record(operation);
            }

            foreach (var child in operation.ChildOperations)
            {
                Visit(child);
            }
        }

        /// <summary>
        /// What a declaration of the author's own uses: the types of its
        /// signature, what it derives from, what it overrides.
        /// </summary>
        internal void Declare(SyntaxNode node)
        {
            if (node is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax
                          or VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } or TypeParameterSyntax)
             || model.GetDeclaredSymbol(node) is not { } symbol || symbol.Locations.FirstOrDefault(l => l.IsInSource && l.SourceSpan.IntersectsWith(node.Span)) is not { } at
             || !IsWritten(at))
            {
                return;
            }

            switch (symbol)
            {
                case INamedTypeSymbol type:
                    // the parameters of a record's primary constructor are kept as its properties
                    if (type.IsRecord && type.InstanceConstructors.FirstOrDefault(c => !c.IsImplicitlyDeclared && c.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is TypeDeclarationSyntax)) is { } primary)
                    {
                        foreach (var parameter in primary.Parameters)
                        {
                            Add(parameter.Type, ReachKind.Kept, at);
                        }
                    }

                    if (type.BaseType is { } baseType)
                    {
                        Add(baseType, ReachKind.Type, at);
                    }

                    foreach (var implemented in type.Interfaces)
                    {
                        Add(implemented, ReachKind.Type, at);
                    }

                    if (type.DelegateInvokeMethod is { } invoke)
                    {
                        Signature(invoke, at);
                    }
                    break;

                case IMethodSymbol method:
                    Signature(method, at);

                    if (method.OverriddenMethod is { } overridden)
                    {
                        Add(overridden, ReachKind.Referenced, at);
                    }
                    break;

                case IPropertySymbol property:
                    Add(property.Type, ReachKind.Type, at);
                    Add(property.Type, ReachKind.Kept, at);

                    foreach (var parameter in property.Parameters)
                    {
                        Add(parameter.Type, ReachKind.Type, at);
                    }

                    if (property.OverriddenProperty is { } overriddenProperty)
                    {
                        Add(overriddenProperty, ReachKind.Referenced, at);
                    }
                    break;

                case IEventSymbol @event:
                    Add(@event.Type, ReachKind.Type, at);
                    break;

                case IFieldSymbol field:
                    Add(field.Type, ReachKind.Type, at);
                    Add(field.Type, ReachKind.Kept, at);
                    break;

                case ITypeParameterSymbol parameter:
                    foreach (var constraint in parameter.ConstraintTypes)
                    {
                        Add(constraint, ReachKind.Type, at);
                    }
                    break;
            }
        }

        private void Signature(IMethodSymbol method, Location at)
        {
            Add(method.ReturnType, ReachKind.Type, at);

            foreach (var parameter in method.Parameters)
            {
                Add(parameter.Type, ReachKind.Type, at);
            }
        }

        private void Record(IOperation operation)
        {
            var at = operation.Syntax.GetLocation();

            // this, written or implied, is the type it is in - which reaches
            // nothing, and for a local function at the top of lambda.cs is
            // the entry the platform wraps it in
            if (operation.Type is { } type && operation is not IInstanceReferenceOperation)
            {
                found.Add(new Reach(type, ReachKind.Result, at, Consumer: ConsumerOf(operation)));
            }

            switch (operation)
            {
                case IInvocationOperation invocation:
                    Add(invocation.TargetMethod, ReachKind.Invoked, at, invocation.Instance?.Type);
                    break;

                case IObjectCreationOperation { Constructor: { } constructor }:
                    Add(constructor, ReachKind.Invoked, at);
                    break;

                case IMethodReferenceOperation reference:
                    Add(reference.Method, ReachKind.Referenced, at, reference.Instance?.Type);
                    break;

                case IPropertyReferenceOperation property:
                    Access(property.Property, operation, at, property.Instance?.Type);
                    break;

                case IFieldReferenceOperation field:
                    Access(field.Field, operation, at, field.Instance?.Type);
                    break;

                case IEventReferenceOperation @event:
                    Add(@event.Event, operation.Parent is IEventAssignmentOperation ? ReachKind.Subscribed : ReachKind.Read, at, @event.Instance?.Type);
                    break;

                case IConversionOperation conversion:
                    Add(conversion.OperatorMethod, ReachKind.Operator, at);

                    if (conversion.Operand.Type is { } from && conversion.Type is { } to && !conversion.Conversion.IsIdentity)
                    {
                        // an argument says what it is handed to
                        Add(to, ReachKind.Converted, at, from, conversion.Parent is IArgumentOperation { Parameter: { } parameter } ? parameter : null);
                    }
                    break;

                case IBinaryOperation binary:
                    Add(binary.OperatorMethod, ReachKind.Operator, at);
                    break;

                case IUnaryOperation unary:
                    Add(unary.OperatorMethod, ReachKind.Operator, at);
                    break;

                case IIncrementOrDecrementOperation increment:
                    Add(increment.OperatorMethod, ReachKind.Operator, at);
                    break;

                case ICompoundAssignmentOperation compound:
                    Add(compound.OperatorMethod, ReachKind.Operator, at);
                    Add(compound.InConversion.MethodSymbol, ReachKind.Operator, at);
                    Add(compound.OutConversion.MethodSymbol, ReachKind.Operator, at);
                    break;

                case IArgumentOperation argument:
                    Add(argument.InConversion.MethodSymbol, ReachKind.Operator, at);
                    Add(argument.OutConversion.MethodSymbol, ReachKind.Operator, at);
                    break;

                case ITypeOfOperation typeOf:
                    Add(typeOf.TypeOperand, ReachKind.Type, at);
                    Add(typeOf.TypeOperand, ReachKind.Described, at);
                    break;

                case ISizeOfOperation sizeOf:
                    Add(sizeOf.TypeOperand, ReachKind.Type, at);
                    break;

                case IIsTypeOperation isType:
                    Add(isType.TypeOperand, ReachKind.Type, at);
                    break;

                case IDeclarationPatternOperation declaration:
                    Add(declaration.MatchedType, ReachKind.Type, at);
                    break;

                case ITypePatternOperation typePattern:
                    Add(typePattern.MatchedType, ReachKind.Type, at);
                    break;

                case IRecursivePatternOperation recursive:
                    Add(recursive.MatchedType, ReachKind.Type, at);
                    Add(recursive.DeconstructSymbol, ReachKind.Implicit, at);
                    break;

                case IListPatternOperation list:
                    Add(list.LengthSymbol, ReachKind.Implicit, at);
                    Add(list.IndexerSymbol, ReachKind.Implicit, at);
                    break;

                case ISlicePatternOperation slice:
                    Add(slice.SliceSymbol, ReachKind.Implicit, at);
                    break;

                case IImplicitIndexerReferenceOperation indexer:
                    Add(indexer.LengthSymbol, ReachKind.Implicit, at);
                    Add(indexer.IndexerSymbol, ReachKind.Implicit, at);
                    break;

                case IRangeOperation range:
                    Add(range.Method, ReachKind.Implicit, at);
                    break;

                case ICatchClauseOperation @catch:
                    Add(@catch.ExceptionType, ReachKind.Type, at);
                    break;

                case IVariableDeclaratorOperation declarator:
                    Add(declarator.Symbol.Type, ReachKind.Type, at);
                    break;

                case IAnonymousFunctionOperation function:
                    Signature(function.Symbol, at);
                    break;

                case ILocalFunctionOperation local:
                    Signature(local.Symbol, at);
                    break;

                case IForEachLoopOperation loop:
                    Loop(loop, at);
                    break;

                case IAwaitOperation { Syntax: AwaitExpressionSyntax awaited } await:
                    var waiting = model.GetAwaitExpressionInfo(awaited);
                    Add(waiting.GetAwaiterMethod, ReachKind.Implicit, at, await.Operation.Type);
                    Add(waiting.IsCompletedProperty, ReachKind.Implicit, at, waiting.GetAwaiterMethod?.ReturnType);
                    Add(waiting.GetResultMethod, ReachKind.Implicit, at, waiting.GetAwaiterMethod?.ReturnType);
                    break;

                case IUsingOperation @using:
                    Disposed(@using.Resources, @using.IsAsynchronous, at);
                    break;

                case IUsingDeclarationOperation declared:
                    Disposed(declared.DeclarationGroup, declared.IsAsynchronous, at);
                    break;

                case IDeconstructionAssignmentOperation { Syntax: AssignmentExpressionSyntax assignment }:
                    Deconstructed(model.GetDeconstructionInfo(assignment), at);
                    break;

                case IWithOperation with:
                    Add(with.CloneMethod, ReachKind.Implicit, at);
                    break;

                case ICollectionExpressionOperation collection:
                    Add(collection.ConstructMethod, ReachKind.Implicit, at);
                    break;

                case ISpreadOperation spread when spread.Operand.Type is { } spreadType:
                    Add(Enumerator(spreadType), ReachKind.Implicit, at, spreadType);
                    break;

                case IDynamicInvocationOperation or IDynamicMemberReferenceOperation or IDynamicObjectCreationOperation or IDynamicIndexerAccessOperation:
                    found.Add(new Reach(null, ReachKind.Dynamic, at));
                    break;

                case IInvalidOperation or IFunctionPointerInvocationOperation or { Kind: OperationKind.None }:
                    found.Add(new Reach(null, ReachKind.Unclassified, at));
                    break;
            }
        }

        /// <summary>
        /// The member an expression is used for right away, as what it is read off or called on.
        /// </summary>
        private static ISymbol? ConsumerOf(IOperation operation) => operation.Parent switch
        {
            IPropertyReferenceOperation property when property.Instance == operation => property.Property,
            IInvocationOperation invocation when invocation.Instance == operation => invocation.TargetMethod,
            IFieldReferenceOperation field when field.Instance == operation => field.Field,
            IEventReferenceOperation @event when @event.Instance == operation => @event.Event,
            IMethodReferenceOperation method when method.Instance == operation => method.Method,
            // handed on as what it is - a handler passing the server on to the one it wraps
            IArgumentOperation { Parameter: { } parameter } argument when argument.InConversion.IsIdentity && SymbolEqualityComparer.Default.Equals(parameter.Type, operation.Type) => parameter,
            _ => null
        };

        private void Access(ISymbol member, IOperation operation, Location at, ITypeSymbol? receiver)
        {
            var written = Writes(operation);

            if (written != false)
            {
                Add(member, ReachKind.Written, at, receiver);
            }

            if (written != true)
            {
                Add(member, ReachKind.Read, at, receiver);
            }
        }

        /// <summary>
        /// Whether a reference is written to - true, read and written - null,
        /// or only read - false.
        /// </summary>
        private static bool? Writes(IOperation reference)
        {
            // by reference, whatever happens to it next
            if (reference.Syntax.Parent is RefExpressionSyntax || reference.Syntax.Parent is ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.RefKeyword or (int)SyntaxKind.OutKeyword })
            {
                return null;
            }

            var child = reference;

            // a part of a tuple that is deconstructed into
            while (child.Parent is ITupleOperation tuple)
            {
                child = tuple;
            }

            return child.Parent switch
            {
                ISimpleAssignmentOperation assignment when assignment.Target == child => true,
                IDeconstructionAssignmentOperation deconstruction when deconstruction.Target == child => true,
                ICompoundAssignmentOperation compound when compound.Target == child => null,
                ICoalesceAssignmentOperation coalesce when coalesce.Target == child => null,
                IIncrementOrDecrementOperation => null,
                _ => false
            };
        }

        private void Loop(IForEachLoopOperation loop, Location at)
        {
            if (loop.Syntax is not CommonForEachStatementSyntax syntax)
            {
                return;
            }

            var info = model.GetForEachStatementInfo(syntax);

            var enumerator = info.GetEnumeratorMethod?.ReturnType;

            Add(info.GetEnumeratorMethod, ReachKind.Implicit, at, loop.Collection.Type);
            Add(info.MoveNextMethod, ReachKind.Implicit, at, enumerator);
            Add(info.CurrentProperty, ReachKind.Implicit, at, enumerator);
            Add(info.DisposeMethod, ReachKind.Implicit, at, enumerator);

            if (syntax is ForEachVariableStatementSyntax deconstructing)
            {
                Deconstructed(model.GetDeconstructionInfo(deconstructing), at);
            }
        }

        private void Deconstructed(DeconstructionInfo info, Location at)
        {
            Add(info.Method, ReachKind.Implicit, at);
            Add(info.Conversion?.MethodSymbol, ReachKind.Operator, at);

            foreach (var nested in info.Nested)
            {
                Deconstructed(nested, at);
            }
        }

        /// <summary>
        /// What <c>using</c> or <c>await using</c> disposes of each resource with.
        /// </summary>
        private void Disposed(IOperation resources, bool asynchronous, Location at)
        {
            var types = resources is IVariableDeclarationGroupOperation group
                ? group.Declarations.SelectMany(d => d.Declarators).Select(d => d.Symbol.Type)
                : resources.Type is { } single ? [single] : [];

            foreach (var type in types)
            {
                Add(Disposal(type, asynchronous), ReachKind.Implicit, at, type);
            }
        }

        private IMethodSymbol? Disposal(ITypeSymbol type, bool asynchronous)
        {
            var name = asynchronous ? "DisposeAsync" : "Dispose";

            var contract = asynchronous ? compilation.GetTypeByMetadataName("System.IAsyncDisposable") : compilation.GetSpecialType(SpecialType.System_IDisposable);

            if (contract?.GetMembers(name).FirstOrDefault() is IMethodSymbol member)
            {
                if (type.FindImplementationForInterfaceMember(member) is IMethodSymbol implementation)
                {
                    return implementation;
                }

                // an interface has no implementation of its own: what is called is the contract's member
                if (type.TypeKind == TypeKind.Interface && type.AllInterfaces.Contains(contract, SymbolEqualityComparer.Default))
                {
                    return member;
                }
            }

            // by pattern, as a ref struct is disposed of
            return type.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.All(p => p.IsOptional || p.IsParams));
        }

        /// <summary>
        /// What a spread enumerates its operand with, found as <c>foreach</c> finds it.
        /// </summary>
        private static IMethodSymbol? Enumerator(ITypeSymbol type)
            => type.GetMembers("GetEnumerator").OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.Length == 0)
            ?? type.AllInterfaces.SelectMany(i => i.GetMembers("GetEnumerator")).OfType<IMethodSymbol>().FirstOrDefault();

        private void Add(ISymbol? symbol, ReachKind kind, Location at, ITypeSymbol? receiver = null, ISymbol? consumer = null)
        {
            if (symbol != null)
            {
                found.Add(new Reach(symbol, kind, at, receiver, consumer));
            }
        }

    }

}
