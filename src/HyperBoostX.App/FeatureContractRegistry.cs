using HyperBoostX.Core;

namespace HyperBoostX.App;

/// <summary>
/// Machine-readable route contract inventory. A contract records what the current
/// source claims and where its evidence must come from; it does not promote a route
/// to Implemented without provider and behavioral evidence.
/// </summary>
public static class FeatureContractRegistry
{
    private static readonly IReadOnlyList<FeatureContract> Contracts = Build();
    public static IReadOnlyList<FeatureContract> All => Contracts;

    public static FeatureContract For(string routeName) =>
        Contracts.First(contract => string.Equals(contract.RouteName, routeName, StringComparison.Ordinal));

    public static IReadOnlyList<SubfeatureContract> GapsFor(string routeName) =>
        For(routeName).Subfeatures.Where(subfeature =>
            subfeature.Evidence.TestIds.Count == 0 ||
            string.IsNullOrWhiteSpace(subfeature.Provider) ||
            string.IsNullOrWhiteSpace(subfeature.Command) ||
            string.IsNullOrWhiteSpace(subfeature.Verification)).ToArray();

    private static IReadOnlyList<FeatureContract> Build()
    {
        var contracts = new List<FeatureContract>(FeatureRouteCatalog.All.Count);
        foreach (var route in FeatureRouteCatalog.All)
        {
            var binding = FeatureRouteCatalog.BindingFor(route.Name);
            var support = binding.Support switch
            {
                RouteSupport.Implemented => FeatureSupport.Implemented,
                RouteSupport.Limited => FeatureSupport.Limited,
                _ => FeatureSupport.Unsupported
            };
            var readOnly = !string.Equals(route.Kind, "apply", StringComparison.OrdinalIgnoreCase);
            var testIds = support == FeatureSupport.Limited
                ? Array.Empty<string>()
                : new[] { "ShellTests.EveryNavigationPageHasItsExpectedCommands", "RenderTests.AllPagesRenderWithoutBindingErrors" };
            var evidence = new FeatureEvidence(
                "Provider-specific behavioral test required; route rendering alone is insufficient.",
                testIds,
                "docs/FEATURE_ACCEPTANCE_MATRIX.md");
            var subfeatures = route.Features.Select((name, index) => new SubfeatureContract(
                $"{route.FeatureId}.{FeatureRouteCatalog.Slug(name)}-{index + 1:000}",
                name,
                binding.Surface,
                route.Action,
                readOnly,
                null,
                readOnly ? "User" : "Explicit approval; elevation if provider requires it",
                "Windows 10/11; provider availability must be observed at runtime",
                evidence.VerificationMethod,
                readOnly ? "No mutation; preserve unavailable/unsupported state" : "ActionEngine journal and conflict-aware rollback",
                evidence,
                support)).ToArray();
            contracts.Add(new FeatureContract(
                route.FeatureId,
                route.Name,
                $"{binding.Surface} workspace",
                support,
                subfeatures,
                binding.Detail,
                evidence));
        }
        return contracts.AsReadOnly();
    }
}
