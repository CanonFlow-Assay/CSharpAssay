using System.Runtime.CompilerServices;
using CsAssay.Domain;
using Microsoft.CodeAnalysis;

namespace CsAssay.SdkAdapter;

public static class MetadataIdentity
{
    // Symbols have immutable metadata identities. Weak keys keep compiler graphs
    // collectible and reference identity cannot conflate assemblies or annotations.
    private static readonly ConditionalWeakTable<ISymbol, MetadataNameValue> Names = new();
    private sealed record MetadataNameValue(string Value);

    public static string GetFullMetadataName(this ISymbol symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        return Names.GetValue(symbol, static value => new(ComputeName(value))).Value;
    }

    private static string ComputeName(ISymbol symbol)
    {
        var parts = new Stack<string>();
        Presence<ISymbol> current = Presence.Of(symbol);

        while (current is Presence<ISymbol>.Present present &&
               !IsRootNamespace(present.Value))
        {
            var part = present.Value.MetadataName;
            if (present.Value.ContainingType is not null)
            {
                part = "+" + part;
            }

            parts.Push(part);
            current = present.Value.ContainingSymbol is ISymbol containing
                ? Presence.Of(containing)
                : Presence.Missing<ISymbol>();
        }

        return string.Concat(parts.Select((part, index) =>
            index > 0 && part[0] != '+' ? "." + part : part));
    }

    public static bool IsMetadataType(ITypeSymbol type, string fullMetadataName) =>
        string.Equals(
            type.OriginalDefinition.GetFullMetadataName(),
            fullMetadataName,
            StringComparison.Ordinal);

    public static bool IsTaskLike(ITypeSymbol type)
    {
        var metadataName = type.OriginalDefinition.GetFullMetadataName();
        return string.Equals(metadataName, "System.Threading.Tasks.Task", StringComparison.Ordinal) ||
            string.Equals(metadataName, "System.Threading.Tasks.Task`1", StringComparison.Ordinal) ||
            string.Equals(metadataName, "System.Threading.Tasks.ValueTask", StringComparison.Ordinal) ||
            string.Equals(metadataName, "System.Threading.Tasks.ValueTask`1", StringComparison.Ordinal);
    }

    public static bool IsTaskAwaiter(ITypeSymbol type) =>
        type.OriginalDefinition.GetFullMetadataName() is
            "System.Runtime.CompilerServices.TaskAwaiter" or
            "System.Runtime.CompilerServices.TaskAwaiter`1" or
            "System.Runtime.CompilerServices.ValueTaskAwaiter" or
            "System.Runtime.CompilerServices.ValueTaskAwaiter`1" or
            "System.Runtime.CompilerServices.ConfiguredTaskAwaitable+ConfiguredTaskAwaiter" or
            "System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1+ConfiguredTaskAwaiter" or
            "System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable+ConfiguredValueTaskAwaiter" or
            "System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable`1+ConfiguredValueTaskAwaiter";

    private static bool IsRootNamespace(ISymbol symbol) =>
        symbol is INamespaceSymbol namespaceSymbol && namespaceSymbol.IsGlobalNamespace;
}
