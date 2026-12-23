using System.Collections.Immutable;
using CsAssay.Domain;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CsAssay.Workspaces;

/// <summary>Deterministic Roslyn syntax complexity and purity scanner for old (_archive) vs active C# files.</summary>
public static class ScorecardAnalyzer
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp15);

    private static readonly ImmutableHashSet<string> MutableCollectionNames =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "List",
            "Dictionary",
            "HashSet",
            "SortedDictionary",
            "SortedList",
            "SortedSet",
            "LinkedList",
            "Queue",
            "Stack",
            "Collection",
            "ObservableCollection",
            "IList",
            "ICollection",
            "IDictionary",
            "ISet",
            "ArrayList",
            "Hashtable",
            "ConcurrentDictionary",
            "ConcurrentBag",
            "ConcurrentQueue",
            "ConcurrentStack");

    private static readonly ImmutableHashSet<string> AmbientMembers =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "DateTime.Now",
            "DateTime.UtcNow",
            "DateTime.Today",
            "DateTimeOffset.Now",
            "DateTimeOffset.UtcNow",
            "Guid.NewGuid",
            "Random.Shared",
            "TimeProvider.System",
            "Environment.GetEnvironmentVariable",
            "Environment.GetEnvironmentVariables");

    private static readonly ImmutableHashSet<string> DirectIoRoots =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            "File",
            "Directory",
            "Console",
            "HttpClient");

    public static ArchiveScorecard AnalyzeDirectory(
        string scopeLabel,
        string rootPath,
        ImmutableArray<string> archiveDirectories)
    {
        var effectiveArchiveDirs = archiveDirectories.IsDefault
            ? ArchivePaths.DefaultDirectories
            : archiveDirectories;
        var inventory = SourceInventory.Scan(rootPath, effectiveArchiveDirs, OperatingSystem.IsWindows());
        return AnalyzeInventory(scopeLabel, rootPath, inventory);
    }

    public static ArchiveScorecard AnalyzeInventory(
        string scopeLabel,
        string rootPath,
        SourceInventoryResult inventory)
    {
        var fullRoot = Path.GetFullPath(rootPath);
        var archivedMetrics = AnalyzeFiles(fullRoot, inventory.ArchivedCsFiles);
        var activeMetrics = AnalyzeFiles(fullRoot, inventory.ActiveCsFiles);
        return ArchiveScorecard.Create(scopeLabel, archivedMetrics, activeMetrics);
    }

    public static FileComplexityMetrics AnalyzeSource(string relativePath, string sourceText)
    {
        var tree = CSharpSyntaxTree.ParseText(sourceText, ParseOptions, relativePath);
        var root = tree.GetRoot();
        var text = tree.GetText();
        var totalLines = text.Lines.Count;
        var sloc = CountSloc(sourceText);

        var classes = 0;
        var records = 0;
        var structs = 0;
        var interfaces = 0;
        var enums = 0;
        var unions = 0;

        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case ClassDeclarationSyntax:
                    classes++;
                    break;
                case RecordDeclarationSyntax:
                    records++;
                    break;
                case StructDeclarationSyntax:
                    structs++;
                    break;
                case InterfaceDeclarationSyntax:
                    interfaces++;
                    break;
                case EnumDeclarationSyntax:
                    enums++;
                    break;
                case TypeDeclarationSyntax typeDecl when IsNativeUnionSyntax(typeDecl):
                    unions++;
                    break;
            }
        }

        // Also count native C# 15 union declarations parsed via SyntaxKind (UnionDeclarationSyntax).
        var unionDeclarations = root.DescendantNodes()
            .Count(node => node.GetType().Name.Contains("UnionDeclaration", StringComparison.Ordinal));
        unions = Math.Max(unions, unionDeclarations);

        var methods = root.DescendantNodes()
            .Where(node => node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax)
            .ToArray();
        var totalCc = 0;
        var maxCc = 0;
        var maxNest = 0;
        foreach (var method in methods)
        {
            var cc = ComputeCyclomaticComplexity(method);
            var nest = ComputeMaxNesting(method);
            totalCc += cc;
            if (cc > maxCc) maxCc = cc;
            if (nest > maxNest) maxNest = nest;
        }

        var mutableSetters = root.DescendantNodes()
            .OfType<PropertyDeclarationSyntax>()
            .Count(property =>
                (property.Modifiers.Any(SyntaxKind.PublicKeyword) ||
                    (property.Parent is InterfaceDeclarationSyntax && property.Modifiers.Count == 0 &&
                     property.ExplicitInterfaceSpecifier is null)) &&
                property.AccessorList?.Accessors.Any(accessor =>
                    accessor.IsKind(SyntaxKind.SetAccessorDeclaration) && accessor.Modifiers.Count == 0) == true);

        var mutableCollections = root.DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Count(name => MutableCollectionNames.Contains(name.Identifier.ValueText));

        var nullForgiving = root.DescendantNodes()
            .OfType<PostfixUnaryExpressionSyntax>()
            .Count(expr => expr.IsKind(SyntaxKind.SuppressNullableWarningExpression));

        var trivia = root.DescendantTrivia(descendIntoTrivia: true).ToArray();
        var nullableDisable = trivia
            .Where(t => t.IsKind(SyntaxKind.NullableDirectiveTrivia))
            .Select(t => t.GetStructure())
            .OfType<NullableDirectiveTriviaSyntax>()
            .Count(d => d.SettingToken.IsKind(SyntaxKind.DisableKeyword));
        var pragmaDisable = trivia
            .Where(t => t.IsKind(SyntaxKind.PragmaWarningDirectiveTrivia))
            .Select(t => t.GetStructure())
            .OfType<PragmaWarningDirectiveTriviaSyntax>()
            .Count(d => d.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword));

        var ambient = root.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Count(access =>
            {
                var left = access.Expression switch
                {
                    IdentifierNameSyntax id => id.Identifier.ValueText,
                    _ => string.Empty
                };
                return left.Length > 0 &&
                    AmbientMembers.Contains(left + "." + access.Name.Identifier.ValueText);
            });

        var directIo = root.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Count(access => access.Expression is IdentifierNameSyntax id &&
                DirectIoRoots.Contains(id.Identifier.ValueText)) +
            root.DescendantNodes()
                .OfType<ObjectCreationExpressionSyntax>()
                .Count(creation => creation.Type is IdentifierNameSyntax id &&
                    string.Equals(id.Identifier.ValueText, "HttpClient", StringComparison.Ordinal));

        var broadCatch = root.DescendantNodes()
            .OfType<CatchClauseSyntax>()
            .Count(clause =>
                clause.Declaration is null ||
                clause.Declaration.Type.ToString() is "Exception" or "System.Exception" or "global::System.Exception");

        var throws = root.DescendantNodes()
            .Count(node => node is ThrowStatementSyntax or ThrowExpressionSyntax);

        var switchDiscards = root.DescendantNodes()
            .OfType<SwitchExpressionArmSyntax>()
            .Count(arm => arm.Pattern is DiscardPatternSyntax);

        return new FileComplexityMetrics(
            relativePath,
            totalLines,
            sloc,
            classes,
            records,
            structs,
            interfaces,
            enums,
            unions,
            methods.Length,
            totalCc,
            maxCc,
            maxNest,
            mutableSetters,
            mutableCollections,
            nullForgiving,
            nullableDisable,
            pragmaDisable,
            ambient,
            directIo,
            broadCatch,
            throws,
            switchDiscards);
    }

    private static ImmutableArray<FileComplexityMetrics> AnalyzeFiles(
        string fullRoot,
        ImmutableArray<string> relativePaths)
    {
        if (relativePaths.IsDefaultOrEmpty)
        {
            return [];
        }

        var results = ImmutableArray.CreateBuilder<FileComplexityMetrics>(relativePaths.Length);
        foreach (var relative in relativePaths.Order(StringComparer.Ordinal))
        {
            var fullPath = Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            var content = File.ReadAllText(fullPath);
            if (!IsAutoGenerated(content))
            {
                results.Add(AnalyzeSource(VerificationEngine.RelativizePath(fullPath, fullRoot), content));
            }
        }

        return results.ToImmutable();
    }

    internal static bool IsAutoGenerated(string content)
    {
        var prefix = content.Length > 512 ? content[..512] : content;
        if (!prefix.Contains("<auto", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return SyntaxFactory.ParseLeadingTrivia(prefix).Any(trivia =>
            trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia &&
            (trivia.ToString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase) ||
             trivia.ToString().Contains("<autogenerated", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsNativeUnionSyntax(TypeDeclarationSyntax typeDecl) =>
        typeDecl.Keyword.ValueText == "union" ||
        typeDecl.Modifiers.Any(m => m.ValueText == "union");

    private static int ComputeCyclomaticComplexity(SyntaxNode method)
    {
        var complexity = 1;
        foreach (var node in method.DescendantNodes(node => node == method || node is not LocalFunctionStatementSyntax))
        {
            switch (node)
            {
                case IfStatementSyntax:
                case WhileStatementSyntax:
                case DoStatementSyntax:
                case ForStatementSyntax:
                case ForEachStatementSyntax:
                case CatchClauseSyntax:
                case ConditionalExpressionSyntax:
                case CaseSwitchLabelSyntax:
                case CasePatternSwitchLabelSyntax:
                case SwitchExpressionArmSyntax:
                    complexity++;
                    break;
                case BinaryExpressionSyntax binary when
                    binary.IsKind(SyntaxKind.LogicalAndExpression) ||
                    binary.IsKind(SyntaxKind.LogicalOrExpression) ||
                    binary.IsKind(SyntaxKind.CoalesceExpression):
                    complexity++;
                    break;
            }
        }

        return complexity;
    }

    private static int ComputeMaxNesting(SyntaxNode method)
    {
        var max = 0;

        void Walk(SyntaxNode node, int depth)
        {
            var nextDepth = depth;
            if (node is IfStatementSyntax or WhileStatementSyntax or DoStatementSyntax or
                ForStatementSyntax or ForEachStatementSyntax or SwitchStatementSyntax or TryStatementSyntax)
            {
                // Avoid double-counting `else if` chains as deeper nesting.
                if (node is not IfStatementSyntax || node.Parent is not ElseClauseSyntax)
                {
                    nextDepth = depth + 1;
                    if (nextDepth > max) max = nextDepth;
                }
            }

            foreach (var child in node.ChildNodes())
            {
                if (child is not LocalFunctionStatementSyntax)
                {
                    Walk(child, nextDepth);
                }
            }
        }

        Walk(method, 0);
        return max;
    }

    private static int CountSloc(string sourceText)
    {
        var sloc = 0;
        var inBlockComment = false;
        using var reader = new StringReader(sourceText);
        while (reader.ReadLine() is string rawLine)
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;
            if (inBlockComment)
            {
                var end = line.IndexOf("*/", StringComparison.Ordinal);
                if (end < 0) continue;
                inBlockComment = false;
                line = line[(end + 2)..].Trim();
                if (line.Length == 0) continue;
            }

            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line.StartsWith("/*", StringComparison.Ordinal))
            {
                var end = line.IndexOf("*/", 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    inBlockComment = true;
                    continue;
                }

                line = line[(end + 2)..].Trim();
                if (line.Length == 0) continue;
            }

            sloc++;
        }

        return sloc;
    }
}
