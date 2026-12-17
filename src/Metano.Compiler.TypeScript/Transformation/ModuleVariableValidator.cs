using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Rejects the uses of the module state of a static class emitted as a module (a
/// containerless class, #314, or an extension container, #859) whose
/// C# meaning the emitted ES module cannot keep. Each one reports MS0001 at the
/// offending C# syntax instead of emitting code that computes another value or
/// does not compile:
/// <list type="bullet">
///   <item>An explicit static constructor: its body has no module form, and the
///     variables it assigns would keep their defaults.</item>
///   <item>An initializer that reads a module variable declared at or after its
///     own member: ES evaluates the declarations eagerly in order, so the read
///     throws a TDZ <c>ReferenceError</c> where C# reads the default.</item>
///   <item>A read whose emitted bare name is shadowed by a parameter, local,
///     range variable or local function of the same TypeScript name.</item>
///   <item>A write from a file other than the declaring one: an ES import binding
///     is read-only (TS2632).</item>
///   <item>An exported module variable whose name another module-shaped class of
///     the same namespace already exports, as a variable or a function: the barrel
///     would re-export the name twice (TS2308, #401). This one reports MS0020, the
///     code of the same clash between two functions.</item>
/// </list>
/// Limitation: a module function called from an initializer that reads a later
/// variable, and an import cycle between two module-shaped classes' initializers,
/// still hit the TDZ at load time; neither is detected.
/// </summary>
public sealed class ModuleVariableValidator(
    Compilation compilation,
    IReadOnlyList<INamedTypeSymbol> transpilableTypes,
    IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypesByName,
    Action<MetanoDiagnostic> reportDiagnostic
)
{
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];

    public void Validate()
    {
        RejectBarrelClashes();

        foreach (var type in transpilableTypes)
        {
            if (type.DeclaresModuleVariables(TargetLanguage.TypeScript))
            {
                RejectStaticConstructors(type);
                RejectForwardReferences(type);
            }

            foreach (var root in MemberSyntaxRoots(type))
            {
                ValidateAccessSites(root);
            }
        }
    }

    /// <summary>
    /// Reports the second module-shaped class of a namespace that exports a module
    /// variable under a name the barrel already re-exports from another one. The
    /// functions are registered first and never reported here: a clash between two
    /// functions is the export registry's MS0020.
    /// </summary>
    private void RejectBarrelClashes()
    {
        var moduleShapedTypes = transpilableTypes
            .Where(type => type.DeclaresModuleVariables(TargetLanguage.TypeScript))
            .ToList();

        var exporters = new Dictionary<(string Namespace, string Name), INamedTypeSymbol>();

        foreach (var type in moduleShapedTypes)
        {
            foreach (var function in ExportedFunctionsOf(type))
            {
                exporters.TryAdd(
                    BarrelKey(type, IrToTsNamingPolicy.ToFunctionName(function)),
                    type
                );
            }
        }

        foreach (var type in moduleShapedTypes)
        {
            var variables = type.GetMembers()
                .Where(IsModuleState)
                .Where(member => member.DeclaredAccessibility is not Accessibility.Private);

            foreach (var variable in variables)
            {
                RejectBarrelClash(exporters, type, variable);
            }
        }
    }

    /// <summary>
    /// The methods of <paramref name="type"/> the barrel re-exports under a name a
    /// module variable can take: its own module functions and the methods of its
    /// C# 14 extension blocks. A block's accessor and operator helpers carry a
    /// <c>$</c> or <c>__</c> name no C# field has.
    /// </summary>
    private static IEnumerable<IMethodSymbol> ExportedFunctionsOf(INamedTypeSymbol type) =>
        type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(method => method.IsExportedModuleFunction(TargetLanguage.TypeScript))
            .Concat(
                type.ExtensionBlockMembers().OfType<IMethodSymbol>().Where(IsExportedBlockMethod)
            );

    private static bool IsExportedBlockMethod(IMethodSymbol method) =>
        method.MethodKind is MethodKind.Ordinary
        && method.IsExportedExtensionBlockMember(TargetLanguage.TypeScript);

    private void RejectBarrelClash(
        Dictionary<(string Namespace, string Name), INamedTypeSymbol> exporters,
        INamedTypeSymbol type,
        ISymbol variable
    )
    {
        var name = EmittedName(variable);

        if (
            exporters.TryAdd(BarrelKey(type, name), type)
            || SymbolEqualityComparer.Default.Equals(exporters[BarrelKey(type, name)], type)
        )
            return;

        reportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.NoContainerFactoryNameClash,
                $"Module variable '{type.Name}.{variable.Name}' is exported as '{name}', which "
                    + $"'{exporters[BarrelKey(type, name)].Name}' already exports in the same "
                    + "namespace, so the barrel would export it twice. Rename one via "
                    + "[Name(\"...\")].",
                variable.Locations.FirstOrDefault()
            )
        );
    }

    private static (string Namespace, string Name) BarrelKey(INamedTypeSymbol type, string name) =>
        (type.ContainingNamespace.ToDisplayString(), name);

    private void RejectStaticConstructors(INamedTypeSymbol type)
    {
        foreach (var constructor in type.StaticConstructors)
        {
            if (constructor.IsImplicitlyDeclared)
            {
                continue;
            }

            Report(
                $"Static class '{type.Name}', emitted as a module, declares a static "
                    + "constructor, which has no module form: the module variables it assigns would keep "
                    + "their defaults. Use field or property initializers instead.",
                constructor.Locations.FirstOrDefault()
            );
        }
    }

    private void RejectForwardReferences(INamedTypeSymbol type)
    {
        var moduleState = ModuleVariableOrder.Of(type.GetMembers().Where(IsModuleState));
        var declarationOrder = moduleState
            .Select((member, index) => (member, index))
            .ToDictionary(pair => pair.member, pair => pair.index, SymbolEqualityComparer.Default);

        for (var index = 0; index < moduleState.Count; index++)
        {
            foreach (var initializer in InitializerValues(moduleState[index]))
            {
                RejectForwardReferences(initializer, index, declarationOrder);
            }
        }
    }

    private void RejectForwardReferences(
        ExpressionSyntax initializer,
        int index,
        Dictionary<ISymbol, int> declarationOrder
    )
    {
        var model = ModelFor(initializer.SyntaxTree);
        var eagerReads = initializer
            .DescendantNodesAndSelf(node => node is not AnonymousFunctionExpressionSyntax)
            .OfType<IdentifierNameSyntax>();

        foreach (var read in eagerReads)
        {
            if (
                model.GetSymbolInfo(read).Symbol?.OriginalDefinition is { } symbol
                && declarationOrder.TryGetValue(symbol, out var readIndex)
                && readIndex >= index
                && !IsInsideNameOf(read)
            )
            {
                Report(
                    $"The initializer reads '{symbol.ContainingType.Name}.{symbol.Name}' before "
                        + "it is declared. A module variable cannot be read before its "
                        + "declaration runs, so the module would fail to load. Declare "
                        + $"'{symbol.Name}' first.",
                    read.GetLocation()
                );
            }
        }
    }

    private void ValidateAccessSites(SyntaxNode root)
    {
        var model = ModelFor(root.SyntaxTree);

        foreach (var identifier in root.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (
                model.GetSymbolInfo(identifier).Symbol is not { } symbol
                || !IsModuleVariable(symbol)
                || IsInsideNameOf(identifier)
            )
            {
                continue;
            }

            var emittedName = EmittedName(symbol);

            RejectShadowedRead(model, identifier, symbol, emittedName);
            RejectImportedWrite(model, identifier, symbol, emittedName);
        }
    }

    private void RejectShadowedRead(
        SemanticModel model,
        IdentifierNameSyntax identifier,
        ISymbol symbol,
        string emittedName
    )
    {
        var shadow = model
            .LookupSymbols(identifier.SpanStart)
            .FirstOrDefault(candidate =>
                ShadowsInOutput(model, identifier, candidate, emittedName)
            );

        if (shadow is null)
        {
            return;
        }

        Report(
            $"'{symbol.ContainingType.Name}.{symbol.Name}' is emitted as the module variable "
                + $"'{emittedName}', which the {Describe(shadow)} '{shadow.Name}' shadows here, "
                + "so the read would return the local value. Rename the local or add a "
                + "[Name(\"...\")] override on the member.",
            identifier.GetLocation()
        );
    }

    /// <summary>
    /// Whether the emitted code binds <paramref name="candidate"/> under
    /// <paramref name="emittedName"/> where <paramref name="read"/> is.
    /// </summary>
    private static bool ShadowsInOutput(
        SemanticModel model,
        SyntaxNode read,
        ISymbol candidate,
        string emittedName
    ) =>
        IsLocalBinding(candidate)
        && IrToTsNamingPolicy.ToLocalName(candidate.Name) == emittedName
        && !IsUnemittedReceiver(model, read, candidate);

    /// <summary>
    /// Whether <paramref name="candidate"/> is the receiver of an extension
    /// block seen from one of its static members, whose function takes no
    /// receiver: C# keeps the name in scope there, the output does not. The
    /// block member decides, not a lambda or local function inside it.
    /// </summary>
    private static bool IsUnemittedReceiver(
        SemanticModel model,
        SyntaxNode read,
        ISymbol candidate
    ) =>
        candidate is IParameterSymbol { ContainingSymbol: INamedTypeSymbol { IsExtension: true } }
        && read.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member
        && model.GetDeclaredSymbol(member) is { IsStatic: true };

    /// <summary>
    /// A module variable assigned outside its declaring file. The write is
    /// decided by the core <see cref="WriteAccess"/> on the bound operation
    /// — the same check the promotion analysis uses — which also sees the
    /// writes a purely syntactic parent check would miss: parenthesized
    /// targets (<c>(Counters.Hits) = 1</c>), deconstruction targets
    /// (<c>(Counters.Hits, x) = pair</c>) and <c>ref</c> local initializers
    /// (<c>ref var r = ref Counters.Hits</c>).
    /// </summary>
    private void RejectImportedWrite(
        SemanticModel model,
        IdentifierNameSyntax identifier,
        ISymbol symbol,
        string emittedName
    )
    {
        if (
            !WriteAccess.IsWriteTarget(WriteTargetExpression(identifier), model)
            || IsSameFile(symbol.ContainingType, Accessor(model, identifier))
        )
        {
            return;
        }

        Report(
            $"Module variable '{emittedName}' of '{symbol.ContainingType.Name}' is assigned "
                + "outside the file it is declared in. A static field or property of a "
                + "static class emitted as a module becomes a module variable, and an imported "
                + "binding is read-only in TypeScript. Assign it through a method of the "
                + "declaring class instead.",
            identifier.GetLocation()
        );
    }

    private static bool IsModuleState(ISymbol member) =>
        IrModuleVariableExtractor.IsModuleState(member, TargetLanguage.TypeScript);

    /// <summary>
    /// A module variable the toolchain declares: the reads the expression bridge
    /// lowers to a <c>TsModuleExportReference</c> (an <c>[External]</c> or
    /// <c>[Import]</c> container declares its own names).
    /// </summary>
    private bool IsModuleVariable(ISymbol symbol) =>
        symbol is IFieldSymbol or IPropertySymbol
        && symbol.ContainingType is { } owner
        && owner.DeclaresModuleVariables(TargetLanguage.TypeScript)
        && SymbolHelper.IsToolchainDeclared(owner, compilation.Assembly)
        && IsModuleState(symbol.OriginalDefinition);

    /// <summary>
    /// The name a module variable is declared under, read off its symbol
    /// through the same policy the module bridge declares it with.
    /// </summary>
    internal static string EmittedName(ISymbol member) =>
        IrToTsNamingPolicy.ToDeclaredModuleVariableName(
            member.Name,
            member.GetNameOverride(TargetLanguage.TypeScript),
            member is IFieldSymbol { IsConst: true }
        );

    private static bool IsLocalBinding(ISymbol symbol) =>
        symbol
            is ILocalSymbol
                or IParameterSymbol
                or IRangeVariableSymbol
                or IMethodSymbol { MethodKind: MethodKind.LocalFunction };

    private static string Describe(ISymbol shadow) =>
        shadow switch
        {
            IParameterSymbol => "parameter",
            IMethodSymbol => "local function",
            IRangeVariableSymbol => "range variable",
            _ => "local",
        };

    private static bool IsInsideNameOf(SyntaxNode node) =>
        node.Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation =>
                invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }
            );

    /// <summary>
    /// The expression a write through <paramref name="identifier"/> lands on:
    /// the whole member access for a qualified one (<c>Counters.Hits++</c>),
    /// whose bound operation — and with it the write — belongs to the access
    /// and not to the bare name.
    /// </summary>
    private static ExpressionSyntax WriteTargetExpression(IdentifierNameSyntax identifier) =>
        identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier
            ? member
            : identifier;

    private static INamedTypeSymbol? Accessor(SemanticModel model, SyntaxNode node) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault() is { } declaration
            ? model.GetDeclaredSymbol(declaration)
            : null;

    /// <summary>
    /// True when both types emit into the same TypeScript file (the same type,
    /// or types co-located by <c>[EmitInFile]</c>). A type of another assembly
    /// is never in the current file.
    /// </summary>
    private bool IsSameFile(INamedTypeSymbol owner, INamedTypeSymbol? accessor) =>
        accessor is not null
        && OutputFileOf(owner) is { } ownerFile
        && OutputFileOf(accessor) is { } accessorFile
        && ownerFile == accessorFile;

    private (string Namespace, string FileName)? OutputFileOf(INamedTypeSymbol type)
    {
        var topLevel = type;

        while (topLevel.ContainingType is { } container)
        {
            topLevel = container;
        }

        return
            SymbolEqualityComparer.Default.Equals(topLevel.ContainingAssembly, compilation.Assembly)
            && transpilableTypesByName.TryGetValue(topLevel.Name, out var typeRef)
            ? (typeRef.Namespace, typeRef.FileName)
            : null;
    }

    /// <summary>
    /// The syntax of each emitted member of <paramref name="type"/> and of its
    /// extension blocks: its fields, properties, methods and constructors,
    /// without accessors (covered by their property), nested types (validated as
    /// types of their own) and <c>[Ignore]</c>d members.
    /// </summary>
    private static IEnumerable<SyntaxNode> MemberSyntaxRoots(INamedTypeSymbol type) =>
        type.GetMembers()
            .Concat(type.ExtensionBlockMembers())
            .Where(member =>
                !member.IsImplicitlyDeclared
                && member is not INamedTypeSymbol
                && member is not IMethodSymbol { AssociatedSymbol: not null }
                && !SymbolHelper.HasIgnore(member, TargetLanguage.TypeScript)
            )
            .SelectMany(member => member.DeclaringSyntaxReferences)
            .Select(reference => reference.GetSyntax())
            .SelectMany<SyntaxNode, SyntaxNode>(syntax =>
                syntax is TypeDeclarationSyntax typeDecl
                    ? new SyntaxNode?[]
                    {
                        typeDecl.ParameterList,
                        typeDecl.BaseList,
                    }.OfType<SyntaxNode>()
                    : [syntax]
            );

    private static IEnumerable<ExpressionSyntax> InitializerValues(ISymbol member) =>
        member
            .DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
            .Select(syntax =>
                syntax switch
                {
                    VariableDeclaratorSyntax field => field.Initializer?.Value,
                    PropertyDeclarationSyntax property => property.Initializer?.Value,
                    _ => null,
                }
            )
            .OfType<ExpressionSyntax>();

    private SemanticModel ModelFor(SyntaxTree tree)
    {
        if (!_models.TryGetValue(tree, out var model))
        {
            model = compilation.GetSemanticModel(tree);
            _models[tree] = model;
        }

        return model;
    }

    private void Report(string message, Location? location) =>
        reportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                message,
                location
            )
        );
}
