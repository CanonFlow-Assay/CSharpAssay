using System.Collections.Immutable;
using CsAssay.Catalogue;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace CsAssay.Analyzers;

internal sealed class CoreEffectRules(AnalysisPolicySession policy, Compilation compilation)
{
    private readonly ImmutableDictionary<ISymbol, string> rules = ResolveMembers(compilation);

    public void Register(CompilationStartAnalysisContext context) =>
        context.RegisterOperationAction(
            Analyze,
            OperationKind.Invocation,
            OperationKind.PropertyReference,
            OperationKind.ObjectCreation);

    private void Analyze(OperationAnalysisContext context)
    {
        if (context.Operation.IsImplicit)
        {
            return;
        }

        switch (context.Operation)
        {
            case IInvocationOperation invocation:
                ReportIfCore(context, invocation.TargetMethod);
                break;
            case IPropertyReferenceOperation reference:
                ReportIfCore(context, reference.Property);
                break;
            case IObjectCreationOperation { Constructor: { } constructor }:
                ReportIfCore(context, constructor);
                break;
        }
    }

    private void ReportIfCore(OperationAnalysisContext context, ISymbol member)
    {
        if (!rules.TryGetValue(member.OriginalDefinition, out var id))
        {
            return;
        }

        var location = context.Operation.Syntax.GetLocation();
        if (policy.IsArchived(location))
        {
            return;
        }
        var namespaceName = policy.NamespaceOf(context.ContainingSymbol);
        if (policy.BoundaryAt(location, namespaceName).Scope == "core")
        {
            context.ReportDiagnostic(policy.Create(id, location, member.ToDisplayString(), namespaceName));
        }
    }

    private static ImmutableDictionary<ISymbol, string> ResolveMembers(Compilation compilation)
    {
        var result = ImmutableDictionary.CreateBuilder<ISymbol, string>(SymbolEqualityComparer.Default);

        void Register(string rule, string metadataName, params string[] members)
        {
            foreach (var type in compilation.GetTypesByMetadataName(metadataName).Where(IsFrameworkType))
            {
                IEnumerable<ISymbol> symbols = members.Length == 0
                    ? type.GetMembers()
                    : members.SelectMany(name => type.GetMembers(name));
                foreach (var symbol in symbols)
                {
                    result[symbol.OriginalDefinition] = rule;
                }
            }
        }

        Register(RuleIds.AmbientCoreInput, "System.DateTime", "Now", "UtcNow", "Today");
        Register(RuleIds.AmbientCoreInput, "System.DateTimeOffset", "Now", "UtcNow");
        Register(RuleIds.AmbientCoreInput, "System.TimeProvider", "System");
        Register(RuleIds.AmbientCoreInput, "System.Guid", "NewGuid");
        Register(RuleIds.AmbientCoreInput, "System.Environment", "GetEnvironmentVariable", "GetEnvironmentVariables");
        Register(RuleIds.AmbientCoreInput, "System.Random", "Shared");

        Register(RuleIds.DirectCoreIo, "System.IO.File");
        Register(RuleIds.DirectCoreIo, "System.IO.Directory");
        Register(RuleIds.DirectCoreIo, "System.IO.FileStream", ".ctor");
        Register(RuleIds.DirectCoreIo, "System.Console");
        Register(RuleIds.DirectCoreIo, "System.Net.Http.HttpClient",
            "Send", "SendAsync", "GetAsync", "GetByteArrayAsync", "GetStreamAsync", "GetStringAsync",
            "PostAsync", "PutAsync", "PatchAsync", "DeleteAsync");

        return result.ToImmutable();
    }

    private static bool IsFrameworkType(INamedTypeSymbol type) =>
        type.ContainingAssembly is { Identity: var identity } &&
        !identity.PublicKeyToken.IsDefaultOrEmpty &&
        identity.Name is "System.Private.CoreLib" or "System.Runtime" or "System.Console" or
            "System.IO.FileSystem" or "System.Net.Http";
}
