using Lattice.AI.Runtime.Contracts.Answers;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed record RelationshipAnswerCoverage(
    IReadOnlyList<AnswerImpactChain> ImpactChains,
    IReadOnlyList<AnswerRelationshipGap> UnresolvedRelationshipGaps);

public sealed class RelationshipAnswerCoverageBuilder
{
    private const string NonCausalMovementRuleId = "WC_CHANGE_TO_SAP_MOVEMENT";
    private static readonly WindchillSapRelationshipCatalog Catalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    public RelationshipAnswerCoverage Build(ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var envelopes = context.RelationshipResults.Count > 0
            ? context.RelationshipResults
            : context.RelationshipContext?.RelationshipResults ?? Array.Empty<RelationshipResultEnvelope>();
        var traversals = context.RelationshipTraversals.Count > 0
            ? context.RelationshipTraversals
            : context.RelationshipContext?.RelationshipTraversals ?? Array.Empty<WindchillSapRelationshipTraversalEvidence>();
        var authorizedEvidenceIds = context.Sources.Select(source => source.EvidenceId)
            .Concat(context.Claims.SelectMany(claim => claim.EvidenceIds))
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.EvidenceIds))
            .Concat(context.ApplicationParticipation.SelectMany(item => item.EvidenceIds))
            .Concat(context.SourceEvidencePassages.SelectMany(passage => passage.EvidenceIds))
            .ToHashSet(StringComparer.Ordinal);
        var sourceIdsByEvidence = context.Sources
            .GroupBy(source => source.EvidenceId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.SelectMany(GetSourceIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
        var chains = new List<AnswerImpactChain>();
        var gaps = new List<AnswerRelationshipGap>();

        foreach (var envelope in envelopes)
        {
            if (IsNonCausalMovement(envelope.Relationship.CatalogRuleId, envelope.Relationship.Basis))
            {
                AddGap(
                    gaps,
                    envelope.Source.Application,
                    ResolveTargetApplication(envelope.Relationship.CatalogRuleId, envelope.Targets),
                    "unresolved",
                    "non-causal-transition");
                continue;
            }

            var selectedTargetIds = envelope.RecordResolution.SelectedTargetIds
                .ToHashSet(StringComparer.Ordinal);
            var selectedTargets = envelope.Targets
                .Where(target => selectedTargetIds.Contains(target.CanonicalId))
                .ToDictionary(target => target.CanonicalId, StringComparer.Ordinal);
            var relationshipOnly = traversals.Any(traversal =>
                string.Equals(traversal.RuleId, envelope.Relationship.CatalogRuleId, StringComparison.Ordinal) &&
                string.Equals(traversal.SourceEntityId, envelope.Source.CanonicalId, StringComparison.Ordinal) &&
                traversal.RequestedFieldIds.Count == 0 &&
                string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase) &&
                selectedTargets.Count > 0);
            var relationshipStatus = relationshipOnly && envelope.Completeness.Status == "no-fact"
                ? "complete"
                : envelope.Completeness.Status;
            var edges = new List<AnswerImpactChainEdge>();
            foreach (var structuralEdge in envelope.Traversal.StructuralEdgeReferences)
            {
                if (string.Equals(
                        structuralEdge.SourceEntityId,
                        envelope.Source.CanonicalId,
                        StringComparison.Ordinal) &&
                    selectedTargets.TryGetValue(structuralEdge.TargetEntityId, out var selectedTarget))
                {
                    AddEdge(
                        edges,
                        envelope.Source.Application,
                        envelope.Source.CanonicalId,
                        selectedTarget.Application,
                        selectedTarget.CanonicalId,
                        structuralEdge.RelationshipKind,
                        envelope.Relationship.Basis,
                        relationshipStatus,
                        structuralEdge.EvidenceIds
                            .Concat(envelope.RecordResolution.Candidates
                                .Where(candidate =>
                                    candidate.Disposition == "selected" &&
                                    string.Equals(
                                        candidate.TargetEntityId,
                                        selectedTarget.CanonicalId,
                                        StringComparison.Ordinal))
                                .SelectMany(candidate => candidate.SupportingEvidenceIds))
                            .Concat(envelope.Relationship.PolicyEvidenceIds),
                        authorizedEvidenceIds,
                        sourceIdsByEvidence);
                    continue;
                }

                var materialId = selectedTargetIds.Contains(structuralEdge.SourceEntityId)
                    ? structuralEdge.SourceEntityId
                    : selectedTargetIds.Contains(structuralEdge.TargetEntityId)
                        ? structuralEdge.TargetEntityId
                        : null;
                if (materialId is null)
                    continue;

                var stockMetricId = string.Equals(
                    structuralEdge.SourceEntityId,
                    materialId,
                    StringComparison.Ordinal)
                    ? structuralEdge.TargetEntityId
                    : structuralEdge.SourceEntityId;
                var retrievedFacts = envelope.RetrievedFactIds
                    .Where(reference =>
                        string.Equals(reference.MaterialEntityId, materialId, StringComparison.Ordinal) &&
                        string.Equals(reference.StockMetricEntityId, stockMetricId, StringComparison.Ordinal))
                    .ToArray();
                if (retrievedFacts.Length == 0)
                    continue;

                var relatedFacts = context.EngineeringFacts
                    .Where(fact => retrievedFacts.Any(reference =>
                        string.Equals(reference.FactId, fact.FactId, StringComparison.Ordinal)))
                    .ToArray();
                var evidenceIds = structuralEdge.EvidenceIds
                    .Concat(relatedFacts.SelectMany(fact => fact.EvidenceIds))
                    .Where(authorizedEvidenceIds.Contains)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                if (evidenceIds.Length == 0)
                    continue;

                var material = selectedTargets[materialId];
                var basis = relatedFacts.Length > 0
                    ? string.Join(
                        ",",
                        relatedFacts.Select(fact => fact.SourceAuthority.ToString())
                            .Distinct(StringComparer.Ordinal)
                            .Order(StringComparer.Ordinal))
                    : envelope.Relationship.Basis;
                var status = relatedFacts.Any(fact => fact.Completeness != EngineeringFactCompleteness.Complete)
                    ? "partial"
                    : relationshipStatus;
                edges.Add(new AnswerImpactChainEdge(
                    material.Application,
                    material.CanonicalId,
                    material.Application,
                    stockMetricId,
                    structuralEdge.RelationshipKind,
                    basis,
                    status,
                    evidenceIds,
                    SourceIds(evidenceIds, sourceIdsByEvidence)));
            }

            foreach (var selectedTarget in selectedTargets.Values)
            {
                if (edges.Any(edge =>
                        string.Equals(edge.SourceRecordId, envelope.Source.CanonicalId, StringComparison.Ordinal) &&
                        string.Equals(edge.TargetRecordId, selectedTarget.CanonicalId, StringComparison.Ordinal) &&
                        string.Equals(
                            edge.RelationshipType,
                            envelope.Relationship.CanonicalType,
                            StringComparison.Ordinal)))
                {
                    continue;
                }

                var candidateEvidenceIds = envelope.RecordResolution.Candidates
                    .Where(candidate =>
                        candidate.Disposition == "selected" &&
                        string.Equals(
                            candidate.TargetEntityId,
                            selectedTarget.CanonicalId,
                            StringComparison.Ordinal))
                    .SelectMany(candidate => candidate.SupportingEvidenceIds);
                AddEdge(
                    edges,
                    envelope.Source.Application,
                    envelope.Source.CanonicalId,
                    selectedTarget.Application,
                    selectedTarget.CanonicalId,
                    envelope.Relationship.CanonicalType,
                    envelope.Relationship.Basis,
                    relationshipStatus,
                    candidateEvidenceIds.Concat(envelope.Relationship.PolicyEvidenceIds),
                    authorizedEvidenceIds,
                    sourceIdsByEvidence);
            }

            if (edges.Count > 0)
            {
                var chainStatus = edges.All(edge => edge.Status == "complete")
                    ? "complete"
                    : "partial";
                chains.Add(new AnswerImpactChain(chainStatus, edges));
            }

            if (envelope.Completeness.Status is "ambiguous" or "unresolved" ||
                envelope.Completeness.Status == "no-fact" && !relationshipOnly ||
                envelope.Completeness.Status == "partial" &&
                envelope.Completeness.ReturnedTargetCount < envelope.Completeness.MatchedTargetCount)
            {
                AddGap(
                    gaps,
                    envelope.Source.Application,
                    ResolveTargetApplication(envelope.Relationship.CatalogRuleId, envelope.Targets),
                    envelope.Completeness.Status,
                    ReasonCode(envelope.Completeness.Status));
            }
        }

        foreach (var traversal in traversals)
        {
            if (IsNonCausalMovement(traversal.RuleId, traversal.RelationshipBasis))
            {
                AddGap(
                    gaps,
                    traversal.SourceApplication,
                    traversal.TargetApplication,
                    "unresolved",
                    "non-causal-transition");
            }
            else if (!string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase))
            {
                AddGap(
                    gaps,
                    traversal.SourceApplication,
                    traversal.TargetApplication,
                    traversal.ResolutionStatus,
                    ReasonCode(traversal.ResolutionStatus));
            }
        }

        return new RelationshipAnswerCoverage(
            chains.AsReadOnly(),
            gaps.AsReadOnly());
    }

    private static void AddEdge(
        ICollection<AnswerImpactChainEdge> edges,
        string sourceApplication,
        string sourceRecordId,
        string targetApplication,
        string targetRecordId,
        string relationshipKind,
        string basis,
        string status,
        IEnumerable<string> evidenceIds,
        IReadOnlySet<string> authorizedEvidenceIds,
        IReadOnlyDictionary<string, string[]> sourceIdsByEvidence)
    {
        var authorizedIds = evidenceIds
            .Where(authorizedEvidenceIds.Contains)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (authorizedIds.Length == 0)
            return;

        edges.Add(new AnswerImpactChainEdge(
            sourceApplication,
            sourceRecordId,
            targetApplication,
            targetRecordId,
            relationshipKind,
            basis,
            status,
            authorizedIds,
            SourceIds(authorizedIds, sourceIdsByEvidence)));
    }

    private static string[] SourceIds(
        IEnumerable<string> evidenceIds,
        IReadOnlyDictionary<string, string[]> sourceIdsByEvidence) =>
        evidenceIds
            .Where(sourceIdsByEvidence.ContainsKey)
            .SelectMany(evidenceId => sourceIdsByEvidence[evidenceId])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> GetSourceIds(EvidenceSourceReference source)
    {
        if (!string.IsNullOrWhiteSpace(source.CitationId))
            yield return source.CitationId;
        if (!string.IsNullOrWhiteSpace(source.ProvenanceId))
            yield return source.ProvenanceId;
        if (!string.IsNullOrWhiteSpace(source.RecordId))
            yield return source.RecordId;
        if (!string.IsNullOrWhiteSpace(source.EvidenceId))
            yield return source.EvidenceId;
    }

    private static bool IsNonCausalMovement(string ruleId, string basis) =>
        string.Equals(ruleId, NonCausalMovementRuleId, StringComparison.Ordinal) ||
        string.Equals(basis, "non-causal", StringComparison.OrdinalIgnoreCase);

    private static string ResolveTargetApplication(
        string ruleId,
        IReadOnlyList<RelationshipEntityReference> targets)
    {
        var targetApplication = targets.FirstOrDefault()?.Application;
        if (!string.IsNullOrWhiteSpace(targetApplication))
            return targetApplication;

        return Catalog.Rules
            .FirstOrDefault(rule => string.Equals(rule.RuleId, ruleId, StringComparison.Ordinal))
            ?.TargetApplication ?? "unknown";
    }

    private static string ReasonCode(string status) =>
        status.ToLowerInvariant() switch
        {
            "ambiguous" => "relationship-ambiguous",
            "unresolved" => "relationship-unresolved",
            "no-fact" => "relationship-facts-unavailable",
            "partial" => "relationship-evidence-partial",
            _ => "relationship-not-resolved"
        };

    private static void AddGap(
        ICollection<AnswerRelationshipGap> gaps,
        string sourceApplication,
        string targetApplication,
        string status,
        string reasonCode)
    {
        if (string.IsNullOrWhiteSpace(sourceApplication) ||
            string.IsNullOrWhiteSpace(targetApplication) ||
            gaps.Any(gap =>
                string.Equals(gap.SourceApplication, sourceApplication, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(gap.TargetApplication, targetApplication, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(gap.Status, status, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(gap.ReasonCode, reasonCode, StringComparison.Ordinal)))
        {
            return;
        }

        gaps.Add(new AnswerRelationshipGap(sourceApplication, targetApplication, status, reasonCode));
    }
}
