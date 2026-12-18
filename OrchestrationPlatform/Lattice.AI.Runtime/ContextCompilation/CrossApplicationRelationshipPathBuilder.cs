using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class CrossApplicationRelationshipPathBuilder
{
    private static readonly HashSet<string> SupportedApplications = new(StringComparer.OrdinalIgnoreCase)
    {
        "configit",
        "sap",
        "codebeamer"
    };

    public IReadOnlyList<CrossApplicationRelationshipPath> Build(
        QuestionWorkloadPlan workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(workload);
        ArgumentNullException.ThrowIfNull(context);

        if (!workload.RequiresRelationshipTraversal ||
            context.FactEvidenceSnapshotRevision is not >= 0)
        {
            return [];
        }

        var applications = workload.SourceApplications
            .Where(application => !string.IsNullOrWhiteSpace(application))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var endpoints = applications
            .Where(application => !string.Equals(application, "windchill", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (applications.Length != 3 ||
            !applications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            endpoints.Length != 2 ||
            endpoints.Any(application => !SupportedApplications.Contains(application)))
        {
            return [];
        }

        var mappingsByApplication = endpoints.ToDictionary(
            application => application,
            application => GetValidatedMappings(application, context),
            StringComparer.OrdinalIgnoreCase);
        var sourceApplication = endpoints[0];
        var targetApplication = endpoints[1];
        var paths = new List<CrossApplicationRelationshipPath>();
        foreach (var source in mappingsByApplication[sourceApplication])
        {
            foreach (var target in mappingsByApplication[targetApplication])
            {
                if (!string.Equals(source.WindchillEntityId, target.WindchillEntityId, StringComparison.Ordinal) ||
                    !string.Equals(source.InvestigationId, target.InvestigationId, StringComparison.Ordinal) ||
                    source.SnapshotRevision != target.SnapshotRevision)
                {
                    continue;
                }

                paths.Add(new CrossApplicationRelationshipPath(
                    sourceApplication,
                    source.ApplicationEntityId,
                    targetApplication,
                    target.ApplicationEntityId,
                    source.WindchillEntityId,
                    [
                        new CrossApplicationRelationshipPathStep(
                            source.RuleId,
                            "reverse",
                            source.EvidenceIds,
                            source.CitationIds),
                        new CrossApplicationRelationshipPathStep(
                            target.RuleId,
                            "forward",
                            target.EvidenceIds,
                            target.CitationIds)
                    ]));
            }
        }

        return paths.AsReadOnly();
    }

    private static IReadOnlyList<ValidatedMapping> GetValidatedMappings(
        string application,
        ContextPackage context)
    {
        IEnumerable<ValidatedMapping> mappings = application.ToLowerInvariant() switch
        {
            "sap" => context.RelationshipContext?.Rules
                .Where(rule => rule.ResolutionStatus == "resolved" || rule.ResolutionStatus == "ambiguous")
                .SelectMany(rule => rule.Mappings)
                .Select(mapping => new ValidatedMapping(
                    "sap",
                    mapping.SourceEntityId,
                    mapping.TargetEntityId,
                    mapping.RuleId,
                    mapping.EvidenceIds,
                    mapping.CitationIds,
                    mapping.InvestigationId,
                    mapping.SnapshotRevision,
                    mapping.AuthorizationDecisionId,
                    mapping.RequestId,
                    mapping.TraceId)) ?? [],
            "configit" => GetConfigitMappings(context),
            "codebeamer" => GetCodebeamerMappings(context),
            _ => []
        };

        return mappings
            .Where(mapping =>
                string.Equals(mapping.Application, application, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(mapping.WindchillEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.ApplicationEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.RuleId) &&
                mapping.EvidenceIds.Count > 0 &&
                mapping.EvidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.CitationIds.Count > 0 &&
                mapping.CitationIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                string.Equals(mapping.InvestigationId, context.InvestigationId, StringComparison.Ordinal) &&
                mapping.SnapshotRevision == context.FactEvidenceSnapshotRevision &&
                string.Equals(mapping.AuthorizationDecisionId, context.AuthorizationDecisionId, StringComparison.Ordinal) &&
                string.Equals(mapping.RequestId, context.RequestContext.RequestId, StringComparison.Ordinal) &&
                string.Equals(mapping.TraceId, context.RequestContext.TraceId, StringComparison.Ordinal))
            .ToArray();
    }

    private static IEnumerable<ValidatedMapping> GetConfigitMappings(ContextPackage context)
    {
        var relationshipContext = context.WindchillConfigitRelationshipContext;
        if (relationshipContext?.Resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            !IsBoundResolution(
                relationshipContext.Resolution.InvestigationId,
                relationshipContext.Resolution.SnapshotRevision,
                relationshipContext.Resolution.AuthorizationDecisionId,
                relationshipContext.Resolution.RequestId,
                relationshipContext.Resolution.TraceId,
                context))
        {
            return [];
        }

        return relationshipContext.Mappings.Select(mapping => new ValidatedMapping(
            "configit",
            mapping.SourceEntityId,
            mapping.TargetEntityId,
            mapping.RuleId,
            mapping.EvidenceIds,
            mapping.CitationIds,
            mapping.InvestigationId,
            mapping.SnapshotRevision,
            mapping.AuthorizationDecisionId,
            mapping.RequestId,
            mapping.TraceId));
    }

    private static IEnumerable<ValidatedMapping> GetCodebeamerMappings(ContextPackage context)
    {
        var relationshipContext = context.WindchillCodebeamerRelationshipContext;
        if (relationshipContext?.Resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            !IsBoundResolution(
                relationshipContext.Resolution.InvestigationId,
                relationshipContext.Resolution.SnapshotRevision,
                relationshipContext.Resolution.AuthorizationDecisionId,
                relationshipContext.Resolution.RequestId,
                relationshipContext.Resolution.TraceId,
                context))
        {
            return [];
        }

        return relationshipContext.Mappings.Select(mapping => new ValidatedMapping(
            "codebeamer",
            mapping.SourceEntityId,
            mapping.TargetEntityId,
            mapping.RuleId,
            mapping.EvidenceIds,
            mapping.CitationIds,
            mapping.InvestigationId,
            mapping.SnapshotRevision,
            mapping.AuthorizationDecisionId,
            mapping.RequestId,
            mapping.TraceId));
    }

    private static bool IsBoundResolution(
        string? investigationId,
        int? snapshotRevision,
        string? authorizationDecisionId,
        string? requestId,
        string? traceId,
        ContextPackage context) =>
        string.Equals(investigationId, context.InvestigationId, StringComparison.Ordinal) &&
        snapshotRevision == context.FactEvidenceSnapshotRevision &&
        string.Equals(authorizationDecisionId, context.AuthorizationDecisionId, StringComparison.Ordinal) &&
        string.Equals(requestId, context.RequestContext.RequestId, StringComparison.Ordinal) &&
        string.Equals(traceId, context.RequestContext.TraceId, StringComparison.Ordinal);

    private sealed record ValidatedMapping(
        string Application,
        string WindchillEntityId,
        string ApplicationEntityId,
        string RuleId,
        IReadOnlyList<string> EvidenceIds,
        IReadOnlyList<string> CitationIds,
        string? InvestigationId,
        int? SnapshotRevision,
        string? AuthorizationDecisionId,
        string? RequestId,
        string? TraceId);
}
