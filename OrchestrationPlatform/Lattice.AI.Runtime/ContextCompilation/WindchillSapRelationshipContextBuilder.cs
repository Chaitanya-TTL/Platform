using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class WindchillSapRelationshipContextBuilder
{
    private static readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog CanonicalCatalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    private readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog _catalog;

    public WindchillSapRelationshipContextBuilder()
        : this(CanonicalCatalog)
    {
    }

    internal WindchillSapRelationshipContextBuilder(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog catalog)
    {
        _catalog = catalog;
    }

    public bool HasSelectedRules(QuestionWorkloadPlan? workload) =>
        workload is not null && GetSelectedRules(workload).Any();

    public WindchillSapRelationshipContextBlock? Build(
        QuestionWorkloadPlan? workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (workload is null)
        {
            return null;
        }

        var packageEvidenceIds = GetPackageEvidenceIds(context);
        var packageCitationIds = GetPackageCitationIds(context);
        var relationshipResolution = ValidateRelationshipResolution(
            context.RelationshipResolution,
            workload,
            context);
        var sapRelationshipResolution = context.WindchillSapRelationshipResolution;
        var rules = GetSelectedRules(workload)
            .Select(rule =>
                BuildRuleContext(
                    rule,
                    context,
                    packageEvidenceIds,
                    packageCitationIds,
                    sapRelationshipResolution,
                    relationshipResolution))
            .ToArray();
        var traversals = context.RelationshipTraversals
            .Select(traversal => BuildTraversalContext(
                traversal,
                workload,
                context,
                packageEvidenceIds,
                packageCitationIds,
                rules,
                relationshipResolution))
            .Where(traversal => traversal is not null)
            .Cast<WindchillSapRelationshipTraversalEvidence>()
            .ToArray();
        var relationshipResults = (context.RelationshipResults ?? Array.Empty<RelationshipResultEnvelope>())
            .Select(result => ValidateRelationshipResult(
                result,
                workload,
                context,
                packageEvidenceIds,
                packageCitationIds))
            .Where(result => result is not null)
            .Cast<RelationshipResultEnvelope>()
            .ToArray();
        return rules.Length == 0 &&
               traversals.Length == 0 &&
               relationshipResults.Length == 0 &&
               relationshipResolution is null
            ? null
            : new WindchillSapRelationshipContextBlock(
                _catalog.Version,
                Array.AsReadOnly(rules))
            {
                RelationshipTraversals = Array.AsReadOnly(traversals),
                RelationshipResults = Array.AsReadOnly(relationshipResults),
                RelationshipResolution = relationshipResolution
            };
    }

    private RelationshipResolutionResult? ValidateRelationshipResolution(
        RelationshipResolutionResult? result,
        QuestionWorkloadPlan workload,
        ContextPackage context)
    {
        if (result is null)
        {
            return null;
        }

        var source = result.Source;
        var relationship = result.Relationship;
        var resolution = result.RecordResolution;
        var binding = result.Binding;
        if (result.ContractVersion != "1.0" ||
            source is null ||
            relationship is null ||
            resolution is null ||
            binding is null ||
            result.Targets is null ||
            string.IsNullOrWhiteSpace(source.Application) ||
            string.IsNullOrWhiteSpace(source.CanonicalKind) ||
            string.IsNullOrWhiteSpace(source.CanonicalId) ||
            string.IsNullOrWhiteSpace(relationship.CanonicalType) ||
            string.IsNullOrWhiteSpace(relationship.Direction) ||
            string.IsNullOrWhiteSpace(relationship.CatalogRuleId) ||
            string.IsNullOrWhiteSpace(relationship.CatalogVersion) ||
            string.IsNullOrWhiteSpace(relationship.Basis) ||
            string.IsNullOrWhiteSpace(resolution.Method) ||
            string.IsNullOrWhiteSpace(resolution.PolicyVersion) ||
            string.IsNullOrWhiteSpace(binding.InvestigationId) ||
            binding.SnapshotRevision < 0 ||
            string.IsNullOrWhiteSpace(binding.SourceVersion) ||
            string.IsNullOrWhiteSpace(binding.OntologyVersion) ||
            string.IsNullOrWhiteSpace(binding.AuthorizationDecisionId) ||
            string.IsNullOrWhiteSpace(binding.RequestId) ||
            string.IsNullOrWhiteSpace(binding.TraceId) ||
            !string.Equals(binding.InvestigationId, context.InvestigationId, StringComparison.Ordinal) ||
            !string.Equals(binding.AuthorizationDecisionId, context.AuthorizationDecisionId, StringComparison.Ordinal) ||
            !string.Equals(binding.RequestId, context.RequestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(binding.TraceId, context.RequestContext.TraceId, StringComparison.Ordinal) ||
            !string.Equals(source.CanonicalId, context.Subject?.CanonicalId, StringComparison.Ordinal) ||
            !ContainsApplication(workload.SourceApplications, source.Application))
        {
            return null;
        }

        var rule = _catalog.Rules.FirstOrDefault(candidate =>
            string.Equals(candidate.RuleId, relationship.CatalogRuleId, StringComparison.Ordinal) &&
            candidate.JoinEligible);
        if (rule is null ||
            !string.Equals(relationship.CatalogVersion, _catalog.Version, StringComparison.Ordinal) ||
            !string.Equals(relationship.CanonicalType, rule.RelationshipKind, StringComparison.Ordinal) ||
            !string.Equals(relationship.Direction, rule.Direction, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(relationship.Basis, rule.RelationshipBasis, StringComparison.Ordinal) ||
            !string.Equals(source.Application, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !rule.SourceKinds.Contains(source.CanonicalKind, StringComparer.OrdinalIgnoreCase) ||
            !ContainsApplication(workload.SourceApplications, rule.TargetApplication) ||
            !string.Equals(result.Status, resolution.Status, StringComparison.Ordinal))
        {
            return null;
        }

        var targetKinds = rule.Resolution?.TargetCanonicalKinds ?? rule.TargetKinds;
        if (result.Targets.Any(target =>
                target is null ||
                !string.Equals(target.Application, rule.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(target.CanonicalId) ||
                !targetKinds.Contains(target.CanonicalKind, StringComparer.OrdinalIgnoreCase)) ||
            result.Targets.Select(target => target.CanonicalId).Distinct(StringComparer.Ordinal).Count() != result.Targets.Count ||
            !result.Targets.Select(target => target.CanonicalId)
                .SequenceEqual(result.Targets.Select(target => target.CanonicalId).Order(StringComparer.Ordinal)) ||
            resolution.SelectedTargetIds is null ||
            resolution.SelectedTargetIds.Any(string.IsNullOrWhiteSpace) ||
            resolution.SelectedTargetIds.Distinct(StringComparer.Ordinal).Count() != resolution.SelectedTargetIds.Count ||
            !resolution.SelectedTargetIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(result.Targets.Select(target => target.CanonicalId)) ||
            resolution.Candidates is null ||
            resolution.MatchFields is null ||
            resolution.MatchFields.Any(field =>
                field is null ||
                string.IsNullOrWhiteSpace(field.SourceProperty) ||
                string.IsNullOrWhiteSpace(field.TargetProperty)) ||
            !double.IsFinite(resolution.Score ?? 0) ||
            result.Status switch
            {
                "resolved" => result.Targets.Count == 0 ||
                              resolution.AmbiguityStatus != "not-ambiguous",
                "ambiguous" => result.Targets.Count != 0 ||
                               resolution.AmbiguityStatus != "ambiguous",
                "not-found" => result.Targets.Count != 0 ||
                               resolution.AmbiguityStatus != "not-ambiguous",
                _ => true
            })
        {
            return null;
        }

        return result;
    }

    private RelationshipResultEnvelope? ValidateRelationshipResult(
        RelationshipResultEnvelope? result,
        QuestionWorkloadPlan workload,
        ContextPackage context,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds)
    {
        if (result?.Source is not { } source ||
            result.Relationship is not { } relationship ||
            result.RecordResolution is not { } resolution ||
            result.Traversal is not { } traversal ||
            result.Completeness is not { } completeness ||
            result.Targets is null ||
            result.RetrievedFactIds is null ||
            string.IsNullOrWhiteSpace(source.Application) ||
            string.IsNullOrWhiteSpace(source.CanonicalKind) ||
            string.IsNullOrWhiteSpace(source.CanonicalId) ||
            string.IsNullOrWhiteSpace(relationship.CanonicalType) ||
            string.IsNullOrWhiteSpace(relationship.Direction) ||
            string.IsNullOrWhiteSpace(relationship.CatalogRuleId) ||
            string.IsNullOrWhiteSpace(relationship.CatalogVersion) ||
            string.IsNullOrWhiteSpace(relationship.Basis) ||
            string.IsNullOrWhiteSpace(resolution.Method) ||
            string.IsNullOrWhiteSpace(resolution.PolicyVersion) ||
            string.IsNullOrWhiteSpace(traversal.PathTemplateId) ||
            string.IsNullOrWhiteSpace(traversal.InvestigationId) ||
            string.IsNullOrWhiteSpace(traversal.AuthorizationDecisionId) ||
            traversal.SnapshotRevision < 0 ||
            !double.IsFinite(result.EnvelopeConstructionDurationMs) ||
            result.EnvelopeConstructionDurationMs < 0 ||
            !string.Equals(traversal.InvestigationId, context.InvestigationId, StringComparison.Ordinal) ||
            !string.Equals(traversal.AuthorizationDecisionId, context.AuthorizationDecisionId, StringComparison.Ordinal))
        {
            return null;
        }

        var rule = _catalog.Rules.FirstOrDefault(candidate =>
            string.Equals(candidate.RuleId, relationship.CatalogRuleId, StringComparison.Ordinal) &&
            candidate.JoinEligible);
        var relationshipOnly =
            workload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            workload.FieldIds.Count == 0;
        if (rule is null ||
            !string.Equals(relationship.CatalogVersion, _catalog.Version, StringComparison.Ordinal) ||
            !string.Equals(relationship.CanonicalType, rule.RelationshipKind, StringComparison.Ordinal) ||
            !string.Equals(relationship.Direction, rule.Direction, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(relationship.Basis, rule.RelationshipBasis, StringComparison.Ordinal) ||
            !string.Equals(source.Application, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !rule.SourceKinds.Contains(source.CanonicalKind, StringComparer.OrdinalIgnoreCase) ||
            !ContainsApplication(workload.SourceApplications, rule.SourceApplication) ||
            !ContainsApplication(workload.SourceApplications, rule.TargetApplication) ||
            (!relationshipOnly && !workload.FieldIds.Any(fieldId =>
                _catalog.Rules.Any(workloadRule =>
                    workloadRule.FactualFieldIds.Contains(fieldId, StringComparer.Ordinal)))))
        {
            return null;
        }

        var targetKinds = rule.Resolution?.TargetCanonicalKinds ?? rule.TargetKinds;
        if (result.Targets.Any(target =>
                target is null ||
                !string.Equals(target.Application, rule.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(target.CanonicalId) ||
                string.IsNullOrWhiteSpace(target.CanonicalKind) ||
                !targetKinds.Contains(target.CanonicalKind, StringComparer.OrdinalIgnoreCase)) ||
            result.Targets.Select(target => target.CanonicalId).Distinct(StringComparer.Ordinal).Count() != result.Targets.Count ||
            resolution.SelectedTargetIds is null ||
            resolution.SelectedTargetIds.Any(string.IsNullOrWhiteSpace) ||
            resolution.SelectedTargetIds.Distinct(StringComparer.Ordinal).Count() != resolution.SelectedTargetIds.Count ||
            !resolution.SelectedTargetIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(result.Targets.Select(target => target.CanonicalId)) ||
            resolution.Candidates is null ||
            resolution.MatchFields is null ||
            resolution.MatchFields.Any(field =>
                field is null ||
                string.IsNullOrWhiteSpace(field.SourceProperty) ||
                string.IsNullOrWhiteSpace(field.TargetProperty)) ||
            !double.IsFinite(resolution.Score ?? 0) ||
            (resolution.Score is { } score && !double.IsFinite(score)) ||
            !IsKnownAmbiguityStatus(resolution.AmbiguityStatus) ||
            resolution.Candidates.Any(candidate =>
                candidate is null ||
                string.IsNullOrWhiteSpace(candidate.TargetEntityId) ||
                !IsKnownCandidateDisposition(candidate.Disposition) ||
                (candidate.Score is { } candidateScore && !double.IsFinite(candidateScore)) ||
                candidate.SupportingEvidenceIds is null ||
                candidate.SupportingEvidenceIds.Any(string.IsNullOrWhiteSpace) ||
                candidate.SupportingEvidenceIds.Any(id => !packageEvidenceIds.Contains(id)) ||
                (candidate.MatchedFieldPair is { } pair &&
                 (string.IsNullOrWhiteSpace(pair.SourceProperty) ||
                  string.IsNullOrWhiteSpace(pair.TargetProperty))) ||
                (candidate.Disposition == "selected" &&
                 !resolution.SelectedTargetIds.Contains(candidate.TargetEntityId, StringComparer.Ordinal))) ||
            resolution.Candidates.Select(candidate => candidate.TargetEntityId)
                .Distinct(StringComparer.Ordinal).Count() != resolution.Candidates.Count ||
            resolution.MatchFields.Any(field => !resolution.Candidates.Any(candidate =>
                candidate.MatchedFieldPair == field)))
        {
            return null;
        }

        if (relationship.PolicyEvidenceIds is null ||
            relationship.PolicyEvidenceIds.Any(string.IsNullOrWhiteSpace) ||
            relationship.PolicyEvidenceIds.Any(id => !packageEvidenceIds.Contains(id)) ||
            !IsValidCompleteness(completeness, resolution, result.Targets, result.RetrievedFactIds))
        {
            return null;
        }

        var edgeReferences = traversal.StructuralEdgeReferences;
        var stockMetricChildIds = traversal.StockMetricChildIds;
        var targetIds = result.Targets.Select(target => target.CanonicalId).ToHashSet(StringComparer.Ordinal);
        if (edgeReferences is null ||
            stockMetricChildIds is null ||
            stockMetricChildIds.Any(string.IsNullOrWhiteSpace) ||
            stockMetricChildIds.Distinct(StringComparer.Ordinal).Count() != stockMetricChildIds.Count ||
            edgeReferences.Any(edge =>
                edge is null ||
                string.IsNullOrWhiteSpace(edge.EdgeId) ||
                string.IsNullOrWhiteSpace(edge.SourceEntityId) ||
                string.IsNullOrWhiteSpace(edge.TargetEntityId) ||
                string.IsNullOrWhiteSpace(edge.RelationshipKind) ||
                edge.EvidenceIds is null ||
                edge.EvidenceIds.Any(string.IsNullOrWhiteSpace) ||
                edge.EvidenceIds.Any(id => !packageEvidenceIds.Contains(id)) ||
                !IsKnownTraversalEntity(edge.SourceEntityId, source.CanonicalId, targetIds, stockMetricChildIds) ||
                !IsKnownTraversalEntity(edge.TargetEntityId, source.CanonicalId, targetIds, stockMetricChildIds)))
        {
            return null;
        }

        var factsById = context.EngineeringFacts
            .Where(fact => fact is not null && !string.IsNullOrWhiteSpace(fact.FactId))
            .GroupBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        if (result.RetrievedFactIds.Any(reference => reference is null) ||
            result.RetrievedFactIds.Select(reference => reference.FactId)
                .Distinct(StringComparer.Ordinal).Count() != result.RetrievedFactIds.Count ||
            result.RetrievedFactIds.Any(reference =>
                reference is null ||
                string.IsNullOrWhiteSpace(reference.FactId) ||
                string.IsNullOrWhiteSpace(reference.OwnerEntityId) ||
                string.IsNullOrWhiteSpace(reference.FieldId) ||
                string.IsNullOrWhiteSpace(reference.MaterialEntityId) ||
                (!relationshipOnly &&
                 !workload.FieldIds.Contains(reference.FieldId, StringComparer.Ordinal)) ||
                !targetIds.Contains(reference.MaterialEntityId) ||
                !factsById.TryGetValue(reference.FactId, out var matchingFacts) ||
                matchingFacts.Length != 1 ||
                !IsValidFactReference(
                    reference,
                    matchingFacts[0],
                    traversal,
                    stockMetricChildIds,
                    targetIds,
                    packageEvidenceIds,
                    packageCitationIds,
                    result.Targets)))
        {
            return null;
        }

        return result;
    }

    private static bool IsValidFactReference(
        RelationshipRetrievedFactReference reference,
        EngineeringFactEvidence fact,
        RelationshipTraversal traversal,
        IReadOnlyList<string> stockMetricChildIds,
        IReadOnlySet<string> targetEntityIds,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds,
        IReadOnlyList<RelationshipEntityReference> targets)
    {
        var materialId = reference.MaterialEntityId;
        var ownerIsMaterial = string.Equals(reference.OwnerEntityId, materialId, StringComparison.Ordinal);
        var trustedSnapshotStockFact = IsTrustedSnapshotStockFact(fact, materialId, targets);
        return string.Equals(fact.SourceEntityId, reference.OwnerEntityId, StringComparison.Ordinal) &&
               string.Equals(fact.FieldId, reference.FieldId, StringComparison.Ordinal) &&
               string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(fact.InvestigationId, traversal.InvestigationId, StringComparison.Ordinal) &&
               fact.SnapshotRevision == traversal.SnapshotRevision &&
               string.Equals(fact.AuthorizationDecisionId, traversal.AuthorizationDecisionId, StringComparison.Ordinal) &&
               (trustedSnapshotStockFact ||
                (fact.CitationEligible &&
                 fact.EvidenceIds is { Count: > 0 } &&
                 fact.EvidenceIds.All(packageEvidenceIds.Contains) &&
                 fact.CitationIds is { Count: > 0 } &&
                 fact.CitationIds.All(packageCitationIds.Contains))) &&
               (ownerIsMaterial
                   ? reference.StockMetricEntityId is null
                   : string.Equals(reference.StockMetricEntityId, reference.OwnerEntityId, StringComparison.Ordinal) &&
                     stockMetricChildIds.Contains(reference.OwnerEntityId, StringComparer.Ordinal) &&
                     (trustedSnapshotStockFact ||
                      HasUniqueStructuralLink(traversal, materialId, reference.OwnerEntityId, targetEntityIds)));
    }

    private static bool IsTrustedSnapshotStockFact(
        EngineeringFactEvidence fact,
        string materialId,
        IReadOnlyList<RelationshipEntityReference> targets)
    {
        var sourceNativeId = fact.SourceNativeId;
        if (!string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(fact.NativeRecordKind, "stock-metric", StringComparison.OrdinalIgnoreCase) ||
            !fact.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal) ||
            fact.Freshness != EngineeringFactFreshness.Current ||
            fact.DerivationStatus != EngineeringFactDerivationStatus.Fallback ||
            fact.CitationEligible ||
            fact.EvidenceIds is { Count: > 0 } ||
            fact.CitationIds is { Count: > 0 } ||
            fact.SourceAuthority != EngineeringFactAuthority.SourceAuthoritative ||
            string.IsNullOrWhiteSpace(sourceNativeId) ||
            !string.Equals(sourceNativeId, fact.Provenance.NativeId, StringComparison.Ordinal))
        {
            return false;
        }

        return targets.Any(target =>
            string.Equals(target.CanonicalId, materialId, StringComparison.Ordinal) &&
            string.Equals(target.Application, "SAP", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(target.NativeId) &&
            sourceNativeId.StartsWith($"{target.NativeId}:", StringComparison.Ordinal));
    }

    private static bool HasUniqueStructuralLink(
        RelationshipTraversal traversal,
        string materialEntityId,
        string stockMetricEntityId,
        IReadOnlySet<string> targetEntityIds)
    {
        var linkedMaterials = traversal.StructuralEdgeReferences
            .Where(edge =>
                string.Equals(edge.SourceEntityId, stockMetricEntityId, StringComparison.Ordinal) ||
                string.Equals(edge.TargetEntityId, stockMetricEntityId, StringComparison.Ordinal))
            .Select(edge => string.Equals(edge.SourceEntityId, stockMetricEntityId, StringComparison.Ordinal)
                ? edge.TargetEntityId
                : edge.SourceEntityId)
            .Where(targetEntityIds.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return linkedMaterials.Length == 1 &&
               string.Equals(linkedMaterials[0], materialEntityId, StringComparison.Ordinal);
    }

    private static bool IsValidCompleteness(
        RelationshipResultCompleteness completeness,
        RelationshipRecordResolution resolution,
        IReadOnlyList<RelationshipEntityReference> targets,
        IReadOnlyList<RelationshipRetrievedFactReference> factReferences)
    {
        if (factReferences.Any(reference => reference is null || string.IsNullOrWhiteSpace(reference.FactId)) ||
            completeness.Status is not ("complete" or "partial" or "ambiguous" or "unresolved" or "no-fact") ||
            completeness.MatchedTargetCount < 0 ||
            completeness.ReturnedTargetCount < 0 ||
            completeness.MatchedFactCount < 0 ||
            completeness.ReturnedFactCount < 0 ||
            completeness.ContinuationAvailable ||
            completeness.MatchedTargetCount != resolution.SelectedTargetIds.Count ||
            completeness.ReturnedTargetCount != targets.Count ||
            completeness.ReturnedFactCount != factReferences.Select(reference => reference.FactId)
                .Distinct(StringComparer.Ordinal).Count() ||
            completeness.ReturnedFactCount > completeness.MatchedFactCount)
        {
            return false;
        }

        return completeness.Status switch
        {
            "complete" => completeness.MatchedFactCount > 0 &&
                          completeness.MatchedFactCount == completeness.ReturnedFactCount &&
                          completeness.MatchedTargetCount == completeness.ReturnedTargetCount &&
                          string.IsNullOrWhiteSpace(completeness.Reason),
            "partial" => !string.IsNullOrWhiteSpace(completeness.Reason),
            "ambiguous" => resolution.AmbiguityStatus == "ambiguous" &&
                           resolution.SelectedTargetIds.Count == 0 &&
                           !string.IsNullOrWhiteSpace(completeness.Reason),
            "unresolved" => resolution.SelectedTargetIds.Count == 0 &&
                            resolution.AmbiguityStatus == "not-ambiguous" &&
                            !string.IsNullOrWhiteSpace(completeness.Reason),
            "no-fact" => completeness.MatchedFactCount == 0 &&
                         completeness.ReturnedFactCount == 0 &&
                         !string.IsNullOrWhiteSpace(completeness.Reason),
            _ => false
        };
    }

    private static bool IsKnownCandidateDisposition(string disposition) =>
        disposition is "selected" or "rejected" or "ambiguous";

    private static bool IsKnownAmbiguityStatus(string status) =>
        status is "ambiguous" or "not-ambiguous";

    private static bool IsKnownTraversalEntity(
        string entityId,
        string sourceEntityId,
        IReadOnlySet<string> targetEntityIds,
        IReadOnlyList<string> stockMetricChildIds) =>
        string.Equals(entityId, sourceEntityId, StringComparison.Ordinal) ||
        targetEntityIds.Contains(entityId) ||
        stockMetricChildIds.Contains(entityId, StringComparer.Ordinal);

    private WindchillSapRelationshipTraversalEvidence? BuildTraversalContext(
        WindchillSapRelationshipTraversalEvidence traversal,
        QuestionWorkloadPlan workload,
        ContextPackage context,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds,
        IReadOnlyList<WindchillSapRelationshipRuleContext> selectedRules,
        RelationshipResolutionResult? relationshipResolution)
    {
        var rule = _catalog.Rules
            .FirstOrDefault(candidate => string.Equals(
                candidate.RuleId,
                traversal.RuleId,
                StringComparison.Ordinal) &&
                candidate.JoinEligible);
        var relationshipOnly =
            workload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            workload.FieldIds.Count == 0;
        if (rule is null ||
            !string.Equals(traversal.SourceApplication, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(traversal.TargetApplication, rule.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
            !rule.SourceKinds.Contains(traversal.SourceEntityType, StringComparer.OrdinalIgnoreCase) ||
            !rule.TargetKinds.Contains(traversal.TargetEntityType, StringComparer.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(traversal.SourceEntityId) ||
            string.IsNullOrWhiteSpace(traversal.RelationshipType) ||
            string.IsNullOrWhiteSpace(traversal.RelationshipBasis) ||
            traversal.SnapshotRevision is not >= 0 ||
            !string.Equals(
                traversal.AuthorizationDecisionId,
                context.AuthorizationDecisionId,
                StringComparison.Ordinal) ||
            traversal.TargetEntityIds is null ||
            traversal.TargetEntityIds.Any(string.IsNullOrWhiteSpace) ||
            traversal.SourceEvidenceIds is null ||
            traversal.SourceEvidenceIds.Any(string.IsNullOrWhiteSpace) ||
            traversal.SourceEvidenceIds.Any(evidenceId => !packageEvidenceIds.Contains(evidenceId)) ||
            traversal.RequestedFieldIds is null ||
            traversal.RequestedFieldIds.Any(string.IsNullOrWhiteSpace) ||
            (!relationshipOnly && traversal.RequestedFieldIds.Count == 0) ||
            (traversal.ResolutionDurationMs is { } durationMs && durationMs < 0))
        {
            return null;
        }

        var requestedFieldIds = traversal.RequestedFieldIds
            .Where(fieldId =>
                workload.FieldIds.Contains(fieldId, StringComparer.Ordinal) &&
                selectedRules.Any(selectedRule =>
                    selectedRule.Rule.JoinEligible &&
                    string.Equals(
                        selectedRule.Rule.SourceApplication,
                        traversal.SourceApplication,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        selectedRule.Rule.TargetApplication,
                        traversal.TargetApplication,
                        StringComparison.OrdinalIgnoreCase) &&
                    selectedRule.Rule.FactualFieldIds.Contains(fieldId, StringComparer.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        if ((!relationshipOnly && requestedFieldIds.Count == 0) ||
            (traversal.ResolutionScore is { } score && !double.IsFinite(score)))
        {
            return null;
        }

        var targetFacts = traversal.TargetEntityIds
            .Distinct(StringComparer.Ordinal)
            .Select(entityId =>
            {
                var relatedFactEntityIds = (traversal.TargetFacts ?? Array.Empty<WindchillSapRelationshipTargetFacts>())
                    .Where(target => string.Equals(target.EntityId, entityId, StringComparison.Ordinal))
                    .SelectMany(target => target.RelatedFactEntityIds ?? Array.Empty<string>())
                    .Where(relatedEntityId => !string.IsNullOrWhiteSpace(relatedEntityId))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var factEntityIds = relatedFactEntityIds
                    .Append(entityId)
                    .ToHashSet(StringComparer.Ordinal);
                var facts = context.EngineeringFacts
                    .Where(fact =>
                        string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                        factEntityIds.Contains(fact.SourceEntityId) &&
                        requestedFieldIds.Contains(fact.FieldId) &&
                        (IsTrustedSnapshotStockFact(fact, entityId, relationshipResolution?.Targets ?? Array.Empty<RelationshipEntityReference>()) ||
                         (fact.CitationEligible &&
                          fact.EvidenceIds is { Count: > 0 } &&
                          fact.EvidenceIds.All(packageEvidenceIds.Contains) &&
                          fact.CitationIds is { Count: > 0 } &&
                          fact.CitationIds.All(packageCitationIds.Contains))))
                    .ToArray();
                return new WindchillSapRelationshipTargetFacts
                {
                    EntityId = entityId,
                    RelatedFactEntityIds = Array.AsReadOnly(relatedFactEntityIds),
                    Facts = Array.AsReadOnly(facts)
                };
            })
            .ToArray();

        return traversal with
        {
            RequestedFieldIds = Array.AsReadOnly(requestedFieldIds.Order(StringComparer.Ordinal).ToArray()),
            TargetFacts = Array.AsReadOnly(targetFacts)
        };
    }

    private IEnumerable<Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule> GetSelectedRules(
        QuestionWorkloadPlan workload) =>
        _catalog.Rules.Where(rule =>
            ContainsApplication(workload.SourceApplications, rule.SourceApplication) &&
            ContainsApplication(workload.SourceApplications, rule.TargetApplication) &&
            workload.FieldIds.Any(fieldId =>
                rule.FactualFieldIds.Contains(fieldId, StringComparer.Ordinal)));

    private static WindchillSapRelationshipRuleContext BuildRuleContext(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        ContextPackage context,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds,
        WindchillSapRelationshipResolutionEvidence? sapRelationshipResolution,
        RelationshipResolutionResult? relationshipResolution)
    {
        var fieldIds = rule.FactualFieldIds.ToHashSet(StringComparer.Ordinal);
        var facts = context.EngineeringFacts
            .Where(fact =>
                fieldIds.Contains(fact.FieldId) &&
                (string.Equals(fact.SourceApplication, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(fact.SourceApplication, rule.TargetApplication, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var mappings = rule.JoinEligible
            ? context.RelationshipMappings
                .Where(mapping => IsValidMapping(
                    mapping,
                    rule,
                    packageEvidenceIds,
                    packageCitationIds))
                .ToArray()
            : Array.Empty<WindchillSapRelationshipMappingEvidence>();
        var linkedFactEntityIds = context.RelationshipTraversals
            .Where(traversal =>
                string.Equals(traversal.RuleId, "WC_SAP_PART_MATERIAL", StringComparison.Ordinal) &&
                string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase))
            .SelectMany(traversal => traversal.TargetFacts ?? Array.Empty<WindchillSapRelationshipTargetFacts>())
            .SelectMany(target => target.RelatedFactEntityIds)
            .ToHashSet(StringComparer.Ordinal);
        var trustedFallbackFactEntityIds = context.EngineeringFacts
            .Where(fact =>
                context.RelationshipTraversals
                    .Where(traversal =>
                        string.Equals(traversal.RuleId, "WC_SAP_PART_MATERIAL", StringComparison.Ordinal) &&
                        string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(traversal => traversal.TargetFacts ?? Array.Empty<WindchillSapRelationshipTargetFacts>())
                    .Any(target =>
                        target.RelatedFactEntityIds.Contains(fact.SourceEntityId, StringComparer.Ordinal) &&
                        IsTrustedSnapshotStockFact(
                            fact,
                            target.EntityId,
                            relationshipResolution?.Targets ?? Array.Empty<RelationshipEntityReference>())))
            .Select(fact => fact.SourceEntityId)
            .ToHashSet(StringComparer.Ordinal);
        var hasResolvedTraversal =
            string.Equals(rule.RuleId, "WC_SAP_PART_TO_STOCK", StringComparison.Ordinal) &&
            context.EngineeringFacts.Any(fact =>
                fieldIds.Contains(fact.FieldId) &&
                linkedFactEntityIds.Contains(fact.SourceEntityId) &&
                (fact.CitationEligible || trustedFallbackFactEntityIds.Contains(fact.SourceEntityId)));
        var status = GetResolutionStatus(rule, mappings, sapRelationshipResolution, relationshipResolution, hasResolvedTraversal);

        return new WindchillSapRelationshipRuleContext(
            rule,
            status,
            Array.AsReadOnly(mappings),
            Array.AsReadOnly(facts))
        {
            CandidateEntityIds = sapRelationshipResolution?.CandidateEntityIds ?? Array.Empty<string>(),
            FuzzyCandidates = sapRelationshipResolution?.FuzzyCandidates ?? Array.Empty<WindchillSapFuzzyCandidateEvidence>()
        };
    }

    private static string GetResolutionStatus(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> mappings,
        WindchillSapRelationshipResolutionEvidence? sapRelationshipResolution,
        RelationshipResolutionResult? relationshipResolution,
        bool hasResolvedTraversal)
    {
        if (!rule.JoinEligible)
        {
            return rule.TaxonomyMappingRequired == true ||
                   string.Equals(rule.EvidenceStatus, "mapping-required", StringComparison.Ordinal)
                ? "mapping-required"
                : "context-only";
        }

        if (mappings.Count == 0 && !hasResolvedTraversal)
        {
            return string.Equals(sapRelationshipResolution?.ResolutionState, "ambiguous", StringComparison.Ordinal) ||
                   string.Equals(relationshipResolution?.Status, "ambiguous", StringComparison.OrdinalIgnoreCase)
                ? "ambiguous"
                : "unresolved";
        }

        if (string.Equals(sapRelationshipResolution?.ResolutionState, "ambiguous", StringComparison.Ordinal) ||
            string.Equals(relationshipResolution?.Status, "ambiguous", StringComparison.OrdinalIgnoreCase))
        {
            return "ambiguous";
        }

        var hasConflictingMappingId = mappings
            .GroupBy(mapping => mapping.MappingId, StringComparer.Ordinal)
            .Any(group => group
                .Select(mapping => (
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId))
                .Distinct()
                .Skip(1)
                .Any());
        return hasConflictingMappingId ? "ambiguous" : "resolved";
    }

    private static bool IsValidMapping(
        WindchillSapRelationshipMappingEvidence mapping,
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds)
    {
        if (string.IsNullOrWhiteSpace(mapping.MappingId) ||
            string.IsNullOrWhiteSpace(mapping.SourceEntityId) ||
            string.IsNullOrWhiteSpace(mapping.TargetEntityId) ||
            mapping.Provenance is null ||
            !string.Equals(mapping.RuleId, rule.RuleId, StringComparison.Ordinal) ||
            !string.Equals(mapping.SourceApplication, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(mapping.TargetApplication, rule.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
            mapping.EvidenceIds is null ||
            mapping.CitationIds is null ||
            mapping.EvidenceIds.Count == 0 ||
            mapping.CitationIds.Count == 0 ||
            mapping.EvidenceIds.Any(string.IsNullOrWhiteSpace) ||
            mapping.CitationIds.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        return mapping.EvidenceIds.All(packageEvidenceIds.Contains) &&
               mapping.CitationIds.All(packageCitationIds.Contains);
    }

    private static HashSet<string> GetPackageEvidenceIds(ContextPackage context) =>
        context.Sources
            .Select(source => source.EvidenceId)
            .Concat(context.Claims.SelectMany(claim => claim.EvidenceIds))
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.EvidenceIds))
            .Concat(context.SourceEvidencePassages.SelectMany(passage => passage.EvidenceIds))
            .Concat(context.ApplicationParticipation.SelectMany(participation => participation.EvidenceIds))
            .Concat(context.RelationshipTraversals.SelectMany(traversal => traversal.SourceEvidenceIds))
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> GetPackageCitationIds(ContextPackage context) =>
        context.Sources
            .Select(source => source.CitationId)
            .Where(citationId => citationId is not null)
            .Select(citationId => citationId!)
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.CitationIds))
            .Concat(context.SourceEvidencePassages.SelectMany(passage => passage.CitationIds))
            .Concat(context.ApplicationParticipation.SelectMany(participation => participation.CitationIds))
            .ToHashSet(StringComparer.Ordinal);

    private static bool ContainsApplication(
        IReadOnlyList<string> applications,
        string application) =>
        applications.Contains(application, StringComparer.OrdinalIgnoreCase);
}
