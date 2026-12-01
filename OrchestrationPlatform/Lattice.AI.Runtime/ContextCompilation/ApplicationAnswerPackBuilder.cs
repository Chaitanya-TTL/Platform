using System.Security.Cryptography;
using System.Text;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed record ApplicationAnswerPack(
    string ApplicationKey,
    ContextPackage Package,
    IReadOnlyList<string> CandidateIds);

public sealed class ApplicationAnswerPackBuilder
{
    public const string CrossApplicationKey = "cross-application";

    public IReadOnlyList<ApplicationAnswerPack> Build(ContextPackage ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);

        var buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);

        foreach (var fact in ledger.EngineeringFacts.OrderBy(item => item.FactId, StringComparer.Ordinal))
        {
            var key = ResolvedApplicationKey(fact.SourceApplication);
            var bucket = GetBucket(key);
            bucket.CandidateIds.Add($"fact:{fact.FactId}");
            bucket.Facts.Add(fact);
        }

        foreach (var participation in ledger.ApplicationParticipation.OrderBy(item => item.CandidateId, StringComparer.Ordinal))
        {
            var key = ResolvedApplicationKey(participation.SourceApplication);
            var bucket = GetBucket(key);
            bucket.CandidateIds.Add($"application:{participation.CandidateId}");
            bucket.Participations.Add(participation);
        }

        foreach (var passage in ledger.SourceEvidencePassages.OrderBy(item => item.PassageId, StringComparer.Ordinal))
        {
            var key = ResolvedApplicationKey(passage.SourceApplication);
            var bucket = GetBucket(key);
            bucket.CandidateIds.Add($"passage:{passage.PassageId}");
            bucket.Passages.Add(passage);
        }

        foreach (var claim in ledger.Claims.OrderBy(item => item.ClaimId, StringComparer.Ordinal))
        {
            var evidenceIds = new HashSet<string>(claim.EvidenceIds, StringComparer.Ordinal);
            var sourceApplications = ledger.EngineeringFacts
                .Where(fact => fact.EvidenceIds.Any(evidenceIds.Contains))
                .Select(fact => fact.SourceApplication)
                .Concat(ledger.ApplicationParticipation
                    .Where(participation => participation.EvidenceIds.Any(evidenceIds.Contains))
                    .Select(participation => participation.SourceApplication))
                .Concat(ledger.SourceEvidencePassages
                    .Where(passage => passage.EvidenceIds.Any(evidenceIds.Contains))
                    .Select(passage => passage.SourceApplication))
                .Concat(ledger.Sources
                    .Where(source => evidenceIds.Contains(source.EvidenceId))
                    .Select(source => source.SourceSystem))
                .Where(application => !string.IsNullOrWhiteSpace(application))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var key = sourceApplications.Length == 1
                ? ResolvedApplicationKey(sourceApplications[0])
                : CrossApplicationKey;
            var bucket = GetBucket(key);
            bucket.CandidateIds.Add($"claim:{claim.ClaimId}");
            bucket.Claims.Add(claim);

            if (key == CrossApplicationKey)
            {
                foreach (var fact in ledger.EngineeringFacts
                             .Where(fact => fact.EvidenceIds.Any(evidenceIds.Contains))
                             .OrderBy(fact => fact.FactId, StringComparer.Ordinal))
                {
                    bucket.Facts.Add(fact);
                    bucket.CandidateIds.Add($"fact:{fact.FactId}");
                }
                foreach (var participation in ledger.ApplicationParticipation
                             .Where(item => item.EvidenceIds.Any(evidenceIds.Contains))
                             .OrderBy(item => item.CandidateId, StringComparer.Ordinal))
                {
                    bucket.Participations.Add(participation);
                    bucket.CandidateIds.Add($"application:{participation.CandidateId}");
                }
                foreach (var passage in ledger.SourceEvidencePassages
                             .Where(item => item.EvidenceIds.Any(evidenceIds.Contains))
                             .OrderBy(item => item.PassageId, StringComparer.Ordinal))
                {
                    bucket.Passages.Add(passage);
                    bucket.CandidateIds.Add($"passage:{passage.PassageId}");
                }
            }
        }

        return buckets
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                var key = entry.Key;
                var bucket = entry.Value;
                var candidateIds = bucket.CandidateIds
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                var evidenceIds = CollectEvidenceIds(bucket);
                var citationIds = CollectCitationIds(bucket);
                var sources = ledger.Sources
                    .Where(source =>
                        evidenceIds.Contains(source.EvidenceId) ||
                        (!string.IsNullOrWhiteSpace(source.CitationId) && citationIds.Contains(source.CitationId)))
                    .DistinctBy(source => source.EvidenceId, StringComparer.Ordinal)
                    .OrderBy(source => source.EvidenceId, StringComparer.Ordinal)
                    .ToArray();
                var package = ledger with
                {
                    PackageId = CreatePackPackageId(ledger.PackageId, key),
                    Claims = bucket.Claims.OrderBy(claim => claim.ClaimId, StringComparer.Ordinal).ToArray(),
                    Sources = sources,
                    EngineeringFacts = bucket.Facts.OrderBy(fact => fact.FactId, StringComparer.Ordinal).ToArray(),
                    ApplicationParticipation = bucket.Participations
                        .OrderBy(participation => participation.CandidateId, StringComparer.Ordinal)
                        .ToArray(),
                    SourceEvidencePassages = bucket.Passages
                        .OrderBy(passage => passage.PassageId, StringComparer.Ordinal)
                        .ToArray()
                };
                return new ApplicationAnswerPack(key, package, candidateIds);
            })
            .ToArray();

        Bucket GetBucket(string key)
        {
            if (!buckets.TryGetValue(key, out var bucket))
            {
                bucket = new Bucket();
                buckets.Add(key, bucket);
            }
            return bucket;
        }
    }

    public IReadOnlyList<ApplicationAnswerPack> Partition(
        ApplicationAnswerPack pack,
        Func<ApplicationAnswerPack, int> estimateInputTokens,
        int maxInputTokens)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(estimateInputTokens);
        if (maxInputTokens < 0)
            throw new ArgumentOutOfRangeException(nameof(maxInputTokens));

        if (estimateInputTokens(pack) <= maxInputTokens)
            return [pack];

        var orderedCandidates = pack.CandidateIds
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var partitions = new List<IReadOnlyList<string>>();
        var current = new List<string>();

        foreach (var candidateId in orderedCandidates)
        {
            current.Add(candidateId);
            var candidatePack = CreatePartition(pack, current);
            if (estimateInputTokens(candidatePack) <= maxInputTokens)
            {
                continue;
            }

            if (current.Count == 1)
            {
                partitions.Add([candidateId]);
                current.Clear();
            }
            else
            {
                current.RemoveAt(current.Count - 1);
                partitions.Add(current.ToArray());
                current = [candidateId];
                var oversized = CreatePartition(pack, current);
                if (estimateInputTokens(oversized) > maxInputTokens)
                {
                    partitions.Add(current.ToArray());
                    current.Clear();
                }
            }
        }

        if (current.Count > 0)
            partitions.Add(current.ToArray());

        return partitions
            .Select((candidateIds, index) => CreatePartition(pack, candidateIds, index))
            .ToArray();
    }

    private static string ResolvedApplicationKey(string? application)
    {
        if (string.IsNullOrWhiteSpace(application))
            return CrossApplicationKey;
        return application.Trim();
    }

    private static string CreatePackPackageId(string packageId, string applicationKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(applicationKey));
        var suffix = Convert.ToHexString(bytes)[..12].ToLowerInvariant();
        return $"{packageId}:{applicationKey}:{suffix}";
    }

    private static HashSet<string> CollectEvidenceIds(Bucket bucket)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var claim in bucket.Claims)
            foreach (var id in claim.EvidenceIds)
                ids.Add(id);
        foreach (var fact in bucket.Facts)
            foreach (var id in fact.EvidenceIds)
                ids.Add(id);
        foreach (var participation in bucket.Participations)
            foreach (var id in participation.EvidenceIds)
                ids.Add(id);
        foreach (var passage in bucket.Passages)
            foreach (var id in passage.EvidenceIds)
                ids.Add(id);
        return ids;
    }

    private static HashSet<string> CollectCitationIds(Bucket bucket)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fact in bucket.Facts)
            foreach (var id in fact.CitationIds)
                ids.Add(id);
        foreach (var participation in bucket.Participations)
            foreach (var id in participation.CitationIds)
                ids.Add(id);
        foreach (var passage in bucket.Passages)
            foreach (var id in passage.CitationIds)
                ids.Add(id);
        return ids;
    }

    private static ApplicationAnswerPack CreatePartition(
        ApplicationAnswerPack pack,
        IReadOnlyList<string> candidateIds,
        int partitionIndex = 0)
    {
        var candidateSet = candidateIds.ToHashSet(StringComparer.Ordinal);
        var claims = pack.Package.Claims
            .Where(claim => candidateSet.Contains($"claim:{claim.ClaimId}"))
            .ToArray();
        var facts = pack.Package.EngineeringFacts
            .Where(fact => candidateSet.Contains($"fact:{fact.FactId}"))
            .ToArray();
        var participations = pack.Package.ApplicationParticipation
            .Where(participation => candidateSet.Contains($"application:{participation.CandidateId}"))
            .ToArray();
        var passages = pack.Package.SourceEvidencePassages
            .Where(passage => candidateSet.Contains($"passage:{passage.PassageId}"))
            .ToArray();

        var evidenceIds = claims.SelectMany(claim => claim.EvidenceIds)
            .Concat(facts.SelectMany(fact => fact.EvidenceIds))
            .Concat(participations.SelectMany(participation => participation.EvidenceIds))
            .Concat(passages.SelectMany(passage => passage.EvidenceIds))
            .ToHashSet(StringComparer.Ordinal);
        var citationIds = facts.SelectMany(fact => fact.CitationIds)
            .Concat(participations.SelectMany(participation => participation.CitationIds))
            .Concat(passages.SelectMany(passage => passage.CitationIds))
            .ToHashSet(StringComparer.Ordinal);
        var sources = pack.Package.Sources
            .Where(source =>
                evidenceIds.Contains(source.EvidenceId) ||
                (!string.IsNullOrWhiteSpace(source.CitationId) && citationIds.Contains(source.CitationId)))
            .DistinctBy(source => source.EvidenceId, StringComparer.Ordinal)
            .ToArray();

        var package = pack.Package with
        {
            PackageId = partitionIndex == 0
                ? pack.Package.PackageId
                : $"{pack.Package.PackageId}:part-{partitionIndex + 1}",
            Claims = claims,
            Sources = sources,
            EngineeringFacts = facts,
            ApplicationParticipation = participations,
            SourceEvidencePassages = passages
        };
        return new ApplicationAnswerPack(pack.ApplicationKey, package, candidateIds);
    }

    private sealed class Bucket
    {
        public HashSet<string> CandidateIds { get; } = new(StringComparer.Ordinal);
        public List<ImpactClaim> Claims { get; } = [];
        public List<EngineeringFactEvidence> Facts { get; } = [];
        public List<ApplicationParticipationEvidence> Participations { get; } = [];
        public List<SourceEvidencePassage> Passages { get; } = [];
    }
}
