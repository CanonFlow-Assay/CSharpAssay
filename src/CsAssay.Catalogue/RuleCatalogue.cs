using System.Collections.Immutable;
using CsAssay.Domain;

namespace CsAssay.Catalogue;

public static class RuleCatalogue
{
    private const string DocsRoot = "docs/rules/";
    private const string DocumentationUrlRoot =
        "https://github.com/CanonFlow-Assay/CSharpAssay/blob/main/";
    private const string NativePositive = "specimens/Native.Good/";
    private const string NativeNegative = "specimens/Native.Bad/";

    private static readonly ImmutableHashSet<string> AdmittedRuleIds =
        ImmutableHashSet.Create(
            StringComparer.Ordinal,
            RuleIds.UnauthorizedSuppression,
            RuleIds.NullableDisabled,
            RuleIds.NullForgiving,
            RuleIds.NullValueIntroduction,
            RuleIds.NullableCoreContract,
            RuleIds.MutableSetter,
            RuleIds.MutableCollectionExposure);

    public static ImmutableArray<RuleRecord> All { get; } =
    [
        Rule(
            RuleIds.UnauthorizedSuppression,
            "CSharpAssay suppression must be authorized",
            RuleCategory.Policy,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "syntax, suppressed diagnostics, and reviewed policy",
            "pragma or SuppressMessage targeting a CSharpAssay diagnostic",
            "Only fingerprinted grants with owner, reason, and expiry are accepted."),
        Rule(
            RuleIds.NullableDisabled,
            "Nullable analysis must remain enabled",
            RuleCategory.Nullability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "parse options, compilation options, and nullable directives",
            "#nullable disable directive or disabled project nullable context",
            "Boundary-scoped policy may exclude non-core code; exclusions remain evidence."),
        Rule(
            RuleIds.NullForgiving,
            "Null-forgiving operators must not erase compiler evidence",
            RuleCategory.Nullability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "suppress-nullable-warning syntax and configured core boundary",
            "postfix null-forgiving operator",
            "Boundary conversion code must prove or explicitly model the value; ! is not an assertion."),
        Rule(
            RuleIds.NullValueIntroduction,
            "Core code must not introduce a null value",
            RuleCategory.Nullability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "null/default operations and configured core boundary",
            "null literal or reference-typed default value used as data",
            "Null pattern checks are allowed only to convert boundary input into an explicit domain type."),
        Rule(
            RuleIds.NullableCoreContract,
            "Core public contracts must not expose nullable values",
            RuleCategory.Nullability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "public symbol nullability and configured core boundary",
            "nullable return, parameter, property, field, event, or nested type argument",
            "Interop contracts belong in the shell and must convert once at the boundary."),
        Rule(
            RuleIds.MutableSetter,
            "Immutable data must not expose a mutable setter",
            RuleCategory.Immutability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "property and containing-type symbols",
            "public set accessor on a public record",
            "A reviewed framework boundary may be excluded by policy."),
        Rule(
            RuleIds.MutableCollectionExposure,
            "Immutable carriers must not expose known mutable collections",
            RuleCategory.Immutability,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "property type metadata identity",
            "public record property exposing a known mutable collection interface or type",
            "A reviewed framework boundary may be excluded by policy."),
        Rule(
            RuleIds.MutableShellLeakage,
            "Mutable shell state should not leak through public contracts",
            RuleCategory.Immutability,
            RuleCertainty.Contextual,
            RuleDisposition.Advise,
            "public ordinary-class contracts and known mutable collection identities",
            "public property or return type exposes a known mutable collection outside an immutable carrier",
            "Advisory only; framework and ownership context must be adjudicated before enforcement."),
        Rule(
            RuleIds.SwallowedException,
            "Exceptions must not be silently swallowed",
            RuleCategory.Effects,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "catch-clause syntax and operation shape",
            "empty catch block",
            "Intentional handling must have an observable operation or an authorized suppression."),
        Rule(
            RuleIds.CoreBoundaryException,
            "Expected core failures should use an explicit outcome",
            RuleCategory.Effects,
            RuleCertainty.Contextual,
            RuleDisposition.Advise,
            "explicit throw operation and owning public method",
            "public method explicitly throws a constructed exception",
            "Advisory only; policy boundaries and expected-versus-exceptional failure semantics require review."),
        Rule(
            RuleIds.AmbientCoreInput,
            "Pass ambient inputs into the functional core",
            RuleCategory.Effects,
            RuleCertainty.Deterministic,
            RuleDisposition.Advise,
            "declared core boundaries and resolved framework member symbols",
            "direct access to a system clock, generated GUID, environment variable, or shared random source",
            "Review where the shell captures the input and how the core receives it."),
        Rule(
            RuleIds.DirectCoreIo,
            "Perform direct I/O in the shell",
            RuleCategory.Effects,
            RuleCertainty.Deterministic,
            RuleDisposition.Advise,
            "declared core boundaries and resolved framework member symbols",
            "direct calls to selected file, directory, console, or HTTP APIs in the core",
            "Review the boundary that reads, writes, or sends the data."),
        Rule(
            RuleIds.FunctionCandidate,
            "Behavior-only types may be replaceable by functions or patterns",
            RuleCategory.Functions,
            RuleCertainty.Heuristic,
            RuleDisposition.Advise,
            "type shape, member count, and conventional strategy/visitor/builder names",
            "restricted behavior-only strategy, visitor, or builder shape",
            "Style guidance never blocks and may be ignored when identity, DI, tooling, or framework contracts justify the type."),
        Rule(
            RuleIds.LoopPipelineOpportunity,
            "Simple accumulation loops may be clearer as pipelines",
            RuleCategory.Functions,
            RuleCertainty.Heuristic,
            RuleDisposition.Advise,
            "foreach syntax and restricted Add/conditional-Add body shape",
            "simple projection or filter accumulation loop",
            "Style guidance never blocks; retain loops when allocation, debugging, ordering, or performance evidence favors them."),
        Rule(
            RuleIds.PrimitiveObsession,
            "Configured domain concepts should use their declared types",
            RuleCategory.DomainModeling,
            RuleCertainty.Contextual,
            RuleDisposition.Advise,
            "policy domain-primitive glossary, parameter symbols, and primitive metadata identity",
            "parameter name matches a configured domain concept but uses a raw primitive",
            "No finding exists without an explicit glossary entry; advisory findings require domain-owner adjudication."),
        Rule(
            RuleIds.StateFlags,
            "Multiple state flags may hide an explicit state model",
            RuleCategory.DomainModeling,
            RuleCertainty.Heuristic,
            RuleDisposition.Advise,
            "named-type instance field and property symbols",
            "type owns two or more boolean state members",
            "Style guidance never blocks; independent capabilities and framework-bound flags are valid counterexamples."),
        Rule(
            RuleIds.AsyncVoid,
            "Async methods must return an awaitable",
            RuleCategory.Async,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "method symbols and event-handler signature",
            "async void outside a recognized event handler",
            "Recognized event handlers are exempt."),
        Rule(
            RuleIds.BlockingAsync,
            "Async flow must not block on an awaitable",
            RuleCategory.Async,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "operation symbols and Task, ValueTask, and awaiter metadata identities",
            "Task.Wait(), task or value-task Result, or direct GetResult() on a task or value-task awaiter",
            "No automatic suppression is granted for alleged hot paths."),
        Rule(
            RuleIds.ExtensibleClosedHierarchy,
            "Configured closed hierarchies must reject external derivation",
            RuleCategory.Union,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "configured metadata identity and constructor symbols",
            "externally accessible constructor on a configured closed record base",
            "The type must be declared in csassay_closed_types or .csassay.json."),
        Rule(
            RuleIds.IncompleteClosedHierarchySwitch,
            "Configured closed hierarchy switches must handle every known case",
            RuleCategory.Union,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "semantic switch model and direct-derived-type symbols",
            "switch over a configured closed hierarchy with an omitted direct case",
            "Only the restricted direct-case model is evaluated."),
        Rule(
            RuleIds.NativeUnionDiscard,
            "Native union switches should not hide new cases behind a catch-all",
            RuleCategory.Union,
            RuleCertainty.Deterministic,
            RuleDisposition.Block,
            "native union symbol identity and semantic switch model",
            "discard/default, var, object or non-null catch-all pattern on a native union switch",
            ".NET 11 native unions; unavailable toolchains produce missing evidence.",
            [EffectiveProfile.Native])
    ];

    public static Presence<RuleRecord> Find(string id)
    {
        foreach (var rule in All)
        {
            if (string.Equals(rule.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return Presence.Of(rule);
            }
        }

        return Presence.Missing<RuleRecord>();
    }

    public static string DocumentationUrl(RuleRecord rule) =>
        DocumentationUrlRoot + rule.Documentation;

    private static RuleRecord Rule(
        string id,
        string title,
        RuleCategory category,
        RuleCertainty certainty,
        RuleDisposition disposition,
        string evidence,
        string mechanism,
        string suppression) =>
        Rule(
            id,
            title,
            category,
            certainty,
            disposition,
            evidence,
            mechanism,
            suppression,
            [EffectiveProfile.Native]);

    private static RuleRecord Rule(
        string id,
        string title,
        RuleCategory category,
        RuleCertainty certainty,
        RuleDisposition disposition,
        string evidence,
        string mechanism,
        string suppression,
        ImmutableArray<EffectiveProfile> profiles) =>
        new(
            Id: id,
            Title: title,
            Category: category,
            Status: AdmittedRuleIds.Contains(id)
                ? RuleStatus.Admitted
                : RuleStatus.Prototype,
            Certainty: certainty,
            Disposition: disposition,
            Profiles: profiles,
            RequiredEvidence: evidence,
            Mechanism: mechanism,
            SuppressionPolicy: suppression,
            PositiveSpecimen: NativePositive + id,
            NegativeSpecimen: NativeNegative + id,
            Documentation: DocsRoot + id + ".md",
            DelegatedTo: Presence.Missing<string>());
}
