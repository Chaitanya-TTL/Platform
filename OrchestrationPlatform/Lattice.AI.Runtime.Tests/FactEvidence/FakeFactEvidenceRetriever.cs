using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.FactEvidence;

namespace Lattice.AI.Runtime.Tests.FactEvidence;

public sealed class FakeFactEvidenceRetriever(
    Exception? failure = null,
    FactEvidenceRetrievalResult? result = null,
    Func<FactEvidenceQuery, FactEvidenceRetrievalResult>? resultFactory = null) : IFactEvidenceRetriever
{
    public int CallCount { get; private set; }
    public FactEvidenceQuery? LastQuery { get; private set; }
    public FactEvidenceRetrievalResult? LastResult { get; private set; }

    public Task<FactEvidenceRetrievalResult> RetrieveAsync(
        FactEvidenceQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;
        LastQuery = query;

        if (failure is not null) throw failure;

        LastResult = resultFactory?.Invoke(query) ?? result ?? new FactEvidenceRetrievalResult(
            query.InvestigationId,
            1,
            query.SourceVersion ?? "source-v1",
            query.OntologyVersion ?? "ontology-v1",
            query.Authorization.Scope.DecisionId,
            query.RequestContext.RequestId,
            query.RequestContext.TraceId,
            []);
        return Task.FromResult(LastResult);
    }
}
