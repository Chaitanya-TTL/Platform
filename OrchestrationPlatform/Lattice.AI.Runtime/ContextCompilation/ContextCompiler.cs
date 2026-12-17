using System.Security.Cryptography;
using System.Text.Json;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Generation;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class ContextCompiler : IContextCompiler
{
    private const string SchemaVersion = "context-v3";
    private const string CompilerVersion = "compiler-v3";
    private const string ReadImpactEvidenceGrant = "investigation:read-impact-evidence";

    public ContextCompilationResult Compile(ContextCompilationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var narrowInput = CreateNarrowInput(input);
        if (narrowInput is null)
        {
            return CompileFull(input);
        }

        var narrowResult = CompileFull(narrowInput);
        if (narrowResult.Disposition == CompilationDisposition.Denied)
        {
            return narrowResult;
        }

        if (HasRequestedNarrowEvidence(narrowResult, input.WorkloadPlan!))
        {
            return narrowResult with { NarrowWorkloadSatisfied = true };
        }

        return CompileFull(input);
    }

    private ContextCompilationResult CompileFull(ContextCompilationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.RequestContext);
        ArgumentNullException.ThrowIfNull(input.Scope);
        ArgumentNullException.ThrowIfNull(input.Authorization);
        ArgumentNullException.ThrowIfNull(input.Evidence);
        ArgumentNullException.ThrowIfNull(input.Budget);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.InvestigationId);

        if (input.Budget.MaxEstimatedContextTokens < 0 ||
            input.Scope.MaxHops is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "The context-stage token budget and maximum hops cannot be negative.");
        }

        var evidence = input.Evidence;
        if (!string.Equals(input.InvestigationId, evidence.InvestigationId, StringComparison.Ordinal))
        {
            return Denied(input, "The requested investigation does not match the evidence investigation.", "INVESTIGATION_MISMATCH");
        }

        if (!string.Equals(input.Authorization.DecisionId, evidence.AuthorizationDecisionId, StringComparison.Ordinal))
        {
            return Denied(input, "The authorization decision does not match the evidence.", "AUTHORIZATION_MISMATCH");
        }

        if (!input.Authorization.Grants.Contains(ReadImpactEvidenceGrant))
        {
            return Denied(input, "The authorization decision does not grant impact-evidence access.", "AUTHORIZATION_DENIED");
        }

        if (!string.Equals(input.RequestContext.RequestId, evidence.RequestId, StringComparison.Ordinal) ||
            !string.Equals(input.RequestContext.TraceId, evidence.TraceId, StringComparison.Ordinal))
        {
            return Denied(input, "The evidence request or trace correlation does not match the request context.", "REQUEST_CORRELATION_MISMATCH");
        }

        var sourceGroups = evidence.Sources
            .Where(source => !string.IsNullOrWhiteSpace(source.EvidenceId))
            .GroupBy(source => source.EvidenceId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var usableSources = new Dictionary<string, EvidenceSourceReference>(StringComparer.Ordinal);
        var conflictingEvidenceIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (evidenceId, sourceGroup) in sourceGroups)
        {
            var first = sourceGroup[0];
            if (sourceGroup.Any(source => !SameSource(first, source)))
            {
                conflictingEvidenceIds.Add(evidenceId);
                continue;
            }

            if (HasCompleteProvenance(first, input.Authorization.DecisionId))
            {
                usableSources.Add(evidenceId, first);
            }
        }

        var allowedRelationships = evidence.Relationships
            .Where(relationship => IsRelationshipInScope(relationship, input.Scope, usableSources))
            .GroupBy(relationship => relationship.RelationshipId, StringComparer.Ordinal)
            .Where(group => group.Select(RelationshipKey).Distinct(StringComparer.Ordinal).Count() == 1)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var candidates = new Dictionary<string, ImpactClaim>(StringComparer.Ordinal);
        var candidateErrors = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var relationship in allowedRelationships.Values)
        {
            if (string.IsNullOrWhiteSpace(relationship.Explanation))
            {
                continue;
            }

            AddCandidate(
                new ImpactClaim(
                    $"relationship:{relationship.RelationshipId}",
                    relationship.Explanation,
                    [relationship.SourceEntityId, relationship.TargetEntityId],
                    [relationship.RelationshipId],
                    relationship.EvidenceIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                    null),
                candidates,
                candidateErrors);
        }

        foreach (var pathGroup in evidence.Paths
                     .Where(path => !string.IsNullOrWhiteSpace(path.PathId))
                     .GroupBy(path => path.PathId, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var path = pathGroup.First();
            var claimId = $"path:{path.PathId}";
            if (pathGroup.Any(other => !SamePath(path, other)))
            {
                candidateErrors[claimId] = "Conflicting impact paths share the same stable path ID.";
                continue;
            }

            if (!IsPathInScope(path.RelationshipIds, allowedRelationships, input.Scope) ||
                path.ImpactEligible == false ||
                path.EntityIds.Count == 0 ||
                (input.Subject is not null &&
                 !string.Equals(path.EntityIds[0], input.Subject.CanonicalId, StringComparison.Ordinal)))
            {
                continue;
            }

            var meanings = (path.Meanings ?? Array.Empty<string>())
                .Where(meaning => !string.IsNullOrWhiteSpace(meaning))
                .ToArray();
            if (meanings.Length == 0)
            {
                meanings = (path.Steps ?? Array.Empty<ImpactPathStep>())
                    .Select(step => step.Meaning)
                    .Where(meaning => !string.IsNullOrWhiteSpace(meaning))
                    .ToArray();
            }

            var statement = string.Join(Environment.NewLine, meanings);
            if (string.IsNullOrWhiteSpace(statement))
            {
                continue;
            }

            var evidenceIds = path.RelationshipIds
                .Where(allowedRelationships.ContainsKey)
                .SelectMany(id => allowedRelationships[id].EvidenceIds)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();

            AddCandidate(
                new ImpactClaim(
                    claimId,
                    statement,
                    path.EntityIds.Distinct(StringComparer.Ordinal).ToArray(),
                    path.RelationshipIds.Distinct(StringComparer.Ordinal).ToArray(),
                    evidenceIds,
                    null),
                candidates,
                candidateErrors);
        }

        foreach (var chainGroup in evidence.Chains
                     .Where(chain => !string.IsNullOrWhiteSpace(chain.ChainId))
                     .GroupBy(chain => chain.ChainId, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var chain = chainGroup.First();
            var claimId = chain.ChainId;
            if (chainGroup.Any(other => !SameChain(chain, other)))
            {
                candidateErrors[claimId] = "Conflicting impact chains share the same stable chain ID.";
                continue;
            }

            if (!IsPathInScope(chain.RelationshipIds, allowedRelationships, input.Scope) ||
                (input.Subject is not null &&
                 !string.Equals(chain.SourceEntityId, input.Subject.CanonicalId, StringComparison.Ordinal)))
            {
                continue;
            }

            if (!double.IsFinite(chain.Confidence) || chain.Confidence is < 0 or > 1)
            {
                candidateErrors[claimId] = "The authoritative impact chain has invalid confidence metadata.";
                continue;
            }

            var evidenceIds = chain.SupportingEvidenceIds
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            AddCandidate(
                new ImpactClaim(
                    claimId,
                    chain.EngineeringExplanation,
                    [chain.SourceEntityId, chain.ImpactedEntityId],
                    chain.RelationshipIds.Distinct(StringComparer.Ordinal).ToArray(),
                    evidenceIds,
                    chain.ImpactRationale,
                    chain.Confidence),
                candidates,
                candidateErrors);
        }

        var omittedClaims = new Dictionary<string, string>(candidateErrors, StringComparer.Ordinal);
        var acceptedClaims = new List<ImpactClaim>();
        var selectedEvidenceIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (claimId, claim) in candidates.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (claim.EvidenceIds.Count == 0)
            {
                omittedClaims[claimId] = "No complete source provenance is available for this claim.";
                continue;
            }

            var unavailableEvidenceId = claim.EvidenceIds.FirstOrDefault(id =>
                !usableSources.ContainsKey(id) ||
                conflictingEvidenceIds.Contains(id) ||
                !IsSourceInScope(usableSources[id], input.Scope));
            if (unavailableEvidenceId is not null)
            {
                var reason = conflictingEvidenceIds.Contains(unavailableEvidenceId)
                    ? $"Evidence '{unavailableEvidenceId}' has conflicting source records."
                    : $"Evidence '{unavailableEvidenceId}' lacks complete source provenance or is out of scope.";
                omittedClaims[claimId] = reason;
                continue;
            }

            acceptedClaims.Add(claim);
            selectedEvidenceIds.UnionWith(claim.EvidenceIds);
        }

        if (input.WorkloadPlan is
                { Categories.Count: 1, FieldIds.Count: 0, SourceApplications.Count: 2 } relationshipWorkload &&
            relationshipWorkload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            relationshipWorkload.SourceApplications.Contains("Windchill", StringComparer.OrdinalIgnoreCase) &&
            relationshipWorkload.SourceApplications.Contains("SAP", StringComparer.OrdinalIgnoreCase) &&
            input.FactEvidence is { } relationshipEvidence &&
            GetFactEvidenceResultBindingFailureReason(relationshipEvidence, input) is null)
        {
            var relationshipEvidenceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var traversal in relationshipEvidence.RelationshipTraversals ??
                         Array.Empty<WindchillSapRelationshipTraversalEvidence>())
            {
                if (traversal is not null)
                    relationshipEvidenceIds.UnionWith(traversal.SourceEvidenceIds ?? Array.Empty<string>());
            }

            foreach (var result in relationshipEvidence.RelationshipResults ??
                         Array.Empty<RelationshipResultEnvelope>())
            {
                if (result is null)
                    continue;

                relationshipEvidenceIds.UnionWith(
                    result.Relationship?.PolicyEvidenceIds ?? Array.Empty<string>());
                relationshipEvidenceIds.UnionWith(
                    (result.RecordResolution?.Candidates ?? Array.Empty<RelationshipResolutionCandidate>())
                    .Where(candidate => candidate is not null && candidate.Disposition == "selected")
                    .SelectMany(candidate => candidate!.SupportingEvidenceIds ?? Array.Empty<string>()));
                relationshipEvidenceIds.UnionWith(
                    (result.Traversal?.StructuralEdgeReferences ?? Array.Empty<RelationshipStructuralEdgeReference>())
                    .Where(edge => edge is not null)
                    .SelectMany(edge => edge!.EvidenceIds ?? Array.Empty<string>()));
            }

            foreach (var evidenceId in relationshipEvidenceIds)
            {
                if (!string.IsNullOrWhiteSpace(evidenceId) &&
                    usableSources.TryGetValue(evidenceId, out var source) &&
                    IsSourceInScope(source, input.Scope))
                {
                    selectedEvidenceIds.Add(evidenceId);
                }
            }
        }

        var packageSources = selectedEvidenceIds
            .Order(StringComparer.Ordinal)
            .Select(id => usableSources[id])
            .ToArray();
        var omittedFacts = new Dictionary<string, string>(StringComparer.Ordinal);
        var acceptedFacts = new List<EngineeringFactEvidence>();
        var boundRelationshipTraversals = new List<WindchillSapRelationshipTraversalEvidence>();
        var boundRelationshipResults = new List<RelationshipResultEnvelope>();
        if (input.FactEvidence is { } factEvidence)
        {
            var resultBindingFailure = GetFactEvidenceResultBindingFailureReason(factEvidence, input);
            if (resultBindingFailure is not null)
            {
                foreach (var fact in factEvidence.Facts ?? Array.Empty<EngineeringFactEvidence>())
                {
                    OmitFact(fact?.FactId, $"Fact retrieval result was rejected: {resultBindingFailure}");
                }

                if (factEvidence.Facts is not { Count: > 0 })
                {
                    OmitFact(null, $"Fact retrieval result was rejected: {resultBindingFailure}");
                }
            }
            else if (factEvidence.Facts is null)
            {
                OmitFact(null, "Fact omitted because the retrieval result did not contain a fact list.");
            }
            else
            {
                var factsById = factEvidence.Facts
                    .Where(fact => !string.IsNullOrWhiteSpace(fact?.FactId))
                    .GroupBy(fact => fact.FactId, StringComparer.Ordinal);
                var uniqueFacts = new List<EngineeringFactEvidence>();
                foreach (var group in factsById)
                {
                    var sameIdFacts = group.ToArray();
                    if (sameIdFacts.Skip(1).Any(other => !SameEngineeringFact(sameIdFacts[0], other)))
                    {
                        foreach (var fact in sameIdFacts)
                        {
                            OmitFact(fact.FactId, "Fact omitted because its stable ID has conflicting values or provenance.");
                        }

                        continue;
                    }

                    uniqueFacts.Add(sameIdFacts[0]);
                }

                foreach (var fact in factEvidence.Facts.Where(fact => string.IsNullOrWhiteSpace(fact?.FactId)))
                {
                    OmitFact(null, "Fact omitted because its stable fact ID is missing.");
                }

                var validFacts = new List<EngineeringFactEvidence>();
                var approvedEntityIds = acceptedClaims
                    .SelectMany(claim => claim.EntityIds)
                    .ToHashSet(StringComparer.Ordinal);
                if (input.Subject is { } factSubject)
                {
                    approvedEntityIds.Add(factSubject.CanonicalId);
                }
                foreach (var fact in uniqueFacts)
                {
                    var factBindingFailure = GetFactBindingFailureReason(fact, factEvidence, input, approvedEntityIds);
                    if (factBindingFailure is not null)
                    {
                        OmitFact(fact.FactId, $"Fact was rejected: {factBindingFailure}");
                        continue;
                    }

                    if (RequiresWindchillSapRelationship(fact, input) &&
                        !IsFactSupportedByResolvedRelationship(fact, input))
                    {
                        OmitFact(
                            fact.FactId,
                            "SAP fact was omitted because the requested Windchill/SAP relationship is unresolved or unbound.");
                        continue;
                    }

                    validFacts.Add(fact);
                }

                foreach (var identityGroup in validFacts.GroupBy(FactIdentity, StringComparer.Ordinal))
                {
                    var identityFacts = identityGroup.ToArray();
                    if (identityFacts.Skip(1).Any(other => !SameFactValue(identityFacts[0], other)) &&
                        !identityFacts.All(IsCodebeamerRequirementFact))
                    {
                        foreach (var fact in identityFacts)
                        {
                            OmitFact(fact.FactId, "Fact omitted because the same source field and scope have conflicting exact values.");
                        }
                    }
                }

                var selectedFactIds = SelectRequestedFactIds(
                    validFacts.Where(fact => !omittedFacts.ContainsKey(fact.FactId)),
                    input);
                foreach (var fact in validFacts
                             .Where(fact => !omittedFacts.ContainsKey(fact.FactId))
                             .OrderBy(fact => fact.FactId, StringComparer.Ordinal))
                {
                    if (selectedFactIds is not null &&
                        !selectedFactIds.Contains(fact.FactId))
                    {
                        OmitFact(
                            fact.FactId,
                            "Fact omitted from this context because the request asks for a smaller per-application fact set.");
                        continue;
                    }

                    acceptedFacts.Add(fact);
                }

                boundRelationshipTraversals.AddRange(
                    (factEvidence.RelationshipTraversals ?? Array.Empty<WindchillSapRelationshipTraversalEvidence>())
                    .Where(traversal => traversal is not null)
                    .Select(traversal => traversal! with
                    {
                        SnapshotRevision = factEvidence.SnapshotRevision,
                        AuthorizationDecisionId = factEvidence.AuthorizationDecisionId
                    }));
                boundRelationshipResults.AddRange(
                    (factEvidence.RelationshipResults ?? Array.Empty<RelationshipResultEnvelope>())
                    .Where(result =>
                        result is not null &&
                        result.Traversal is not null &&
                        string.Equals(
                            result.Traversal.InvestigationId,
                            factEvidence.InvestigationId,
                            StringComparison.Ordinal) &&
                        result.Traversal.SnapshotRevision == factEvidence.SnapshotRevision &&
                        string.Equals(
                            result.Traversal.AuthorizationDecisionId,
                            factEvidence.AuthorizationDecisionId,
                            StringComparison.Ordinal)));
            }
        }

        var omittedParticipation = new Dictionary<string, string>(StringComparer.Ordinal);
        var acceptedParticipation = new List<ApplicationParticipationEvidence>();
        if (input.ApplicationContext is { } applicationContext)
        {
            if (!IsApplicationContextResultBoundToInput(applicationContext, input))
            {
                foreach (var participation in applicationContext.Participations ?? Array.Empty<ApplicationParticipationEvidence>())
                {
                    OmitParticipation(
                        participation?.CandidateId,
                        "Application participation omitted because its retrieval result binding did not match the current context.");
                }

                if (applicationContext.Participations is not { Count: > 0 })
                {
                    OmitParticipation(
                        null,
                        "Application participation omitted because its retrieval result binding did not match the current context.");
                }
            }
            else if (applicationContext.Participations is null)
            {
                OmitParticipation(null, "Application participation omitted because the retrieval result did not contain a participation list.");
            }
            else
            {
                var approvedEntityIds = acceptedClaims
                    .SelectMany(claim => claim.EntityIds)
                    .ToHashSet(StringComparer.Ordinal);
                if (input.Subject is { } applicationSubject)
                {
                    approvedEntityIds.Add(applicationSubject.CanonicalId);
                }
                var participationsById = applicationContext.Participations
                    .Where(participation => !string.IsNullOrWhiteSpace(participation?.CandidateId))
                    .GroupBy(participation => participation.CandidateId, StringComparer.Ordinal);
                var uniqueParticipations = new List<ApplicationParticipationEvidence>();
                foreach (var group in participationsById)
                {
                    var sameIdParticipations = group.ToArray();
                    if (sameIdParticipations.Skip(1).Any(other =>
                            !SameApplicationParticipation(sameIdParticipations[0], other)))
                    {
                        foreach (var participation in sameIdParticipations)
                        {
                            OmitParticipation(
                                participation.CandidateId,
                                "Application participation omitted because its stable ID has conflicting source context.");
                        }

                        continue;
                    }

                    uniqueParticipations.Add(sameIdParticipations[0]);
                }

                foreach (var participation in applicationContext.Participations
                             .Where(participation => string.IsNullOrWhiteSpace(participation?.CandidateId)))
                {
                    OmitParticipation(null, "Application participation omitted because its stable candidate ID is missing.");
                }

                var validParticipations = new List<ApplicationParticipationEvidence>();
                foreach (var participation in uniqueParticipations
                             .Where(participation =>
                                 !omittedParticipation.ContainsKey(participation.CandidateId))
                             .OrderBy(participation => participation.CandidateId, StringComparer.Ordinal))
                {
                    if (!HasCompleteParticipationBinding(
                            participation,
                            applicationContext,
                            input,
                            approvedEntityIds))
                    {
                        OmitParticipation(
                            participation.CandidateId,
                            "Application participation omitted because its identity, source lineage, citation, or authorization binding is incomplete.");
                        continue;
                    }

                    validParticipations.Add(participation);
                }

                var selectedParticipationIds = SelectRequestedParticipationIds(
                    validParticipations,
                    acceptedFacts,
                    input);
                foreach (var participation in validParticipations)
                {
                    if (selectedParticipationIds is not null &&
                        !selectedParticipationIds.Contains(participation.CandidateId))
                    {
                        OmitParticipation(
                            participation.CandidateId,
                            "Application participation omitted from this context because the request asks for one fact per named application.");
                        continue;
                    }

                    acceptedParticipation.Add(participation);
                }
            }
        }

        var omittedPassages = new Dictionary<string, string>(StringComparer.Ordinal);
        var acceptedPassages = new List<SourceEvidencePassage>();
        if (input.SourceEvidence is { } sourceEvidence)
        {
            if (sourceEvidence.Passages is null)
            {
                OmitSourcePassage(
                    "source-evidence-result",
                    "Source evidence was omitted because the retrieval result did not contain a passage list.");
            }
            else if (!IsSourceEvidenceResultBoundToInput(sourceEvidence, input))
            {
                foreach (var passage in sourceEvidence.Passages)
                {
                    OmitSourcePassage(
                        passage?.PassageId,
                        "Source passage omitted because the retrieval result binding did not match the current context.");
                }

                if (sourceEvidence.Passages.Count == 0)
                {
                    OmitSourcePassage(
                        "source-evidence-result",
                        "Source evidence was omitted because the retrieval result binding did not match the current context.");
                }
            }
            else
            {
                var graphSourceIdentifiers = packageSources
                    .SelectMany(source => new[]
                    {
                        source.EvidenceId,
                        source.CitationId,
                        source.ProvenanceId,
                        source.RecordId
                    })
                    .Where(identifier => !string.IsNullOrWhiteSpace(identifier))
                    .ToHashSet(StringComparer.Ordinal);
                var identifiedPassages = new List<SourceEvidencePassage>();
                foreach (var passage in sourceEvidence.Passages)
                {
                    if (passage is null)
                    {
                        OmitSourcePassage(
                            "source-evidence-result",
                            "Source passage omitted because its source identity and provenance are incomplete.");
                    }
                    else if (string.IsNullOrWhiteSpace(passage.PassageId))
                    {
                        OmitSourcePassage(
                            "source-evidence-result",
                            "Source passage omitted because its stable passage ID is missing.");
                    }
                    else
                    {
                        identifiedPassages.Add(passage);
                    }
                }

                foreach (var passageGroup in identifiedPassages
                             .GroupBy(passage => passage.PassageId, StringComparer.Ordinal))
                {
                    var sameIdPassages = passageGroup.ToArray();
                    if (sameIdPassages.Skip(1).Any(other => !SamePassageContent(sameIdPassages[0], other)))
                    {
                        OmitSourcePassage(
                            sameIdPassages[0].PassageId,
                            "Source passage omitted because its stable ID has conflicting source content or provenance.");
                        continue;
                    }

                    if (graphSourceIdentifiers.Contains(sameIdPassages[0].PassageId))
                    {
                        OmitSourcePassage(
                            sameIdPassages[0].PassageId,
                            "Source passage omitted because its stable ID conflicts with an authoritative graph source ID.");
                        continue;
                    }

                    var passage = sameIdPassages.FirstOrDefault(candidate =>
                        HasCompleteSourcePassageProvenance(candidate) &&
                        double.IsFinite(candidate.RetrievalScore)) ?? sameIdPassages[0];
                    if (!IsSourcePassageBoundToInput(passage, sourceEvidence, input))
                    {
                        OmitSourcePassage(
                            passage.PassageId,
                            "Source passage omitted because its investigation, snapshot, or authorization binding does not match.");
                        continue;
                    }

                    if (!HasCompleteSourcePassageProvenance(passage))
                    {
                        OmitSourcePassage(
                            passage.PassageId,
                            "Source passage omitted because its source identity or provenance is incomplete.");
                        continue;
                    }

                    if (!double.IsFinite(passage.RetrievalScore))
                    {
                        OmitSourcePassage(
                            passage.PassageId,
                            "Source passage omitted because its retrieval score cannot be serialized.");
                        continue;
                    }

                    acceptedPassages.Add(passage);
                    if (sameIdPassages.Length > 1)
                    {
                        OmitSourcePassage(
                            passage.PassageId,
                            "Duplicate source passage omitted; an identical passage is already included.");
                    }
                }
            }
        }
        if (ExplicitOnePerApplicationSources(input) is { } requestedSourceApplications)
        {
            var requestedApplications = requestedSourceApplications
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selectedFactApplications = acceptedFacts
                .Select(fact => fact.SourceApplication)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selectedFactEvidenceIds = acceptedFacts
                .SelectMany(fact => fact.EvidenceIds)
                .ToHashSet(StringComparer.Ordinal);
            var selectedPassageIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var application in requestedApplications)
            {
                var applicationPassages = acceptedPassages
                    .Where(passage => string.Equals(
                        passage.SourceApplication,
                        application,
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                var applicationFactsExist = selectedFactApplications.Contains(application);
                var selectedPassages = applicationFactsExist
                    ? applicationPassages.Where(passage =>
                        passage.EvidenceIds.Any(selectedFactEvidenceIds.Contains))
                    : applicationPassages
                        .OrderByDescending(passage => passage.RetrievalScore)
                        .ThenBy(passage => passage.PassageId, StringComparer.Ordinal)
                        .Take(1);
                selectedPassageIds.UnionWith(selectedPassages.Select(passage => passage.PassageId));
            }

            foreach (var passage in acceptedPassages.Where(passage => !selectedPassageIds.Contains(passage.PassageId)))
            {
                var reason = requestedApplications.Contains(passage.SourceApplication)
                    ? "Source passage omitted from this context because it does not support a selected fact for the requested answer shape."
                    : "Source passage omitted from this context because its application was not requested.";
                OmitSourcePassage(passage.PassageId, reason);
            }

            acceptedPassages.RemoveAll(passage => !selectedPassageIds.Contains(passage.PassageId));
        }

        var sourceEvidenceDiagnostics = input.SourceEvidence is { } sourceEvidenceResult &&
            IsSourceEvidenceResultBoundToInput(sourceEvidenceResult, input)
                ? sourceEvidenceResult.Diagnostics
                : null;
        var omissions = omittedClaims
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new ContextOmission(pair.Key, pair.Value))
            .Concat(omittedFacts
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ContextOmission(pair.Key, pair.Value)
                {
                    Kind = ContextOmissionKind.EngineeringFact
                }))
            .Concat(omittedParticipation
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ContextOmission(pair.Key, pair.Value)
                {
                    Kind = ContextOmissionKind.ApplicationParticipation
                }))
            .Concat(omittedPassages
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ContextOmission(pair.Key, pair.Value)
                {
                    Kind = ContextOmissionKind.SourceEvidencePassage
                }))
            .OrderBy(omission => omission.ClaimId, StringComparer.Ordinal)
            .ToArray();
        var boundRelationshipMappings = GetBoundFactRelationshipMappings(input);
        var resultMappingIds = input.FactEvidence?.RelationshipMappings
            .Select(mapping => mapping.MappingId)
            .ToHashSet(StringComparer.Ordinal) ?? [];
        var relationshipMappings = input.RelationshipMappings
            .Where(mapping => !resultMappingIds.Contains(mapping.MappingId))
            .Concat(boundRelationshipMappings)
            .GroupBy(mapping => mapping.MappingId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        var sapRelationshipResolution = GetBoundFactRelationshipResolution(input);
        var boundCodebeamerRelationshipMappings = GetBoundFactCodebeamerRelationshipMappings(input, acceptedFacts);
        var boundConfigitRelationshipMappings = GetBoundFactConfigitRelationshipMappings(input, acceptedFacts);
        var boundCodebeamerRelationshipResolution = GetBoundFactCodebeamerRelationshipResolution(
            input,
            boundCodebeamerRelationshipMappings);
        var boundConfigitRelationshipResolution = GetBoundFactConfigitRelationshipResolution(
            input,
            boundConfigitRelationshipMappings);
        var relationshipSources = CreateRelationshipMappingSources(
            boundRelationshipMappings,
            input.Authorization.DecisionId);
        var package = new ContextPackage(
            input.RequestContext,
            input.InvestigationId,
            CreatePackageId(
                input,
                acceptedClaims,
                packageSources,
                acceptedFacts,
                acceptedParticipation,
                acceptedPassages,
                sourceEvidenceDiagnostics,
                relationshipMappings,
                sapRelationshipResolution,
                boundCodebeamerRelationshipMappings,
                boundConfigitRelationshipMappings,
                boundCodebeamerRelationshipResolution,
                boundConfigitRelationshipResolution,
                boundRelationshipTraversals,
                boundRelationshipResults),
            SchemaVersion,
            CompilerVersion,
            input.Authorization.DecisionId,
            input.Subject,
            input.Scope,
            acceptedClaims,
            packageSources.Concat(relationshipSources).ToArray(),
            omissions)
        {
            FactEvidenceSnapshotRevision = input.FactEvidence?.SnapshotRevision,
            SourceEvidencePassages = Array.AsReadOnly(acceptedPassages.ToArray()),
            EngineeringFacts = Array.AsReadOnly(acceptedFacts.ToArray()),
            ApplicationParticipation = Array.AsReadOnly(acceptedParticipation.ToArray()),
            RelationshipMappings = Array.AsReadOnly(relationshipMappings),
            WindchillSapRelationshipResolution = sapRelationshipResolution,
            WindchillCodebeamerRelationshipMappings =
                Array.AsReadOnly(boundCodebeamerRelationshipMappings.ToArray()),
            WindchillCodebeamerRelationshipResolution = boundCodebeamerRelationshipResolution,
            WindchillConfigitRelationshipMappings =
                Array.AsReadOnly(boundConfigitRelationshipMappings.ToArray()),
            WindchillConfigitRelationshipResolution = boundConfigitRelationshipResolution,
            RelationshipTraversals = Array.AsReadOnly(boundRelationshipTraversals.ToArray()),
            RelationshipResults = Array.AsReadOnly(boundRelationshipResults.ToArray()),
            RelationshipResolution = input.RelationshipResolution,
            SourceEvidenceDiagnostics = sourceEvidenceDiagnostics
        };

        var relationshipContext = new WindchillSapRelationshipContextBuilder()
            .Build(input.WorkloadPlan, package);
        if (relationshipContext is not null)
        {
            package = package with
            {
                RelationshipContext = relationshipContext,
                RelationshipTraversals = relationshipContext.RelationshipTraversals,
                RelationshipResults = relationshipContext.RelationshipResults,
                RelationshipResolution = relationshipContext.RelationshipResolution
            };
            if (relationshipContext.RelationshipTraversals.Count > 0 ||
                relationshipContext.RelationshipResults.Count > 0 ||
                relationshipContext.RelationshipResolution is not null)
            {
                package = package with
                {
                    PackageId = CreatePackageId(
                        input,
                        acceptedClaims,
                        packageSources,
                        acceptedFacts,
                        acceptedParticipation,
                        acceptedPassages,
                        sourceEvidenceDiagnostics,
                        relationshipMappings,
                        sapRelationshipResolution,
                        boundCodebeamerRelationshipMappings,
                        boundConfigitRelationshipMappings,
                        boundCodebeamerRelationshipResolution,
                        boundConfigitRelationshipResolution,
                        relationshipContext.RelationshipTraversals,
                        relationshipContext.RelationshipResults)
                };
            }
        }
        else
        {
            package = package with
            {
                RelationshipTraversals = Array.Empty<WindchillSapRelationshipTraversalEvidence>(),
                RelationshipResults = Array.Empty<RelationshipResultEnvelope>()
            };
        }

        var codebeamerContextBuilder = new WindchillCodebeamerRelationshipContextBuilder();
        var codebeamerRelationshipContext = codebeamerContextBuilder.Build(input.WorkloadPlan, package);
        // Reuse candidate fact scoping only after the mapping targets are already verified.
        if (codebeamerRelationshipContext is null &&
            package.WindchillCodebeamerRelationshipResolution is
                { ResolutionState: "resolved" or "ambiguous" } verifiedCodebeamerResolution)
        {
            var selectedContext = codebeamerContextBuilder.Build(
                input.WorkloadPlan,
                package with
                {
                    WindchillCodebeamerRelationshipResolution =
                        verifiedCodebeamerResolution with { ResolutionState = "assumed" }
                });
            codebeamerRelationshipContext = selectedContext is null
                ? null
                : selectedContext with
                {
                    Resolution = verifiedCodebeamerResolution,
                    Mappings = package.WindchillCodebeamerRelationshipMappings
                };
        }

        if (codebeamerRelationshipContext is not null)
        {
            package = package with
            {
                WindchillCodebeamerRelationshipContext = codebeamerRelationshipContext
            };
        }

        var configitContextBuilder = new WindchillConfigitRelationshipContextBuilder();
        var configitRelationshipContext = configitContextBuilder.Build(input.WorkloadPlan, package);
        if (configitRelationshipContext is null &&
            package.WindchillConfigitRelationshipResolution is
                { ResolutionState: "resolved" or "ambiguous" } verifiedConfigitResolution)
        {
            var selectedContext = configitContextBuilder.Build(
                input.WorkloadPlan,
                package with
                {
                    WindchillConfigitRelationshipResolution =
                        verifiedConfigitResolution with { ResolutionState = "assumed" }
                });
            configitRelationshipContext = selectedContext is null
                ? null
                : selectedContext with
                {
                    Resolution = verifiedConfigitResolution,
                    Mappings = package.WindchillConfigitRelationshipMappings
                };
        }

        if (configitRelationshipContext is not null)
        {
            package = package with
            {
                WindchillConfigitRelationshipContext = configitRelationshipContext
            };
        }

        var plan = CreateApprovedPlan(
            package,
            input.Budget.MaxEstimatedContextTokens,
            input.Budget.TokenizerModelName,
            input.WorkloadPlan);
        package = plan.Ledger;
        var disposition = plan.OversizedCandidateIds.Count > 0
            ? CompilationDisposition.ContextWindowExceeded
            : acceptedClaims.Count > 0 ||
              acceptedFacts.Count > 0 ||
              acceptedParticipation.Count > 0 ||
              acceptedPassages.Count > 0 ||
              package.RelationshipTraversals.Count > 0 ||
              package.RelationshipResolution is not null
            ? CompilationDisposition.Ready
            : candidates.Count == 0 && omissions.Length == 0
                ? CompilationDisposition.Empty
                : CompilationDisposition.InsufficientEvidence;
        return new ContextCompilationResult(
            package,
            disposition,
            plan.OversizedCandidateIds
                .Select(candidateId => $"Candidate '{candidateId}' cannot fit in the configured model context window.")
                .ToArray())
        {
            ApprovedPlan = plan,
            CandidateDecisions = BuildCandidateDecisions(input, package)
        };

        void OmitSourcePassage(string? passageId, string reason)
        {
            var omissionId = string.IsNullOrWhiteSpace(passageId)
                ? "source-evidence-result"
                : passageId;
            omittedPassages.TryAdd(omissionId, reason);
        }

        void OmitFact(string? factId, string reason)
        {
            var omissionId = string.IsNullOrWhiteSpace(factId) ? "engineering-fact-result" : factId;
            omittedFacts.TryAdd(omissionId, reason);
        }

        void OmitParticipation(string? candidateId, string reason)
        {
            var omissionId = string.IsNullOrWhiteSpace(candidateId)
                ? "application-participation-result"
                : candidateId;
            omittedParticipation.TryAdd(omissionId, reason);
        }
    }

    private static ContextCompilationInput? CreateNarrowInput(ContextCompilationInput input)
    {
        var workload = input.WorkloadPlan;
        if (workload is null || workload.Categories.Count == 0)
        {
            return null;
        }

        var categories = workload.Categories.ToHashSet();
        if (categories.Any(category =>
                category is not (QuestionWorkloadCategory.ExactStructuredFact or
                    QuestionWorkloadCategory.ApplicationInventory or
                    QuestionWorkloadCategory.SourcePassage or
                    QuestionWorkloadCategory.RelationshipExplanation)))
        {
            return null;
        }

        var unresolvedCodebeamerRelationship =
            GetBoundFactCodebeamerRelationshipResolution(
                input,
                Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>()) is
                { ResolutionState: "unresolved" or "not-applicable" } &&
            new WindchillCodebeamerRelationshipContextBuilder().HasSelectedRules(workload);
        var unresolvedConfigitRelationship =
            GetBoundFactConfigitRelationshipResolution(
                input,
                Array.Empty<WindchillConfigitRelationshipMappingEvidence>()) is
                { ResolutionState: "unresolved" or "not-applicable" } &&
            new WindchillConfigitRelationshipContextBuilder().HasSelectedRules(workload);
        if (categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) &&
            (workload.FieldIds.Count == 0 ||
             (input.FactEvidence?.Facts.Count is not > 0 &&
              !unresolvedCodebeamerRelationship &&
              !unresolvedConfigitRelationship &&
              !(workload.RequiresRelationshipTraversal &&
                input.FactEvidence?.RelationshipResults is { Count: > 0 }))))
        {
            return null;
        }

        if (categories.Contains(QuestionWorkloadCategory.SourcePassage) &&
            input.SourceEvidence?.Passages.Count is not > 0)
        {
            return null;
        }

        if (categories.Contains(QuestionWorkloadCategory.ApplicationInventory) &&
            input.ApplicationContext?.Participations.Count is not > 0)
        {
            return null;
        }

        if (workload.ExplicitOnePerApplication && input.FactEvidence?.Facts.Count is not > 0)
        {
            return null;
        }

        return input with
        {
            Evidence = input.Evidence with
            {
                Relationships = [],
                Paths = [],
                Chains = []
            },
            SourceEvidence = categories.Contains(QuestionWorkloadCategory.SourcePassage) ||
                workload.ExplicitOnePerApplication
                ? input.SourceEvidence
                : null,
            FactEvidence = categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) ||
                categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) ||
                workload.ExplicitOnePerApplication
                ? input.FactEvidence
                : null,
            ApplicationContext = categories.Contains(QuestionWorkloadCategory.ApplicationInventory)
                ? input.ApplicationContext
                : null
        };
    }

    private static bool HasRequestedNarrowEvidence(
        ContextCompilationResult result,
        QuestionWorkloadPlan workload)
    {
        if (result.Package is not { } package)
        {
            return false;
        }

        var unresolvedCodebeamerRelationship = HasUnresolvedCodebeamerRelationship(package, workload);
        if (result.Disposition != CompilationDisposition.Ready && !unresolvedCodebeamerRelationship)
        {
            return false;
        }

        var requestedFieldIds = workload.FieldIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var requestedApplications = workload.SourceApplications.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unresolvedConfigitRelationship =
            package.WindchillConfigitRelationshipContext is { } configitContext &&
            workload.SourceApplications.Contains("windchill", StringComparer.OrdinalIgnoreCase) &&
            workload.SourceApplications.Contains("configit", StringComparer.OrdinalIgnoreCase) &&
            workload.FieldIds.Intersect(configitContext.RequestedFactFieldIds, StringComparer.Ordinal).Any() &&
            configitContext.Facts.Count == 0 &&
            configitContext.Resolution.ResolutionState is "unresolved" or "not-applicable";
        var requiresSelectedMaterialTarget =
            workload.RequiresRelationshipTraversal &&
            requestedApplications.Contains("Windchill") &&
            requestedApplications.Contains("SAP");
        var hasResolvedRelationship = requiresSelectedMaterialTarget
            ? GetSelectedMaterialIds(package).Count > 0
            : package.RelationshipTraversals.Any(traversal =>
                  string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase)) ||
              GetSelectedMaterialIds(package).Count > 0;
        var categoriesSatisfied = workload.Categories.All(category => category switch
        {
            QuestionWorkloadCategory.ExactStructuredFact => requestedFieldIds.Count > 0 &&
                (requestedFieldIds.All(fieldId => IsRequestedFieldSatisfied(
                     package,
                     fieldId,
                     requestedFieldIds,
                     requestedApplications,
                     workload.RequiresRelationshipTraversal)) ||
                 unresolvedCodebeamerRelationship ||
                 unresolvedConfigitRelationship),
            QuestionWorkloadCategory.SourcePassage => package.SourceEvidencePassages.Count > 0,
            QuestionWorkloadCategory.ApplicationInventory => package.ApplicationParticipation.Count > 0,
            QuestionWorkloadCategory.RelationshipExplanation => hasResolvedRelationship,
            _ => false
        });
        if (!categoriesSatisfied ||
            workload.RequiresRelationshipTraversal && !hasResolvedRelationship)
        {
            return false;
        }

        if (unresolvedCodebeamerRelationship)
        {
            return true;
        }

        if (!workload.ExplicitOnePerApplication)
        {
            return true;
        }

        return requestedApplications.Count > 0 &&
            requestedApplications.All(application =>
                package.EngineeringFacts.Any(fact =>
                    string.Equals(fact.SourceApplication, application, StringComparison.OrdinalIgnoreCase)) &&
                (!workload.Categories.Contains(QuestionWorkloadCategory.SourcePassage) ||
                    package.SourceEvidencePassages.Any(passage =>
                        string.Equals(passage.SourceApplication, application, StringComparison.OrdinalIgnoreCase))) &&
                (!workload.Categories.Contains(QuestionWorkloadCategory.ApplicationInventory) ||
                    package.ApplicationParticipation.Any(participation =>
                        string.Equals(participation.SourceApplication, application, StringComparison.OrdinalIgnoreCase))));
    }

    private static bool HasUnresolvedCodebeamerRelationship(
        ContextPackage package,
        QuestionWorkloadPlan workload)
    {
        var relationshipContext = package.WindchillCodebeamerRelationshipContext;
        if (relationshipContext is null ||
            !workload.SourceApplications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            !workload.SourceApplications.Contains("codebeamer", StringComparer.OrdinalIgnoreCase) ||
            !workload.FieldIds.Intersect(
                relationshipContext.RequestedFactFieldIds,
                StringComparer.Ordinal).Any() ||
            relationshipContext.Mappings.Count > 0 ||
            relationshipContext.Facts.Count > 0)
        {
            return false;
        }

        return relationshipContext.Resolution.ResolutionState is "unresolved" or "not-applicable";
    }

    private static bool IsRequestedFieldSatisfied(
        ContextPackage package,
        string fieldId,
        IReadOnlySet<string> requestedFieldIds,
        IReadOnlySet<string> requestedApplications,
        bool requiresRelationshipTraversal)
    {
        if (requiresRelationshipTraversal && string.Equals(
                fieldId,
                "sap.material.material-number",
                StringComparison.OrdinalIgnoreCase))
        {
            return GetSelectedMaterialIds(package).Count > 0;
        }

        if (requiresRelationshipTraversal && IsStockDimensionField(fieldId))
        {
            var stockFacts = GetSelectedMaterialStockFacts(package, requestedFieldIds);
            return stockFacts.Any(fact => HasRequestedStockDimension(fact, fieldId));
        }

        if (requiresRelationshipTraversal &&
            string.Equals(fieldId, "sap.stock.value", StringComparison.OrdinalIgnoreCase))
        {
            return GetSelectedMaterialStockFacts(package, requestedFieldIds)
                .Any(HasExactSourceValue);
        }

        var facts = requiresRelationshipTraversal &&
                    string.Equals(fieldId, "sap.stock.blocked", StringComparison.OrdinalIgnoreCase)
            ? GetSelectedMaterialStockFacts(package, requestedFieldIds)
            : package.EngineeringFacts;
        return facts.Any(fact =>
            string.Equals(fact.FieldId, fieldId, StringComparison.OrdinalIgnoreCase) &&
            (requestedApplications.Count == 0 ||
             requestedApplications.Contains(fact.SourceApplication)) &&
            (!requiresRelationshipTraversal ||
             !string.Equals(fieldId, "sap.stock.blocked", StringComparison.OrdinalIgnoreCase) ||
             HasExactSourceValue(fact)));
    }

    private static IReadOnlyList<string> GetSelectedMaterialIds(ContextPackage package)
    {
        if (string.IsNullOrWhiteSpace(package.Subject?.CanonicalId))
        {
            return [];
        }

        if (package.RelationshipResolution is { Status: "resolved" } resolution &&
            string.Equals(resolution.Source.Application, "Windchill", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(resolution.Source.CanonicalKind, "part", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(resolution.Source.CanonicalId, package.Subject.CanonicalId, StringComparison.Ordinal) &&
            string.Equals(resolution.Relationship.CanonicalType, "REPRESENTS_SAME_PRODUCT", StringComparison.Ordinal) &&
            string.Equals(resolution.Relationship.Basis, "approved-project-assumption", StringComparison.Ordinal))
        {
            return resolution.Targets
                .Where(target =>
                    string.Equals(target.Application, "SAP", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(target.CanonicalKind, "material", StringComparison.OrdinalIgnoreCase))
                .Select(target => target.CanonicalId)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
        }

        var sourceResults = package.RelationshipResults
            .Where(result =>
                string.Equals(result.Source.Application, "Windchill", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(result.Source.CanonicalKind, "part", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(result.Relationship.CanonicalType, "REPRESENTS_SAME_PRODUCT", StringComparison.Ordinal) &&
                string.Equals(result.Relationship.Basis, "approved-project-assumption", StringComparison.Ordinal) &&
                string.Equals(result.Source.CanonicalId, package.Subject.CanonicalId, StringComparison.Ordinal))
            .ToArray();
        if (sourceResults.Any(result =>
                string.Equals(result.RecordResolution.AmbiguityStatus, "ambiguous", StringComparison.Ordinal) ||
                result.Completeness.Status is "ambiguous" or "unresolved" or "partial"))
        {
            return [];
        }

        var selectedIds = sourceResults
            .Where(result =>
                result.Relationship.PolicyEvidenceIds.Count > 0 &&
                result.Completeness.Status is "complete" or "no-fact" &&
                string.Equals(result.RecordResolution.AmbiguityStatus, "not-ambiguous", StringComparison.Ordinal) &&
                result.RecordResolution.SelectedTargetIds.Count == 1 &&
                result.Targets.Count == 1 &&
                string.Equals(result.Targets[0].Application, "SAP", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(result.Targets[0].CanonicalKind, "material", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    result.Targets[0].CanonicalId,
                    result.RecordResolution.SelectedTargetIds[0],
                    StringComparison.Ordinal))
            .Select(result => result.RecordResolution.SelectedTargetIds[0])
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return selectedIds;
    }

    private static IReadOnlyList<EngineeringFactEvidence> GetSelectedMaterialStockFacts(
        ContextPackage package,
        IReadOnlySet<string> requestedFieldIds)
    {
        var materialIds = GetSelectedMaterialIds(package).ToHashSet(StringComparer.Ordinal);
        if (materialIds.Count == 0)
        {
            return [];
        }

        var metricFieldIds = requestedFieldIds
            .Where(fieldId =>
                fieldId.StartsWith("sap.stock.", StringComparison.OrdinalIgnoreCase) &&
                !IsStockDimensionField(fieldId) &&
                !string.Equals(fieldId, "sap.stock.value", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (metricFieldIds.Count == 0)
        {
            return [];
        }

        var resolutionFacts = package.EngineeringFacts
            .Where(fact =>
                string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                metricFieldIds.Contains(fact.FieldId) &&
                (materialIds.Contains(fact.SourceEntityId) ||
                 fact.SubjectId is not null && materialIds.Contains(fact.SubjectId)))
            .ToArray();
        var factsById = package.EngineeringFacts
            .Where(fact => !string.IsNullOrWhiteSpace(fact.FactId))
            .GroupBy(fact => fact.FactId, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

        var referencedStockFacts = package.RelationshipResults
            .Where(result =>
                string.Equals(result.Relationship.CanonicalType, "REPRESENTS_SAME_PRODUCT", StringComparison.Ordinal) &&
                string.Equals(result.Relationship.Basis, "approved-project-assumption", StringComparison.Ordinal) &&
                string.Equals(result.Source.CanonicalId, package.Subject?.CanonicalId, StringComparison.Ordinal) &&
                result.Relationship.PolicyEvidenceIds.Count > 0 &&
                result.Completeness.Status == "complete" &&
                string.Equals(result.RecordResolution.AmbiguityStatus, "not-ambiguous", StringComparison.Ordinal) &&
                result.RecordResolution.SelectedTargetIds.Any(materialIds.Contains))
            .SelectMany(result => result.RetrievedFactIds)
            .Where(reference =>
                materialIds.Contains(reference.MaterialEntityId) &&
                !string.IsNullOrWhiteSpace(reference.StockMetricEntityId) &&
                string.Equals(reference.OwnerEntityId, reference.StockMetricEntityId, StringComparison.Ordinal) &&
                metricFieldIds.Contains(reference.FieldId) &&
                factsById.TryGetValue(reference.FactId, out var fact) &&
                string.Equals(fact.SourceEntityId, reference.OwnerEntityId, StringComparison.Ordinal) &&
                string.Equals(fact.FieldId, reference.FieldId, StringComparison.Ordinal) &&
                string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(fact.CanonicalEntityKind, "stock-metric", StringComparison.OrdinalIgnoreCase))
            .Select(reference => factsById[reference.FactId])
            .DistinctBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToArray();
        var fallbackStockFacts = package.RelationshipResolution is { } relationshipResolution
            ? package.EngineeringFacts
                .Where(fact =>
                    metricFieldIds.Contains(fact.FieldId) &&
                    IsFallbackStockFactBoundToResolvedMaterial(
                        fact,
                        relationshipResolution,
                        package.Subject?.CanonicalId))
                .ToArray()
            : [];
        return resolutionFacts
            .Concat(referencedStockFacts)
            .Concat(fallbackStockFacts)
            .DistinctBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToArray();
    }

    private static bool HasRequestedStockDimension(EngineeringFactEvidence fact, string fieldId)
    {
        var dimensionId = string.Equals(fieldId, "sap.stock.plant", StringComparison.OrdinalIgnoreCase)
            ? "plant"
            : "unit";
        return fact.Dimensions.Any(dimension =>
            string.Equals(dimension.DimensionId, dimensionId, StringComparison.OrdinalIgnoreCase) &&
            HasExactDimensionValue(dimension.ExactValue));
    }

    private static bool HasExactSourceValue(EngineeringFactEvidence fact) =>
        fact.ExactSourceValue.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    private static bool HasExactDimensionValue(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => false,
            JsonValueKind.String => !string.IsNullOrWhiteSpace(value.GetString()),
            _ => true
        };

    private static bool IsStockDimensionField(string fieldId) =>
        string.Equals(fieldId, "sap.stock.plant", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(fieldId, "sap.stock.unit", StringComparison.OrdinalIgnoreCase);

    private static ContextCompilationResult Denied(
        ContextCompilationInput input,
        string diagnostic,
        string reasonCode)
    {
        var emptyPackage = new ContextPackage(
            input.RequestContext,
            input.InvestigationId,
            "denied",
            SchemaVersion,
            CompilerVersion,
            input.Authorization.DecisionId,
            input.Subject,
            input.Scope,
            [],
            [],
            []);
        return new ContextCompilationResult(null, CompilationDisposition.Denied, [diagnostic])
        {
            CandidateDecisions = BuildCandidateDecisions(input, emptyPackage, diagnostic, reasonCode)
        };
    }

    private static IReadOnlyList<ContextCandidateDecision> BuildCandidateDecisions(
        ContextCompilationInput input,
        ContextPackage package,
        string? globalRejectionReason = null,
        string? globalRejectionCode = null)
    {
        var decisions = new List<ContextCandidateDecision>();
        var sourceGroups = input.Evidence.Sources
            .Where(source => !string.IsNullOrWhiteSpace(source.EvidenceId))
            .GroupBy(source => source.EvidenceId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        void Add(
            string candidateType,
            string candidateId,
            string? sourceApplication,
            string? authority,
            string? freshness,
            IReadOnlyList<string> citationIds,
            IReadOnlyList<string> evidenceIds,
            string? provenance,
            bool approved,
            ContextOmissionKind? omissionKind = null,
            string? omissionId = null,
            string? fallbackReason = null,
            string? fallbackReasonCode = null)
        {
            var omission = package.Omissions.FirstOrDefault(item =>
                (omissionKind is null || item.Kind == omissionKind) &&
                string.Equals(item.ClaimId, omissionId ?? candidateId, StringComparison.Ordinal));
            var reason = approved
                ? null
                : omission?.Reason ?? globalRejectionReason ?? fallbackReason ??
                    "The compiler did not record a candidate-specific rejection reason.";
            var reasonCode = approved
                ? null
                : omission is not null
                    ? "COMPILER_REJECTION"
                    : globalRejectionCode ?? fallbackReasonCode ?? "NO_COMPILER_OMISSION_RECORDED";
            decisions.Add(new ContextCandidateDecision(
                candidateType,
                candidateId,
                sourceApplication,
                authority,
                freshness,
                citationIds,
                evidenceIds,
                provenance,
                approved,
                reasonCode,
                reason));
        }

        foreach (var relationship in input.Evidence.Relationships)
        {
            var claimId = $"relationship:{relationship.RelationshipId}";
            var sources = input.Evidence.Sources
                .Where(source => relationship.EvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal))
                .ToArray();
            Add(
                "Graph",
                claimId,
                JoinDistinct(sources.Select(source => source.SourceSystem)),
                JoinDistinct(sources.Select(source => source.Authority)),
                null,
                relationship.CitationIds ?? Array.Empty<string>(),
                relationship.EvidenceIds,
                JoinDistinct(sources.Select(source => source.ProvenanceId)),
                package.Claims.Any(claim => string.Equals(claim.ClaimId, claimId, StringComparison.Ordinal)),
                omissionId: claimId);
        }

        foreach (var path in input.Evidence.Paths)
        {
            var claimId = $"path:{path.PathId}";
            var pathEvidenceIds = input.Evidence.Relationships
                .Where(relationship => path.RelationshipIds.Contains(relationship.RelationshipId, StringComparer.Ordinal))
                .SelectMany(relationship => relationship.EvidenceIds)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var sources = input.Evidence.Sources
                .Where(source => pathEvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal))
                .ToArray();
            Add(
                "Graph",
                claimId,
                JoinDistinct(sources.Select(source => source.SourceSystem)),
                JoinDistinct(sources.Select(source => source.Authority)),
                null,
                path.CitationIds ?? Array.Empty<string>(),
                pathEvidenceIds,
                JoinDistinct(sources.Select(source => source.ProvenanceId)),
                package.Claims.Any(claim => string.Equals(claim.ClaimId, claimId, StringComparison.Ordinal)),
                omissionId: claimId);
        }

        foreach (var chain in input.Evidence.Chains)
        {
            var sources = input.Evidence.Sources
                .Where(source => chain.SupportingEvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal))
                .ToArray();
            Add(
                "Graph",
                chain.ChainId,
                JoinDistinct(sources.Select(source => source.SourceSystem)),
                JoinDistinct(sources.Select(source => source.Authority)),
                null,
                chain.CitationIds,
                chain.SupportingEvidenceIds,
                JoinDistinct(sources.Select(source => source.ProvenanceId)),
                package.Claims.Any(claim => string.Equals(claim.ClaimId, chain.ChainId, StringComparison.Ordinal)),
                omissionId: chain.ChainId);
        }

        foreach (var source in input.Evidence.Sources)
        {
            var approved = package.Sources.Any(candidate =>
                string.Equals(candidate.EvidenceId, source.EvidenceId, StringComparison.Ordinal));
            string? fallbackReason = null;
            string? fallbackReasonCode = null;
            if (!approved)
            {
                if (!sourceGroups.TryGetValue(source.EvidenceId, out var group) ||
                    group.Any(candidate => !HasCompleteProvenance(candidate, input.Authorization.DecisionId)))
                {
                    fallbackReason = "The source record lacks complete provenance or current authorization binding.";
                    fallbackReasonCode = "NO_PROVENANCE";
                }
                else if (group.Skip(1).Any(candidate => !SameSource(group[0], candidate)))
                {
                    fallbackReason = "Conflicting source records share this evidence ID.";
                    fallbackReasonCode = "DUPLICATE_CANDIDATE";
                }
                else if (!IsSourceInScope(source, input.Scope))
                {
                    fallbackReason = "The source record is outside the requested source scope.";
                    fallbackReasonCode = "OUT_OF_SCOPE";
                }
                else
                {
                    fallbackReason = "No approved graph claim references this source record.";
                    fallbackReasonCode = "NOT_REFERENCED_BY_APPROVED_CLAIM";
                }
            }

            Add(
                "Source",
                source.EvidenceId,
                source.SourceSystem,
                source.Authority,
                source.ObservedAt?.ToString("O"),
                source.CitationId is null ? Array.Empty<string>() : [source.CitationId],
                [source.EvidenceId],
                source.ProvenanceId,
                approved,
                fallbackReason: fallbackReason,
                fallbackReasonCode: fallbackReasonCode);
        }

        foreach (var fact in input.FactEvidence?.Facts ?? Array.Empty<EngineeringFactEvidence>())
        {
            Add(
                "Fact",
                fact.FactId,
                fact.SourceApplication,
                fact.SourceAuthority.ToString(),
                fact.Freshness.ToString(),
                fact.CitationIds,
                fact.EvidenceIds,
                FormatProvenance(fact.Provenance),
                package.EngineeringFacts.Any(candidate =>
                    string.Equals(candidate.FactId, fact.FactId, StringComparison.Ordinal)),
                ContextOmissionKind.EngineeringFact);
        }

        foreach (var participation in input.ApplicationContext?.Participations ?? Array.Empty<ApplicationParticipationEvidence>())
        {
            Add(
                "Digest",
                participation.CandidateId,
                participation.SourceApplication,
                participation.SourceAuthority.ToString(),
                null,
                participation.CitationIds,
                participation.EvidenceIds,
                FormatProvenance(participation.Provenance),
                package.ApplicationParticipation.Any(candidate =>
                    string.Equals(candidate.CandidateId, participation.CandidateId, StringComparison.Ordinal)),
                ContextOmissionKind.ApplicationParticipation);
        }

        foreach (var passage in input.SourceEvidence?.Passages ?? Array.Empty<SourceEvidencePassage>())
        {
            Add(
                "Evidence",
                passage.PassageId,
                passage.SourceApplication,
                null,
                passage.Freshness,
                passage.CitationIds,
                passage.EvidenceIds,
                passage.ProvenanceId,
                package.SourceEvidencePassages.Any(candidate =>
                    string.Equals(candidate.PassageId, passage.PassageId, StringComparison.Ordinal)),
                ContextOmissionKind.SourceEvidencePassage);
        }

        return decisions;

        static string? JoinDistinct(IEnumerable<string?> values)
        {
            var distinctValues = values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            return distinctValues.Length == 0 ? null : string.Join(",", distinctValues);
        }

        static string FormatProvenance(EngineeringFactProvenance provenance) =>
            string.Join(
                ";",
                new[]
                {
                    $"provider={provenance.Provider}",
                    $"source={provenance.Source}",
                    $"nativeId={provenance.NativeId}",
                    $"nativeRevision={provenance.NativeRevision}",
                    $"executionId={provenance.SourceExecutionId}",
                    $"artifact={provenance.ArtifactReference}",
                    $"authority={provenance.Authority}"
                }.Where(value => !value.EndsWith("=", StringComparison.Ordinal)));
    }

    private static bool HasCompleteProvenance(
        EvidenceSourceReference source,
        string expectedDecisionId) =>
        !string.IsNullOrWhiteSpace(source.EvidenceId) &&
        !string.IsNullOrWhiteSpace(source.SourceType) &&
        !string.IsNullOrWhiteSpace(source.SourceSystem) &&
        !string.IsNullOrWhiteSpace(source.RecordId) &&
        !string.IsNullOrWhiteSpace(source.ProvenanceId) &&
        !string.IsNullOrWhiteSpace(source.Provider) &&
        !string.IsNullOrWhiteSpace(source.Authority) &&
        string.Equals(source.AuthorizationDecisionId, expectedDecisionId, StringComparison.Ordinal);

    private static bool SameSource(EvidenceSourceReference left, EvidenceSourceReference right) =>
        left == right;

    private static bool IsSourceEvidenceResultBoundToInput(
        SourceEvidenceRetrievalResult result,
        ContextCompilationInput input) =>
        !string.IsNullOrWhiteSpace(result.InvestigationId) &&
        string.Equals(result.InvestigationId, input.InvestigationId, StringComparison.Ordinal) &&
        result.SnapshotRevision >= 0 &&
        !string.IsNullOrWhiteSpace(result.SourceVersion) &&
        !string.IsNullOrWhiteSpace(result.AuthorizationDecisionId) &&
        string.Equals(result.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal) &&
        string.Equals(result.RequestId, input.RequestContext.RequestId, StringComparison.Ordinal) &&
        string.Equals(result.TraceId, input.RequestContext.TraceId, StringComparison.Ordinal);

    private static string? GetFactEvidenceResultBindingFailureReason(
        FactEvidenceRetrievalResult result,
        ContextCompilationInput input)
    {
        if (string.IsNullOrWhiteSpace(result.InvestigationId) ||
            !string.Equals(result.InvestigationId, input.InvestigationId, StringComparison.Ordinal))
            return "investigation ID does not match the active investigation";
        if (result.SnapshotRevision < 0)
            return "snapshot revision is missing or invalid";
        if (string.IsNullOrWhiteSpace(result.SourceVersion) ||
            !string.Equals(result.SourceVersion, input.Evidence.SourceVersion, StringComparison.Ordinal))
            return "source version does not match the graph retrieval result";
        if (string.IsNullOrWhiteSpace(result.OntologyVersion) ||
            !string.Equals(result.OntologyVersion, input.Evidence.OntologyVersion, StringComparison.Ordinal))
            return "ontology version does not match the graph retrieval result";
        if (!string.Equals(result.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal))
            return "authorization decision does not match the active decision";
        if (!string.Equals(result.RequestId, input.RequestContext.RequestId, StringComparison.Ordinal))
            return "request ID does not match the active request";
        if (!string.Equals(result.TraceId, input.RequestContext.TraceId, StringComparison.Ordinal))
            return "trace ID does not match the active trace";
        return null;
    }

    private static bool RequiresWindchillSapRelationship(
        EngineeringFactEvidence fact,
        ContextCompilationInput input) =>
        string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
        input.WorkloadPlan is { } workload &&
        workload.SourceApplications.Contains("Windchill", StringComparer.OrdinalIgnoreCase) &&
        workload.SourceApplications.Contains("SAP", StringComparer.OrdinalIgnoreCase) &&
        input.WindchillSapRelationshipResolution?.ResolutionState is "resolved" or "unresolved" or "ambiguous" &&
        workload.FieldIds.Any(fieldId =>
            fieldId.StartsWith("sap.stock.", StringComparison.Ordinal) ||
            fieldId.StartsWith("sap.material-movement.", StringComparison.Ordinal) ||
            fieldId is "sap.material.material-number" or
                "sap.material.preferred-product-id" or
                "sap.material.material-type");

    private static bool IsFactSupportedByResolvedRelationship(
        EngineeringFactEvidence fact,
        ContextCompilationInput input)
    {
        var resolution = GetBoundFactRelationshipResolution(input);
        if (resolution is null ||
            !string.Equals(resolution.ResolutionState, "resolved", StringComparison.Ordinal))
        {
            return false;
        }

        return GetBoundFactRelationshipMappings(input).Any(mapping =>
            string.Equals(mapping.TargetApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(mapping.TargetEntityId, fact.SourceEntityId, StringComparison.Ordinal) &&
            mapping.EvidenceIds.Count > 0 &&
            mapping.CitationIds.Count > 0);
    }

    private static WindchillCodebeamerRelationshipResolutionEvidence?
        GetBoundFactCodebeamerRelationshipResolution(
            ContextCompilationInput input,
            IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence> mappings)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            result.WindchillCodebeamerRelationshipResolution is not { } retrievalResolution ||
            input.WindchillCodebeamerRelationshipResolution is not { } resolution ||
            !RelationshipResolutionMatches(
                resolution.ResolutionState,
                resolution.TargetEntityIds,
                resolution.CandidateEntityIds,
                resolution.CatalogVersion,
                resolution.ResolverVersion,
                resolution.InvestigationId,
                resolution.SnapshotRevision,
                resolution.AuthorizationDecisionId,
                resolution.RequestId,
                resolution.TraceId,
                retrievalResolution.ResolutionState,
                retrievalResolution.TargetEntityIds,
                retrievalResolution.CandidateEntityIds,
                retrievalResolution.CatalogVersion,
                retrievalResolution.ResolverVersion,
                retrievalResolution.InvestigationId,
                retrievalResolution.SnapshotRevision,
                retrievalResolution.AuthorizationDecisionId,
                retrievalResolution.RequestId,
                retrievalResolution.TraceId,
                result,
                "windchill-codebeamer-v2") ||
            !HasValidRelationshipResolutionState(
                resolution.ResolutionState,
                resolution.TargetEntityIds,
                resolution.CandidateEntityIds,
                mappings.Select(mapping => mapping.TargetEntityId)))
        {
            return null;
        }

        return resolution with
        {
            TargetEntityIds = Array.AsReadOnly(
                resolution.TargetEntityIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()),
            CandidateEntityIds = Array.AsReadOnly(
                resolution.CandidateEntityIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray())
        };
    }

    private static IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence>
        GetBoundFactCodebeamerRelationshipMappings(
            ContextCompilationInput input,
            IReadOnlyList<EngineeringFactEvidence> acceptedFacts)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            result.WindchillCodebeamerRelationshipResolution is not { } resolution ||
            input.WindchillCodebeamerRelationshipResolution is not { } suppliedResolution ||
            suppliedResolution.ResolutionState != resolution.ResolutionState ||
            resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            input.WindchillCodebeamerRelationshipMappings is not { } suppliedMappings ||
            result.WindchillCodebeamerRelationshipMappings is not { } resultMappings)
        {
            return Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>();
        }

        return resultMappings
            .Where(mapping =>
                mapping is not null &&
                suppliedMappings.Any(supplied => SameMapping(supplied, mapping)) &&
                IsBoundPartnerMapping(
                    input,
                    result,
                    acceptedFacts,
                    mapping.MappingId,
                    mapping.RuleId,
                    mapping.CanonicalType,
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId,
                    mapping.ResolutionMethod,
                    mapping.SourceFieldPath,
                    mapping.TargetFieldPath,
                    mapping.SourceValue,
                    mapping.TargetValue,
                    mapping.SourceEvidenceIds,
                    mapping.TargetEvidenceIds,
                    mapping.SourceCitationIds,
                    mapping.TargetCitationIds,
                    mapping.EvidenceIds,
                    mapping.CitationIds,
                    mapping.CatalogVersion,
                    mapping.ResolverVersion,
                    mapping.InvestigationId,
                    mapping.SnapshotRevision,
                    mapping.SourceVersion,
                    mapping.OntologyVersion,
                    mapping.AuthorizationDecisionId,
                    mapping.RequestId,
                    mapping.TraceId,
                    input.Subject,
                    resolution.TargetEntityIds,
                    "WC_CODEBEAMER_PART_REQUIREMENT",
                    "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
                    "windchill",
                    "codebeamer",
                    "windchill-codebeamer-v2",
                    resolution.CatalogVersion,
                    resolution.ResolverVersion,
                    trimmedExactValues: true))
            .ToArray();
    }

    private static WindchillConfigitRelationshipResolutionEvidence?
        GetBoundFactConfigitRelationshipResolution(
            ContextCompilationInput input,
            IReadOnlyList<WindchillConfigitRelationshipMappingEvidence> mappings)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            result.WindchillConfigitRelationshipResolution is not { } retrievalResolution ||
            input.WindchillConfigitRelationshipResolution is not { } resolution ||
            !RelationshipResolutionMatches(
                resolution.ResolutionState,
                resolution.TargetEntityIds,
                resolution.CandidateEntityIds,
                resolution.CatalogVersion,
                resolution.ResolverVersion,
                resolution.InvestigationId,
                resolution.SnapshotRevision,
                resolution.AuthorizationDecisionId,
                resolution.RequestId,
                resolution.TraceId,
                retrievalResolution.ResolutionState,
                retrievalResolution.TargetEntityIds,
                retrievalResolution.CandidateEntityIds,
                retrievalResolution.CatalogVersion,
                retrievalResolution.ResolverVersion,
                retrievalResolution.InvestigationId,
                retrievalResolution.SnapshotRevision,
                retrievalResolution.AuthorizationDecisionId,
                retrievalResolution.RequestId,
                retrievalResolution.TraceId,
                result,
                "windchill-configit-v1") ||
            !HasValidRelationshipResolutionState(
                resolution.ResolutionState,
                resolution.TargetEntityIds,
                resolution.CandidateEntityIds,
                mappings.Select(mapping => mapping.TargetEntityId)))
        {
            return null;
        }

        return resolution with
        {
            TargetEntityIds = Array.AsReadOnly(
                resolution.TargetEntityIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()),
            CandidateEntityIds = Array.AsReadOnly(
                resolution.CandidateEntityIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray())
        };
    }

    private static IReadOnlyList<WindchillConfigitRelationshipMappingEvidence>
        GetBoundFactConfigitRelationshipMappings(
            ContextCompilationInput input,
            IReadOnlyList<EngineeringFactEvidence> acceptedFacts)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            result.WindchillConfigitRelationshipResolution is not { } resolution ||
            input.WindchillConfigitRelationshipResolution is not { } suppliedResolution ||
            suppliedResolution.ResolutionState != resolution.ResolutionState ||
            resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            input.WindchillConfigitRelationshipMappings is not { } suppliedMappings ||
            result.WindchillConfigitRelationshipMappings is not { } resultMappings)
        {
            return Array.Empty<WindchillConfigitRelationshipMappingEvidence>();
        }

        return resultMappings
            .Where(mapping =>
                mapping is not null &&
                suppliedMappings.Any(supplied => SameMapping(supplied, mapping)) &&
                IsBoundPartnerMapping(
                    input,
                    result,
                    acceptedFacts,
                    mapping.MappingId,
                    mapping.RuleId,
                    mapping.CanonicalType,
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId,
                    mapping.ResolutionMethod,
                    mapping.SourceFieldPath,
                    mapping.TargetFieldPath,
                    mapping.SourceValue,
                    mapping.TargetValue,
                    mapping.SourceEvidenceIds,
                    mapping.TargetEvidenceIds,
                    mapping.SourceCitationIds,
                    mapping.TargetCitationIds,
                    mapping.EvidenceIds,
                    mapping.CitationIds,
                    mapping.CatalogVersion,
                    mapping.ResolverVersion,
                    mapping.InvestigationId,
                    mapping.SnapshotRevision,
                    mapping.SourceVersion,
                    mapping.OntologyVersion,
                    mapping.AuthorizationDecisionId,
                    mapping.RequestId,
                    mapping.TraceId,
                    input.Subject,
                    resolution.TargetEntityIds,
                    "WC_CONFIGIT_PART_FACT_SCOPE",
                    "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
                    "windchill",
                    "configit",
                    "windchill-configit-v1",
                    resolution.CatalogVersion,
                    resolution.ResolverVersion,
                    trimmedExactValues: true))
            .ToArray();
    }

    private static bool RelationshipResolutionMatches(
        string state,
        IReadOnlyList<string> targetEntityIds,
        IReadOnlyList<string> candidateEntityIds,
        string catalogVersion,
        string resolverVersion,
        string? investigationId,
        int? snapshotRevision,
        string? authorizationDecisionId,
        string? requestId,
        string? traceId,
        string retrievalState,
        IReadOnlyList<string> retrievalTargetEntityIds,
        IReadOnlyList<string> retrievalCandidateEntityIds,
        string retrievalCatalogVersion,
        string retrievalResolverVersion,
        string? retrievalInvestigationId,
        int? retrievalSnapshotRevision,
        string? retrievalAuthorizationDecisionId,
        string? retrievalRequestId,
        string? retrievalTraceId,
        FactEvidenceRetrievalResult result,
        string expectedCatalogVersion) =>
        state == retrievalState &&
        catalogVersion == retrievalCatalogVersion &&
        resolverVersion == retrievalResolverVersion &&
        catalogVersion == expectedCatalogVersion &&
        targetEntityIds is not null &&
        candidateEntityIds is not null &&
        targetEntityIds.SequenceEqual(retrievalTargetEntityIds, StringComparer.Ordinal) &&
        candidateEntityIds.SequenceEqual(retrievalCandidateEntityIds, StringComparer.Ordinal) &&
        !string.IsNullOrWhiteSpace(catalogVersion) &&
        !string.IsNullOrWhiteSpace(resolverVersion) &&
        investigationId == result.InvestigationId &&
        snapshotRevision == result.SnapshotRevision &&
        authorizationDecisionId == result.AuthorizationDecisionId &&
        requestId == result.RequestId &&
        traceId == result.TraceId &&
        (retrievalInvestigationId is null || retrievalInvestigationId == result.InvestigationId) &&
        (retrievalSnapshotRevision is null || retrievalSnapshotRevision == result.SnapshotRevision) &&
        (retrievalAuthorizationDecisionId is null ||
         retrievalAuthorizationDecisionId == result.AuthorizationDecisionId) &&
        (retrievalRequestId is null || retrievalRequestId == result.RequestId) &&
        (retrievalTraceId is null || retrievalTraceId == result.TraceId);

    private static bool HasValidRelationshipResolutionState(
        string state,
        IReadOnlyList<string> targetEntityIds,
        IReadOnlyList<string> candidateEntityIds,
        IEnumerable<string> mappedTargetIds)
    {
        if (targetEntityIds is null ||
            candidateEntityIds is null ||
            targetEntityIds.Any(string.IsNullOrWhiteSpace) ||
            candidateEntityIds.Any(string.IsNullOrWhiteSpace) ||
            !targetEntityIds.All(candidateEntityIds.Contains))
        {
            return false;
        }

        return state switch
        {
            "assumed" => targetEntityIds.Count > 0,
            "unresolved" or "not-applicable" => targetEntityIds.Count == 0,
            "resolved" or "ambiguous" => targetEntityIds.Count > 0 &&
                                         targetEntityIds.All(id => mappedTargetIds.Contains(id, StringComparer.Ordinal)),
            _ => false
        };
    }

    private static bool IsBoundPartnerMapping(
        ContextCompilationInput input,
        FactEvidenceRetrievalResult result,
        IReadOnlyList<EngineeringFactEvidence> acceptedFacts,
        string? mappingId,
        string? ruleId,
        string? canonicalType,
        string? sourceApplication,
        string? sourceEntityId,
        string? targetApplication,
        string? targetEntityId,
        string? resolutionMethod,
        string? sourceFieldPath,
        string? targetFieldPath,
        string? sourceValue,
        string? targetValue,
        IReadOnlyList<string>? sourceEvidenceIds,
        IReadOnlyList<string>? targetEvidenceIds,
        IReadOnlyList<string>? sourceCitationIds,
        IReadOnlyList<string>? targetCitationIds,
        IReadOnlyList<string>? evidenceIds,
        IReadOnlyList<string>? citationIds,
        string? catalogVersion,
        string? resolverVersion,
        string? investigationId,
        int? snapshotRevision,
        string? sourceVersion,
        string? ontologyVersion,
        string? authorizationDecisionId,
        string? requestId,
        string? traceId,
        ResolvedEntity? subject,
        IReadOnlyList<string> targetEntityIds,
        string expectedRuleId,
        string expectedCanonicalType,
        string expectedSourceApplication,
        string expectedTargetApplication,
        string expectedCatalogVersion,
        string resolutionCatalogVersion,
        string resolutionResolverVersion,
        bool trimmedExactValues) =>
        !string.IsNullOrWhiteSpace(mappingId) &&
        ruleId == expectedRuleId &&
        canonicalType == expectedCanonicalType &&
        string.Equals(sourceApplication, expectedSourceApplication, StringComparison.Ordinal) &&
        string.Equals(targetApplication, expectedTargetApplication, StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(sourceEntityId) &&
        !string.IsNullOrWhiteSpace(targetEntityId) &&
        targetEntityIds.Contains(targetEntityId, StringComparer.Ordinal) &&
        resolutionMethod == "approved-field-wiring" &&
        !string.IsNullOrWhiteSpace(sourceFieldPath) &&
        !string.IsNullOrWhiteSpace(targetFieldPath) &&
        !string.IsNullOrWhiteSpace(sourceValue) &&
        !string.IsNullOrWhiteSpace(targetValue) &&
        catalogVersion == expectedCatalogVersion &&
        catalogVersion == resolutionCatalogVersion &&
        resolverVersion == resolutionResolverVersion &&
        (investigationId is null || investigationId == result.InvestigationId) &&
        (snapshotRevision is null || snapshotRevision == result.SnapshotRevision) &&
        (sourceVersion is null || sourceVersion == result.SourceVersion) &&
        (ontologyVersion is null || ontologyVersion == result.OntologyVersion) &&
        (authorizationDecisionId is null || authorizationDecisionId == result.AuthorizationDecisionId) &&
        (requestId is null || requestId == result.RequestId) &&
        (traceId is null || traceId == result.TraceId) &&
        HasValidMappingEvidence(evidenceIds, citationIds) &&
        HasValidMappingEvidence(sourceEvidenceIds, sourceCitationIds) &&
        HasValidMappingEvidence(targetEvidenceIds, targetCitationIds) &&
        sourceEvidenceIds!.All(evidenceIds!.Contains) &&
        targetEvidenceIds!.All(evidenceIds!.Contains) &&
        sourceCitationIds!.All(citationIds!.Contains) &&
        targetCitationIds!.All(citationIds!.Contains) &&
        evidenceIds!.All(id => sourceEvidenceIds!.Contains(id) || targetEvidenceIds!.Contains(id)) &&
        citationIds!.All(id => sourceCitationIds!.Contains(id) || targetCitationIds!.Contains(id)) &&
        IsSelectedRelationshipEndpoint(
            subject,
            sourceEntityId!,
            targetEntityId!,
            expectedTargetApplication) &&
        HasAcceptedMappingEndpoint(
            input,
            result,
            acceptedFacts,
            sourceApplication!,
            sourceEntityId!,
            sourceFieldPath!,
            sourceValue!,
            sourceEvidenceIds!,
            sourceCitationIds!,
            trimmedExactValues) &&
        HasAcceptedMappingEndpoint(
            input,
            result,
            acceptedFacts,
            targetApplication!,
            targetEntityId!,
            targetFieldPath!,
            targetValue!,
            targetEvidenceIds!,
            targetCitationIds!,
            trimmedExactValues);

    private static bool IsSelectedRelationshipEndpoint(
        ResolvedEntity? subject,
        string sourceEntityId,
        string targetEntityId,
        string targetApplication) =>
        subject is not null &&
        !string.IsNullOrWhiteSpace(subject.CanonicalId) &&
        ((string.Equals(subject.System, "windchill", StringComparison.OrdinalIgnoreCase) ||
          string.Equals(subject.System, "plm", StringComparison.OrdinalIgnoreCase)) &&
         string.Equals(subject.CanonicalId, sourceEntityId, StringComparison.Ordinal) ||
         string.Equals(subject.System, targetApplication, StringComparison.OrdinalIgnoreCase) &&
         string.Equals(subject.CanonicalId, targetEntityId, StringComparison.Ordinal));

    private static bool HasAcceptedMappingEndpoint(
        ContextCompilationInput input,
        FactEvidenceRetrievalResult result,
        IReadOnlyList<EngineeringFactEvidence> acceptedFacts,
        string application,
        string entityId,
        string fieldPath,
        string value,
        IReadOnlyList<string> evidenceIds,
        IReadOnlyList<string> citationIds,
        bool trimmedExactValues) =>
        result.AuthoritativeEntityIds is { } authoritativeEntityIds &&
        authoritativeEntityIds.Contains(entityId, StringComparer.Ordinal) &&
        acceptedFacts.Any(fact =>
            string.Equals(fact.SourceApplication, application, StringComparison.Ordinal) &&
            fact.SourceEntityId == entityId &&
            fact.SourceFieldName == fieldPath &&
            fact.InvestigationId == input.InvestigationId &&
            fact.SnapshotRevision == result.SnapshotRevision &&
            fact.AuthorizationDecisionId == input.Authorization.DecisionId &&
            fact.CitationEligible &&
            fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
            fact.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative &&
            string.Equals(fact.Provenance.Source, application, StringComparison.Ordinal) &&
            fact.ExactSourceValue.ValueKind == JsonValueKind.String &&
            string.Equals(
                trimmedExactValues ? fact.ExactSourceValue.GetString()?.Trim() : fact.ExactSourceValue.GetString(),
                trimmedExactValues ? value.Trim() : value,
                StringComparison.Ordinal) &&
            fact.EvidenceIds is not null &&
            fact.CitationIds is not null &&
            evidenceIds.All(fact.EvidenceIds.Contains) &&
            citationIds.All(fact.CitationIds.Contains));

    private static bool HasValidMappingEvidence(
        IReadOnlyList<string>? evidenceIds,
        IReadOnlyList<string>? citationIds) =>
        evidenceIds is { Count: > 0 } &&
        citationIds is { Count: > 0 } &&
        evidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
        citationIds.All(id => !string.IsNullOrWhiteSpace(id));

    private static bool SameMapping<TMapping>(TMapping? left, TMapping right)
        where TMapping : class =>
        left is not null &&
        string.Equals(
            JsonSerializer.Serialize(left),
            JsonSerializer.Serialize(right),
            StringComparison.Ordinal);

    private static WindchillSapRelationshipResolutionEvidence? GetBoundFactRelationshipResolution(
        ContextCompilationInput input)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            result.WindchillSapRelationshipResolution is not { } retrievalResolution ||
            input.WindchillSapRelationshipResolution is not { } resolution ||
            !string.Equals(
                resolution.ResolutionState,
                retrievalResolution.ResolutionState,
                StringComparison.Ordinal) ||
            !string.Equals(
                resolution.CatalogVersion,
                retrievalResolution.CatalogVersion,
                StringComparison.Ordinal) ||
            !string.Equals(
                resolution.ResolverVersion,
                retrievalResolution.ResolverVersion,
                StringComparison.Ordinal) ||
            !resolution.CandidateEntityIds.SequenceEqual(
                retrievalResolution.CandidateEntityIds,
                StringComparer.Ordinal) ||
            !string.Equals(
                JsonSerializer.Serialize(resolution.FuzzyCandidates),
                JsonSerializer.Serialize(retrievalResolution.FuzzyCandidates),
                StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(resolution.CatalogVersion) ||
            string.IsNullOrWhiteSpace(resolution.ResolverVersion) ||
            resolution.ResolutionState is not ("resolved" or "unresolved" or "ambiguous" or "not-applicable"))
        {
            return null;
        }

        return resolution with
        {
            CandidateEntityIds = Array.AsReadOnly(
                resolution.CandidateEntityIds.Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray()),
            FuzzyCandidates = Array.AsReadOnly(resolution.FuzzyCandidates
                .Where(candidate =>
                    !string.IsNullOrWhiteSpace(candidate.SourceEntityId) &&
                    !string.IsNullOrWhiteSpace(candidate.TargetEntityId) &&
                    !string.IsNullOrWhiteSpace(candidate.SourceFieldPath) &&
                    !string.IsNullOrWhiteSpace(candidate.TargetFieldPath) &&
                    !string.IsNullOrWhiteSpace(candidate.SourceValue) &&
                    !string.IsNullOrWhiteSpace(candidate.TargetValue) &&
                    double.IsFinite(candidate.Score) &&
                    candidate.Score is >= 0 and <= 1 &&
                    string.Equals(candidate.CatalogVersion, resolution.CatalogVersion, StringComparison.Ordinal) &&
                    string.Equals(candidate.ResolverVersion, resolution.ResolverVersion, StringComparison.Ordinal))
                .ToArray())
        };
    }

    private static IReadOnlyList<WindchillSapRelationshipMappingEvidence> GetBoundFactRelationshipMappings(
        ContextCompilationInput input)
    {
        if (input.FactEvidence is not { } result ||
            GetFactEvidenceResultBindingFailureReason(result, input) is not null ||
            GetBoundFactRelationshipResolution(input) is not { } resolution ||
            result.RelationshipMappings is null)
        {
            return Array.Empty<WindchillSapRelationshipMappingEvidence>();
        }

        return result.RelationshipMappings
            .Where(mapping =>
                !string.IsNullOrWhiteSpace(mapping.MappingId) &&
                !string.IsNullOrWhiteSpace(mapping.SourceEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.TargetEntityId) &&
                string.Equals(mapping.SourceApplication, "Windchill", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(mapping.TargetApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(mapping.ResolutionMethod) &&
                !string.IsNullOrWhiteSpace(mapping.SourceFieldPath) &&
                !string.IsNullOrWhiteSpace(mapping.TargetFieldPath) &&
                !string.IsNullOrWhiteSpace(mapping.SourceValue) &&
                !string.IsNullOrWhiteSpace(mapping.TargetValue) &&
                !string.IsNullOrWhiteSpace(mapping.CatalogVersion) &&
                string.Equals(mapping.CatalogVersion, resolution.CatalogVersion, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(mapping.ResolverVersion) &&
                string.Equals(mapping.ResolverVersion, resolution.ResolverVersion, StringComparison.Ordinal) &&
                mapping.Provenance is not null &&
                mapping.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative &&
                mapping.EvidenceIds is { Count: > 0 } &&
                mapping.CitationIds is { Count: > 0 } &&
                mapping.SourceEvidenceIds is { Count: > 0 } &&
                mapping.TargetEvidenceIds is { Count: > 0 } &&
                mapping.SourceCitationIds is { Count: > 0 } &&
                mapping.TargetCitationIds is { Count: > 0 } &&
                mapping.EvidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.CitationIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.SourceEvidenceIds.Concat(mapping.TargetEvidenceIds)
                    .All(id => mapping.EvidenceIds.Contains(id, StringComparer.Ordinal)) &&
                mapping.SourceCitationIds.Concat(mapping.TargetCitationIds)
                    .All(id => mapping.CitationIds.Contains(id, StringComparer.Ordinal)) &&
                mapping.InvestigationId == result.InvestigationId &&
                mapping.SnapshotRevision == result.SnapshotRevision &&
                mapping.SourceVersion == result.SourceVersion &&
                mapping.OntologyVersion == result.OntologyVersion &&
                mapping.AuthorizationDecisionId == result.AuthorizationDecisionId &&
                mapping.RequestId == result.RequestId &&
                mapping.TraceId == result.TraceId)
            .ToArray();
    }

    private static IReadOnlyList<EvidenceSourceReference> CreateRelationshipMappingSources(
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> mappings,
        string authorizationDecisionId)
    {
        var sources = new List<EvidenceSourceReference>();
        foreach (var mapping in mappings)
        {
            for (var index = 0; index < mapping.EvidenceIds.Count; index++)
            {
                var citationId = mapping.CitationIds[index % mapping.CitationIds.Count];
                sources.Add(new EvidenceSourceReference(
                    mapping.EvidenceIds[index],
                    "relationship-mapping",
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.Provenance.NativeRevision,
                    null,
                    null,
                    mapping.MappingId,
                    authorizationDecisionId,
                    citationId,
                    mapping.Provenance.Authority.ToString(),
                    mapping.Provenance.Provider,
                    mapping.Provenance.ObservedAt));
            }
        }

        return sources
            .GroupBy(
                source => $"{source.EvidenceId}\u001f{source.CitationId}",
                StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
    }

    private static HashSet<string>? SelectRequestedFactIds(
        IEnumerable<EngineeringFactEvidence> facts,
        ContextCompilationInput input)
    {
        var sourceApplications = ExplicitOnePerApplicationSources(input);
        if (sourceApplications is null) return null;

        var requestedApplications = sourceApplications
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return facts
            .Where(fact => requestedApplications.Contains(fact.SourceApplication))
            .GroupBy(fact => fact.SourceApplication, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group
                .OrderByDescending(FactRoleSelectionPriority)
                .ThenByDescending(FactValueSelectionPriority)
                .ThenBy(fact => fact.FieldId, StringComparer.Ordinal)
                .ThenBy(fact => fact.FactId, StringComparer.Ordinal)
                .Take(1))
            .Select(fact => fact.FactId)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string>? SelectRequestedParticipationIds(
        IReadOnlyList<ApplicationParticipationEvidence> participations,
        IReadOnlyList<EngineeringFactEvidence> selectedFacts,
        ContextCompilationInput input)
    {
        var sourceApplications = ExplicitOnePerApplicationSources(input);
        if (sourceApplications is null) return null;

        var requestedApplications = sourceApplications
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return participations
            .Where(participation => requestedApplications.Contains(participation.SourceApplication))
            .GroupBy(participation => participation.SourceApplication, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group =>
            {
                var relevantEntityIds = selectedFacts
                    .Where(fact => string.Equals(
                        fact.SourceApplication,
                        group.Key,
                        StringComparison.OrdinalIgnoreCase))
                    .SelectMany(fact => new[] { fact.SubjectId, fact.SourceEntityId })
                    .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
                    .ToHashSet(StringComparer.Ordinal);
                var entityMatches = group
                    .Where(participation => participation.CanonicalEntityIds.Any(relevantEntityIds.Contains))
                    .ToArray();
                IEnumerable<ApplicationParticipationEvidence> candidates =
                    entityMatches.Length > 0 ? entityMatches : group;
                return candidates
                    .OrderByDescending(participation =>
                        participation.SourceOperationStatus == SourceOperationStatus.Succeeded)
                    .ThenBy(participation => participation.CandidateId, StringComparer.Ordinal)
                    .Take(1);
            })
            .Select(participation => participation.CandidateId)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IReadOnlyList<string>? ExplicitOnePerApplicationSources(
        ContextCompilationInput input)
    {
        if (input.WorkloadPlan is not { ExplicitOnePerApplication: true } workload ||
            workload.SourceApplications.Count == 0)
        {
            return null;
        }

        return workload.SourceApplications;
    }

    private static int FactRoleSelectionPriority(EngineeringFactEvidence fact) =>
        fact.FactRole switch
        {
            EngineeringFactRole.Metric => 5,
            EngineeringFactRole.TransactionDelta => 4,
            EngineeringFactRole.SnapshotBalance => 3,
            EngineeringFactRole.Transaction => 2,
            EngineeringFactRole.EntityAttribute => 1,
            EngineeringFactRole.DerivedValue => 0,
            EngineeringFactRole.EntityIdentity => -1,
            _ => 0
        };

    private static int FactValueSelectionPriority(EngineeringFactEvidence fact) =>
        fact.ValueType switch
        {
            EngineeringFactValueType.Quantity or EngineeringFactValueType.Money or EngineeringFactValueType.Scalar => 2,
            EngineeringFactValueType.Boolean or EngineeringFactValueType.Date or EngineeringFactValueType.Status => 1,
            _ => 0
        };

    private static bool IsApplicationContextResultBoundToInput(
        ApplicationContextRetrievalResult result,
        ContextCompilationInput input) =>
        !string.IsNullOrWhiteSpace(result.InvestigationId) &&
        string.Equals(result.InvestigationId, input.InvestigationId, StringComparison.Ordinal) &&
        result.SnapshotRevision >= 0 &&
        !string.IsNullOrWhiteSpace(result.SourceVersion) &&
        string.Equals(result.SourceVersion, input.Evidence.SourceVersion, StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(result.OntologyVersion) &&
        string.Equals(result.OntologyVersion, input.Evidence.OntologyVersion, StringComparison.Ordinal) &&
        string.Equals(result.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal) &&
        string.Equals(result.RequestId, input.RequestContext.RequestId, StringComparison.Ordinal) &&
        string.Equals(result.TraceId, input.RequestContext.TraceId, StringComparison.Ordinal);

    private static string? GetFactBindingFailureReason(
        EngineeringFactEvidence fact,
        FactEvidenceRetrievalResult result,
        ContextCompilationInput input,
        IReadOnlySet<string> approvedEntityIds)
    {
        if (!string.Equals(fact.ContractVersion, "1.0", StringComparison.Ordinal))
            return "contract version is unsupported";
        if (string.IsNullOrWhiteSpace(fact.FactId))
            return "stable fact ID is missing";
        if (!string.Equals(fact.InvestigationId, input.InvestigationId, StringComparison.Ordinal))
            return "investigation ID does not match the active investigation";
        if (fact.SnapshotRevision != result.SnapshotRevision ||
            (fact.InvestigationRevision is not null && fact.InvestigationRevision != result.SnapshotRevision))
            return "snapshot revision does not match the fact retrieval result";
        if (fact.SubjectId is not { Length: > 0 } subjectId ||
            (!approvedEntityIds.Contains(subjectId) &&
             !(result.AuthoritativeEntityIds ?? Array.Empty<string>())
                 .Contains(fact.SourceEntityId, StringComparer.Ordinal)))
            return "subject entity is not part of the approved context or authoritative retrieval result";
        if (string.IsNullOrWhiteSpace(fact.SourceApplication))
            return "source application is missing";
        if (string.IsNullOrWhiteSpace(fact.SourceEntityId))
            return "source entity ID is missing";
        if (string.IsNullOrWhiteSpace(fact.CanonicalEntityKind))
            return "canonical entity kind is missing";
        if (string.IsNullOrWhiteSpace(fact.FieldId))
            return "source field ID is missing";
        if (string.IsNullOrWhiteSpace(fact.SourceFieldName))
            return "source field name is missing";
        if (fact.ExactSourceValue.ValueKind == JsonValueKind.Undefined)
            return "exact source value is missing";
        if (!string.Equals(fact.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal))
            return "authorization decision does not match the active decision";
        var trustedSnapshotStockFact = IsTrustedSnapshotStockFact(fact, result, input);
        if (!trustedSnapshotStockFact &&
            (fact.EvidenceIds is not { Count: > 0 } ||
             fact.EvidenceIds.Any(string.IsNullOrWhiteSpace)))
            return "evidence IDs are missing or invalid";
        if (!fact.CitationEligible && !trustedSnapshotStockFact)
            return "citation eligibility is false";
        if (!trustedSnapshotStockFact &&
            (fact.CitationIds is not { Count: > 0 } ||
             fact.CitationIds.Any(string.IsNullOrWhiteSpace)))
            return "citation IDs are missing or invalid";
        if (!HasCompleteFactProvenance(fact))
            return "source provenance is missing or inconsistent with the fact";
        return null;
    }

    private static bool IsTrustedSnapshotStockFact(
        EngineeringFactEvidence fact,
        FactEvidenceRetrievalResult result,
        ContextCompilationInput input)
    {
        var resolution = input.RelationshipResolution;
        var sourceNativeId = fact.SourceNativeId;
        if (resolution is null ||
            resolution.Source is null ||
            resolution.Relationship is null ||
            resolution.RecordResolution is null ||
            resolution.Binding is null ||
            resolution.Targets is null ||
            fact.Provenance is null ||
            !IsFallbackStockFactBoundToResolvedMaterial(fact, resolution, input.Subject?.CanonicalId) ||
            !string.Equals(resolution.ContractVersion, "1.0", StringComparison.Ordinal) ||
            !string.Equals(resolution.Status, "resolved", StringComparison.Ordinal) ||
            !string.Equals(resolution.RecordResolution.Status, "resolved", StringComparison.Ordinal) ||
            !string.Equals(resolution.Relationship.CatalogRuleId, "WC_SAP_PART_MATERIAL", StringComparison.Ordinal) ||
            !string.Equals(resolution.Source.Application, "Windchill", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolution.Source.CanonicalKind, "part", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolution.Source.CanonicalId, input.Subject?.CanonicalId, StringComparison.Ordinal) ||
            !string.Equals(resolution.Binding.InvestigationId, input.InvestigationId, StringComparison.Ordinal) ||
            resolution.Binding.SnapshotRevision != result.SnapshotRevision ||
            !string.Equals(resolution.Binding.SourceVersion, result.SourceVersion, StringComparison.Ordinal) ||
            !string.Equals(resolution.Binding.OntologyVersion, result.OntologyVersion, StringComparison.Ordinal) ||
            !string.Equals(resolution.Binding.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal) ||
            !string.Equals(resolution.Binding.RequestId, input.RequestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(resolution.Binding.TraceId, input.RequestContext.TraceId, StringComparison.Ordinal))
        {
            return false;
        }

        return true;
    }

    private static bool IsFallbackStockFactBoundToResolvedMaterial(
        EngineeringFactEvidence fact,
        RelationshipResolutionResult resolution,
        string? subjectCanonicalId)
    {
        var sourceNativeId = fact.SourceNativeId;
        return string.Equals(fact.SourceApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(fact.NativeRecordKind, "stock-metric", StringComparison.OrdinalIgnoreCase) &&
               fact.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal) &&
               fact.Freshness == EngineeringFactFreshness.Current &&
               fact.DerivationStatus == EngineeringFactDerivationStatus.Fallback &&
               fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
               !fact.CitationEligible &&
               fact.EvidenceIds is not { Count: > 0 } &&
               fact.CitationIds is not { Count: > 0 } &&
               !string.IsNullOrWhiteSpace(sourceNativeId) &&
               fact.Provenance is not null &&
               string.Equals(sourceNativeId, fact.Provenance.NativeId, StringComparison.Ordinal) &&
               string.Equals(resolution.ContractVersion, "1.0", StringComparison.Ordinal) &&
               resolution.Source is not null &&
               resolution.Relationship is not null &&
               resolution.RecordResolution is not null &&
               resolution.RecordResolution.SelectedTargetIds is not null &&
               resolution.Targets is not null &&
               resolution.Targets.Any(target =>
                   target is not null &&
                   string.Equals(target.Application, "SAP", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(target.CanonicalKind, "material", StringComparison.OrdinalIgnoreCase) &&
                   resolution.RecordResolution.SelectedTargetIds.Contains(target.CanonicalId, StringComparer.Ordinal) &&
                   !string.IsNullOrWhiteSpace(target.NativeId) &&
                   sourceNativeId.StartsWith($"{target.NativeId}:", StringComparison.Ordinal)) &&
               string.Equals(resolution.Source.Application, "Windchill", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(resolution.Source.CanonicalKind, "part", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(resolution.Source.CanonicalId, subjectCanonicalId, StringComparison.Ordinal) &&
               string.Equals(resolution.Relationship.CatalogRuleId, "WC_SAP_PART_MATERIAL", StringComparison.Ordinal) &&
               string.Equals(resolution.Status, "resolved", StringComparison.Ordinal) &&
               string.Equals(resolution.RecordResolution.Status, "resolved", StringComparison.Ordinal);
    }

    private static bool HasCompleteFactProvenance(EngineeringFactEvidence fact) =>
        fact.Provenance is not null &&
        !string.IsNullOrWhiteSpace(fact.Provenance.Source) &&
        string.Equals(fact.Provenance.Source, fact.SourceApplication, StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(fact.Provenance.Provider) &&
        !string.IsNullOrWhiteSpace(fact.Provenance.NativeId) &&
        fact.Provenance.Authority == fact.SourceAuthority;

    private static bool HasCompleteParticipationBinding(
        ApplicationParticipationEvidence participation,
        ApplicationContextRetrievalResult result,
        ContextCompilationInput input,
        IReadOnlySet<string> approvedEntityIds) =>
        string.Equals(participation.ContractVersion, "1.0", StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(participation.CandidateId) &&
        string.Equals(participation.InvestigationId, input.InvestigationId, StringComparison.Ordinal) &&
        participation.SnapshotRevision == result.SnapshotRevision &&
        !string.IsNullOrWhiteSpace(participation.SourceApplication) &&
        !string.IsNullOrWhiteSpace(participation.SourceOperation) &&
        Enum.IsDefined(participation.SourceOperationStatus) &&
        participation.CanonicalEntityIds is { Count: > 0 } &&
        participation.CanonicalEntityIds.All(entityId =>
            !string.IsNullOrWhiteSpace(entityId) &&
            (approvedEntityIds.Contains(entityId) ||
             (result.AuthoritativeEntityIds ?? Array.Empty<string>())
                 .Contains(entityId, StringComparer.Ordinal))) &&
        participation.EvidenceIds is { Count: > 0 } &&
        participation.EvidenceIds.All(evidenceId => !string.IsNullOrWhiteSpace(evidenceId)) &&
        participation.CitationIds is { Count: > 0 } &&
        participation.CitationIds.All(citationId => !string.IsNullOrWhiteSpace(citationId)) &&
        string.Equals(
            participation.AuthorizationDecisionId,
            input.Authorization.DecisionId,
            StringComparison.Ordinal) &&
        HasCompleteParticipationProvenance(participation);

    private static bool HasCompleteParticipationProvenance(ApplicationParticipationEvidence participation) =>
        participation.Provenance is not null &&
        !string.IsNullOrWhiteSpace(participation.Provenance.Source) &&
        string.Equals(
            participation.Provenance.Source,
            participation.SourceApplication,
            StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(participation.Provenance.Provider) &&
        !string.IsNullOrWhiteSpace(participation.Provenance.NativeId) &&
        participation.Provenance.Authority == participation.SourceAuthority;

    private static bool SameEngineeringFact(
        EngineeringFactEvidence left,
        EngineeringFactEvidence right) =>
        string.Equals(JsonSerializer.Serialize(left), JsonSerializer.Serialize(right), StringComparison.Ordinal);

    private static string FactIdentity(EngineeringFactEvidence fact) =>
        JsonSerializer.Serialize(new
        {
            fact.SourceApplication,
            fact.SourceEntityId,
            fact.SourceNativeId,
            fact.CanonicalEntityKind,
            fact.FieldId,
            Dimensions = fact.Dimensions
                .OrderBy(dimension => dimension.DimensionId, StringComparer.Ordinal),
            fact.ObservedAt,
            fact.EffectiveAt,
            fact.ValidFrom,
            fact.ValidTo,
            fact.Provenance.NativeRevision
        });

    private static bool IsCodebeamerRequirementFact(EngineeringFactEvidence fact) =>
        string.Equals(fact.SourceApplication, "codebeamer", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(fact.FieldId) &&
        (fact.FieldId.StartsWith("requirement.", StringComparison.Ordinal) ||
         fact.FieldId.StartsWith("codebeamer.requirement.", StringComparison.Ordinal));

    private static bool SameFactValue(EngineeringFactEvidence left, EngineeringFactEvidence right) =>
        JsonElement.DeepEquals(left.ExactSourceValue, right.ExactSourceValue) &&
        left.SourceValueType == right.SourceValueType &&
        left.ValueType == right.ValueType &&
        NullableJsonElementDeepEquals(left.NormalizedValue, right.NormalizedValue) &&
        left.NormalizedValueType == right.NormalizedValueType &&
        string.Equals(left.Unit, right.Unit, StringComparison.Ordinal) &&
        string.Equals(left.Currency, right.Currency, StringComparison.Ordinal) &&
        left.Precision == right.Precision &&
        left.SourceAuthority == right.SourceAuthority &&
        left.Freshness == right.Freshness &&
        left.Completeness == right.Completeness &&
        left.DerivationStatus == right.DerivationStatus &&
        string.Equals(left.DerivationRuleId, right.DerivationRuleId, StringComparison.Ordinal) &&
        left.TransformationTrace.SequenceEqual(right.TransformationTrace);

    private static bool NullableJsonElementDeepEquals(JsonElement? left, JsonElement? right) =>
        left is null && right is null ||
        left is { } leftValue && right is { } rightValue &&
        JsonElement.DeepEquals(leftValue, rightValue);

    private static bool SameApplicationParticipation(
        ApplicationParticipationEvidence left,
        ApplicationParticipationEvidence right) =>
        string.Equals(JsonSerializer.Serialize(left), JsonSerializer.Serialize(right), StringComparison.Ordinal);

    private static ApprovedContextPlan CreateApprovedPlan(
        ContextPackage ledger,
        int maxEstimatedContextTokens,
        string? tokenizerModelName,
        QuestionWorkloadPlan? workload)
    {
        var candidates = ledger.Claims
            .OrderBy(claim => claim.ClaimId, StringComparer.Ordinal)
            .Select(claim => new StageItem($"claim:{claim.ClaimId}", Claim: claim))
            .Concat(ledger.EngineeringFacts
                .OrderBy(fact => fact.FactId, StringComparer.Ordinal)
                .Select(fact => new StageItem($"fact:{fact.FactId}", Fact: fact)))
            .Concat(ledger.ApplicationParticipation
                .OrderBy(participation => participation.CandidateId, StringComparer.Ordinal)
                .Select(participation => new StageItem(
                    $"application:{participation.CandidateId}",
                    Participation: participation)))
            .Concat(ledger.SourceEvidencePassages
                .OrderBy(passage => passage.PassageId, StringComparer.Ordinal)
                .Select(passage => new StageItem($"passage:{passage.PassageId}", Passage: passage)))
            .ToArray();
        var items = new List<StageItem>(candidates.Length);
        foreach (var candidate in candidates)
        {
            if (candidate.Passage is { } passage &&
                EstimateContextPackage(
                    CreateStagePackage(ledger, [candidate], 1, workload),
                    tokenizerModelName) > maxEstimatedContextTokens)
            {
                items.AddRange(SplitOversizedPassage(
                    passage,
                    ledger,
                    maxEstimatedContextTokens,
                    tokenizerModelName,
                    workload));
            }
            else
            {
                items.Add(candidate);
            }
        }

        var stages = new List<ContextStage>();
        var oversizedCandidateIds = new List<string>();
        var nextItemIndex = 0;
        while (nextItemIndex < items.Count)
        {
            var sequence = stages.Count + 1;
            var low = nextItemIndex + 1;
            var high = items.Count;
            var bestEnd = nextItemIndex;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                var candidateItems = items.GetRange(nextItemIndex, middle - nextItemIndex);
                var candidatePackage = CreateStagePackage(ledger, candidateItems, sequence, workload);
                if (EstimateContextPackage(candidatePackage, tokenizerModelName) <= maxEstimatedContextTokens)
                {
                    bestEnd = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            if (bestEnd == nextItemIndex)
            {
                oversizedCandidateIds.Add(items[nextItemIndex].CandidateId);
                nextItemIndex++;
                continue;
            }

            AddStage(items.GetRange(nextItemIndex, bestEnd - nextItemIndex));
            nextItemIndex = bestEnd;
        }

        var approvedLedger = ledger with
        {
            SourceEvidencePassages = Array.AsReadOnly(items
                .Where(item => item.Passage is not null)
                .Select(item => item.Passage!)
                .ToArray())
        };
        return new ApprovedContextPlan(
            approvedLedger,
            Array.AsReadOnly(stages.ToArray()),
            Array.AsReadOnly(oversizedCandidateIds.ToArray()));

        void AddStage(IReadOnlyList<StageItem> stageItems)
        {
            var sequence = stages.Count + 1;
            var stagePackage = CreateStagePackage(ledger, stageItems, sequence, workload);
            stages.Add(new ContextStage(
                sequence,
                Array.AsReadOnly(stageItems.Select(stageItem => stageItem.CandidateId).ToArray()),
                stagePackage,
                EstimateContextPackage(stagePackage, tokenizerModelName)));
        }
    }

    private static ContextPackage CreateStagePackage(
        ContextPackage ledger,
        IReadOnlyList<StageItem> items,
        int sequence,
        QuestionWorkloadPlan? workload)
    {
        var evidenceIds = items
            .SelectMany(item => item.Claim?.EvidenceIds ?? item.Fact?.EvidenceIds ??
                item.Participation?.EvidenceIds ?? item.Passage?.EvidenceIds ?? Array.Empty<string>())
            .ToHashSet(StringComparer.Ordinal);
        var stagePackage = ledger with
        {
            PackageId = $"{ledger.PackageId}:stage:{sequence}",
            Claims = Array.AsReadOnly(items.Where(item => item.Claim is not null).Select(item => item.Claim!).ToArray()),
            Sources = Array.AsReadOnly(ledger.Sources
                .Where(source => evidenceIds.Contains(source.EvidenceId))
                .ToArray()),
            Omissions = Array.Empty<ContextOmission>(),
            EngineeringFacts = Array.AsReadOnly(items.Where(item => item.Fact is not null).Select(item => item.Fact!).ToArray()),
            ApplicationParticipation = Array.AsReadOnly(items
                .Where(item => item.Participation is not null)
                .Select(item => item.Participation!)
                .ToArray()),
            SourceEvidencePassages = Array.AsReadOnly(items
                .Where(item => item.Passage is not null)
                .Select(item => item.Passage!)
                .ToArray())
        };
        var relationshipContext = new WindchillSapRelationshipContextBuilder()
            .Build(workload, stagePackage);
        var codebeamerRelationshipContext = new WindchillCodebeamerRelationshipContextBuilder()
            .Build(workload, stagePackage);
        var configitRelationshipContext = new WindchillConfigitRelationshipContextBuilder()
            .Build(workload, stagePackage);
        return stagePackage with
        {
            RelationshipContext = relationshipContext,
            RelationshipTraversals = relationshipContext?.RelationshipTraversals ?? [],
            RelationshipResults = relationshipContext?.RelationshipResults ?? [],
            WindchillCodebeamerRelationshipContext = codebeamerRelationshipContext,
            WindchillConfigitRelationshipContext = configitRelationshipContext
        };
    }

    private static IReadOnlyList<StageItem> SplitOversizedPassage(
        SourceEvidencePassage passage,
        ContextPackage ledger,
        int maxEstimatedContextTokens,
        string? tokenizerModelName,
        QuestionWorkloadPlan? workload)
    {
        var pending = new Stack<string>();
        var chunks = new List<string>();
        pending.Push(passage.Text);
        while (pending.TryPop(out var text))
        {
            var conservativeId = $"{passage.PassageId}:segment:{int.MaxValue}";
            var candidatePassage = passage with
            {
                PassageId = conservativeId,
                Text = text,
                SegmentIndex = int.MaxValue,
                SegmentCount = int.MaxValue
            };
            var candidate = new StageItem($"passage:{candidatePassage.PassageId}", Passage: candidatePassage);
            if (EstimateContextPackage(
                    CreateStagePackage(ledger, [candidate], 1, workload),
                    tokenizerModelName) <= maxEstimatedContextTokens)
            {
                chunks.Add(text);
                continue;
            }

            var splitIndex = text.Length / 2;
            if (splitIndex == 0)
            {
                chunks.Add(text);
                continue;
            }

            if (char.IsHighSurrogate(text[splitIndex - 1]) &&
                char.IsLowSurrogate(text[splitIndex]))
            {
                splitIndex++;
            }

            pending.Push(text[splitIndex..]);
            pending.Push(text[..splitIndex]);
        }

        if (chunks.Count == 1 && string.Equals(chunks[0], passage.Text, StringComparison.Ordinal))
        {
            return [new StageItem($"passage:{passage.PassageId}", Passage: passage)];
        }

        var segmentCount = chunks.Count;
        return chunks.Select((text, index) =>
        {
            var segmentIndex = index + 1;
            var segment = passage with
            {
                PassageId = $"{passage.PassageId}:segment:{segmentIndex}",
                Text = text,
                SegmentIndex = segmentIndex,
                SegmentCount = segmentCount
            };
            return new StageItem($"passage:{segment.PassageId}", Passage: segment);
        }).ToArray();
    }

    private static int EstimateContextPackage(ContextPackage package, string? tokenizerModelName) =>
        ModelInputTokenBudget.EstimateTextTokens(JsonSerializer.Serialize(package), tokenizerModelName);

    private static bool IsSourcePassageBoundToInput(
        SourceEvidencePassage passage,
        SourceEvidenceRetrievalResult result,
        ContextCompilationInput input) =>
        string.Equals(passage.InvestigationId, input.InvestigationId, StringComparison.Ordinal) &&
        passage.SnapshotRevision == result.SnapshotRevision &&
        string.Equals(passage.AuthorizationDecisionId, input.Authorization.DecisionId, StringComparison.Ordinal) &&
        string.Equals(passage.AuthorizationDecisionId, result.AuthorizationDecisionId, StringComparison.Ordinal);

    private static bool HasCompleteSourcePassageProvenance(SourceEvidencePassage passage) =>
        !string.IsNullOrWhiteSpace(passage.PassageId) &&
        !string.IsNullOrWhiteSpace(passage.ParentRecordId) &&
        !string.IsNullOrWhiteSpace(passage.InvestigationId) &&
        !string.IsNullOrWhiteSpace(passage.SourceApplication) &&
        !string.IsNullOrWhiteSpace(passage.SourceRecordId) &&
        !string.IsNullOrWhiteSpace(passage.Location) &&
        !string.IsNullOrWhiteSpace(passage.Text) &&
        passage.CanonicalEntityIds is { Count: > 0 } &&
        passage.CanonicalEntityIds.All(entityId => !string.IsNullOrWhiteSpace(entityId)) &&
        passage.EvidenceIds is { Count: > 0 } &&
        passage.EvidenceIds.All(evidenceId => !string.IsNullOrWhiteSpace(evidenceId)) &&
        !string.IsNullOrWhiteSpace(passage.ProvenanceId) &&
        !string.IsNullOrWhiteSpace(passage.AuthorizationDecisionId) &&
        !string.IsNullOrWhiteSpace(passage.RetrievalMethod);

    private static bool SamePassageContent(SourceEvidencePassage left, SourceEvidencePassage right) =>
        string.Equals(
            CreatePassageContentKey(left),
            CreatePassageContentKey(right),
            StringComparison.Ordinal);

    private static string CreatePassageContentKey(SourceEvidencePassage passage) =>
        JsonSerializer.Serialize(new
        {
            passage.ParentRecordId,
            passage.InvestigationId,
            passage.SnapshotRevision,
            passage.SourceApplication,
            passage.SourceRecordId,
            CanonicalEntityIds = passage.CanonicalEntityIds?
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
            passage.SourceRevision,
            passage.Location,
            passage.DeepLink,
            passage.Text,
            EvidenceIds = passage.EvidenceIds?
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
            passage.ProvenanceId,
            passage.AuthorizationDecisionId,
            passage.Freshness,
            passage.SourceFieldName,
            CitationIds = passage.CitationIds?
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
            passage.SourceTimestamp,
            passage.CapturedAt,
            passage.EffectiveAt,
            passage.ValidFrom,
            passage.ValidTo,
            passage.SnapshotLifecycle,
            passage.SnapshotCompleteness,
            passage.SegmentIndex,
            passage.SegmentCount,
            SourceExtractionStatuses = passage.SourceExtractionStatuses?
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
            SourceOperations = passage.SourceOperations
                .OrderBy(operation => operation.Operation, StringComparer.Ordinal)
                .ThenBy(operation => operation.Status, StringComparer.Ordinal)
        });

    private static bool IsRelationshipInScope(
        RelationshipEvidence relationship,
        ImpactScope scope,
        IReadOnlyDictionary<string, EvidenceSourceReference> sources)
    {
        if (scope.RelationshipTypes.Count > 0 &&
            !scope.RelationshipTypes.Contains("*") &&
            !scope.RelationshipTypes.Contains(relationship.RelationshipType))
        {
            return false;
        }

        if (scope.SourceSystems.Count == 0)
        {
            return true;
        }

        return relationship.EvidenceIds.Any(id =>
            sources.TryGetValue(id, out var source) && IsSourceInScope(source, scope));
    }

    private static bool IsSourceInScope(EvidenceSourceReference source, ImpactScope scope) =>
        scope.SourceSystems.Count == 0 ||
        scope.SourceSystems.Contains(source.SourceSystem) ||
        (source.Provider is not null && scope.SourceSystems.Contains(source.Provider));

    private static bool IsPathInScope(
        IReadOnlyList<string> relationshipIds,
        IReadOnlyDictionary<string, RelationshipEvidence> relationships,
        ImpactScope scope) =>
        (scope.MaxHops is null || relationshipIds.Count <= scope.MaxHops.Value) &&
        relationshipIds.Count > 0 &&
        relationshipIds.All(relationships.ContainsKey);

    private static void AddCandidate(
        ImpactClaim claim,
        IDictionary<string, ImpactClaim> candidates,
        IDictionary<string, string> errors)
    {
        if (candidates.TryGetValue(claim.ClaimId, out var existing))
        {
            if (!SameClaim(existing, claim))
            {
                candidates.Remove(claim.ClaimId);
                errors[claim.ClaimId] = "Conflicting claims share the same stable claim ID.";
            }

            return;
        }

        if (!errors.ContainsKey(claim.ClaimId))
        {
            candidates.Add(claim.ClaimId, claim);
        }
    }

    private static bool SameClaim(ImpactClaim left, ImpactClaim right) =>
        string.Equals(left.Statement, right.Statement, StringComparison.Ordinal) &&
        string.Equals(left.Rationale, right.Rationale, StringComparison.Ordinal) &&
        left.EntityIds.SequenceEqual(right.EntityIds, StringComparer.Ordinal) &&
        left.RelationshipIds.SequenceEqual(right.RelationshipIds, StringComparer.Ordinal) &&
        left.EvidenceIds.SequenceEqual(right.EvidenceIds, StringComparer.Ordinal) &&
        left.Confidence == right.Confidence;

    private static bool SamePath(ImpactPathEvidence left, ImpactPathEvidence right) =>
        left.PathId == right.PathId &&
        left.EntityIds.SequenceEqual(right.EntityIds, StringComparer.Ordinal) &&
        left.RelationshipIds.SequenceEqual(right.RelationshipIds, StringComparer.Ordinal) &&
        (left.Meanings ?? Array.Empty<string>()).SequenceEqual(
            right.Meanings ?? Array.Empty<string>(),
            StringComparer.Ordinal) &&
        left.ImpactEligible == right.ImpactEligible;

    private static bool SameChain(ImpactChainEvidence left, ImpactChainEvidence right) =>
        left.ChainId == right.ChainId &&
        left.SourceEntityId == right.SourceEntityId &&
        left.ImpactedEntityId == right.ImpactedEntityId &&
        left.RelationshipIds.SequenceEqual(right.RelationshipIds, StringComparer.Ordinal) &&
        left.SupportingEvidenceIds.SequenceEqual(right.SupportingEvidenceIds, StringComparer.Ordinal) &&
        left.CitationIds.SequenceEqual(right.CitationIds, StringComparer.Ordinal) &&
        left.EngineeringExplanation == right.EngineeringExplanation &&
        left.Confidence.Equals(right.Confidence) &&
        left.ImpactRationale == right.ImpactRationale &&
        left.Status == right.Status &&
        left.Strength == right.Strength;

    private static string RelationshipKey(RelationshipEvidence relationship) =>
        JsonSerializer.Serialize(relationship);

    private sealed record StageItem(
        string CandidateId,
        ImpactClaim? Claim = null,
        EngineeringFactEvidence? Fact = null,
        ApplicationParticipationEvidence? Participation = null,
        SourceEvidencePassage? Passage = null);

    private static string CreatePackageId(
        ContextCompilationInput input,
        IReadOnlyList<ImpactClaim> claims,
        IReadOnlyList<EvidenceSourceReference> sources,
        IReadOnlyList<EngineeringFactEvidence> engineeringFacts,
        IReadOnlyList<ApplicationParticipationEvidence> applicationParticipation,
        IReadOnlyList<SourceEvidencePassage> sourceEvidencePassages,
        SourceEvidenceRetrievalDiagnostics? sourceEvidenceDiagnostics,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> relationshipMappings,
        WindchillSapRelationshipResolutionEvidence? sapRelationshipResolution,
        IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence> codebeamerRelationshipMappings,
        IReadOnlyList<WindchillConfigitRelationshipMappingEvidence> configitRelationshipMappings,
        WindchillCodebeamerRelationshipResolutionEvidence? codebeamerRelationshipResolution,
        WindchillConfigitRelationshipResolutionEvidence? configitRelationshipResolution,
        IReadOnlyList<WindchillSapRelationshipTraversalEvidence> relationshipTraversals,
        IReadOnlyList<RelationshipResultEnvelope>? relationshipResults = null)
    {
        var metadata = new
        {
            input.InvestigationId,
            input.RequestContext.RequestId,
            input.RequestContext.TraceId,
            input.Authorization.DecisionId,
            input.Evidence.SourceVersion,
            input.Evidence.OntologyVersion,
            input.Subject,
            input.Scope,
            Claims = claims,
            Sources = sources,
            EngineeringFacts = engineeringFacts,
            ApplicationParticipation = applicationParticipation,
            SourceEvidencePassages = sourceEvidencePassages,
            SourceEvidenceDiagnostics = sourceEvidenceDiagnostics,
            RelationshipMappings = relationshipMappings,
            WindchillSapRelationshipResolution = sapRelationshipResolution,
            WindchillCodebeamerRelationshipMappings = codebeamerRelationshipMappings,
            WindchillCodebeamerRelationshipResolution = codebeamerRelationshipResolution,
            WindchillConfigitRelationshipMappings = configitRelationshipMappings,
            WindchillConfigitRelationshipResolution = configitRelationshipResolution,
            RelationshipResolution = input.RelationshipResolution,
            RelationshipTraversals = relationshipTraversals,
            RelationshipResults = relationshipResults ?? Array.Empty<RelationshipResultEnvelope>()
        };
        var material = JsonSerializer.SerializeToUtf8Bytes(metadata);
        var digest = SHA256.HashData(material);
        return $"context-{Convert.ToHexString(digest.AsSpan(0, 12)).ToLowerInvariant()}";
    }
}
