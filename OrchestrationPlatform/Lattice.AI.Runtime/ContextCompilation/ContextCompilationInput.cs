using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed record ContextCompilationInput(
    RuntimeRequestContext RequestContext,
    string InvestigationId,
    ResolvedEntity? Subject,
    ImpactScope Scope,
    AuthorizationScope Authorization,
    EvidenceRetrievalResult Evidence,
    ContextBudget Budget,
    SourceEvidenceRetrievalResult? SourceEvidence = null,
    FactEvidenceRetrievalResult? FactEvidence = null,
    ApplicationContextRetrievalResult? ApplicationContext = null)
{
    public QuestionWorkloadPlan? WorkloadPlan { get; init; }
    public RelationshipResolutionResult? RelationshipResolution { get; init; }
    public IReadOnlyList<WindchillSapRelationshipMappingEvidence> RelationshipMappings { get; init; } =
        Array.Empty<WindchillSapRelationshipMappingEvidence>();
    public WindchillSapRelationshipResolutionEvidence? WindchillSapRelationshipResolution { get; init; }
    public IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence> WindchillCodebeamerRelationshipMappings { get; init; } =
        Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>();
    public WindchillCodebeamerRelationshipResolutionEvidence? WindchillCodebeamerRelationshipResolution { get; init; }
    public IReadOnlyList<WindchillConfigitRelationshipMappingEvidence> WindchillConfigitRelationshipMappings { get; init; } =
        Array.Empty<WindchillConfigitRelationshipMappingEvidence>();
    public WindchillConfigitRelationshipResolutionEvidence? WindchillConfigitRelationshipResolution { get; init; }
}
