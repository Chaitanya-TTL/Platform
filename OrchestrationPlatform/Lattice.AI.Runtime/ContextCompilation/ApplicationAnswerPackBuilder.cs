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
        var partitions = new List<ApplicationAnswerPack>();
        var current = new List<string>();

        foreach (var candidateId in orderedCandidates)
        {
            var candidatePack = CreatePartition(pack, current.Append(candidateId).ToArray(), partitions.Count);
            if (estimateInputTokens(candidatePack) <= maxInputTokens)
            {
                current.Add(candidateId);
                continue;
            }

            if (current.Count > 0)
            {
                partitions.Add(CreatePartition(pack, current, partitions.Count));
                current.Clear();
            }

            var singleCandidatePack = CreatePartition(pack, [candidateId], partitions.Count);
            if (estimateInputTokens(singleCandidatePack) <= maxInputTokens)
            {
                current.Add(candidateId);
                continue;
            }

            var oversizedPassage = pack.Package.SourceEvidencePassages.FirstOrDefault(passage =>
                string.Equals(candidateId, $"passage:{passage.PassageId}", StringComparison.Ordinal));
            if (oversizedPassage is null || string.IsNullOrEmpty(oversizedPassage.Text))
            {
                partitions.Add(singleCandidatePack);
                continue;
            }

            partitions.AddRange(SplitOversizedPassage(
                pack,
                candidateId,
                oversizedPassage,
                estimateInputTokens,
                maxInputTokens,
                partitions.Count));
        }

        if (current.Count > 0)
            partitions.Add(CreatePartition(pack, current, partitions.Count));

        return partitions;
    }

    private static IReadOnlyList<ApplicationAnswerPack> SplitOversizedPassage(
        ApplicationAnswerPack pack,
        string candidateId,
        SourceEvidencePassage passage,
        Func<ApplicationAnswerPack, int> estimateInputTokens,
        int maxInputTokens,
        int partitionOffset)
    {
        var textSegments = new List<string>();
        var offset = 0;
        while (offset < passage.Text.Length)
        {
            var remainingLength = passage.Text.Length - offset;
            var low = 1;
            var high = remainingLength;
            var bestFitLength = 0;
            while (low <= high)
            {
                var candidateLength = low + (high - low) / 2;
                var candidateSegment = passage.Text.Substring(offset, candidateLength);
                var candidatePack = CreatePassagePartition(
                    pack,
                    candidateId,
                    passage,
                    candidateSegment,
                    textSegments.Count,
                    int.MaxValue,
                    partitionOffset + textSegments.Count);
                if (estimateInputTokens(candidatePack) <= maxInputTokens)
                {
                    bestFitLength = candidateLength;
                    low = candidateLength + 1;
                }
                else
                {
                    high = candidateLength - 1;
                }
            }

            if (bestFitLength == 0)
                return [CreatePartition(pack, [candidateId], partitionOffset)];

            var segmentLength = bestFitLength;
            textSegments.Add(passage.Text.Substring(offset, segmentLength));
            offset += segmentLength;
        }

        while (true)
        {
            var segments = textSegments
                .Select((text, index) => CreatePassagePartition(
                    pack,
                    candidateId,
                    passage,
                    text,
                    index,
                    textSegments.Count,
                    partitionOffset + index))
                .ToArray();
            var oversizedIndex = Array.FindIndex(
                segments,
                segment => estimateInputTokens(segment) > maxInputTokens);
            if (oversizedIndex < 0 ||
                textSegments[oversizedIndex].Length <= 1)
            {
                return segments;
            }

            var oversizedText = textSegments[oversizedIndex];
            var splitPoint = oversizedText.Length / 2;
            textSegments.RemoveAt(oversizedIndex);
            textSegments.Insert(oversizedIndex, oversizedText[(splitPoint)..]);
            textSegments.Insert(oversizedIndex, oversizedText[..splitPoint]);
        }
    }

    private static ApplicationAnswerPack CreatePassagePartition(
        ApplicationAnswerPack pack,
        string candidateId,
        SourceEvidencePassage passage,
        string text,
        int segmentIndex,
        int segmentCount,
        int partitionIndex)
    {
        var partition = CreatePartition(pack, [candidateId], partitionIndex);
        var segment = passage with
        {
            Text = text,
            SegmentIndex = segmentIndex,
            SegmentCount = segmentCount
        };
        return partition with
        {
            Package = partition.Package with
            {
                SourceEvidencePassages = [segment]
            }
        };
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
        return new ApplicationAnswerPack(
            pack.ApplicationKey,
            package,
            Array.AsReadOnly(candidateIds.ToArray()));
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
