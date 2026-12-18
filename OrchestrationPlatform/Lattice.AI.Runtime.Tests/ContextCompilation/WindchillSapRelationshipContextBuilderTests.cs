using System.Text.Json;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.Tests.ContextCompilation;

public sealed class WindchillSapRelationshipContextBuilderTests
{
    private static readonly WindchillSapRelationshipCatalog Catalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    [Fact]
    public void Build_SelectsRulesForTheWindchillSapPairAndMatchingCatalogFields()
    {
        var context = Context([
            Fact("Windchill", "part-1", "windchill.part.number", "part-number"),
            Fact("SAP", "material-1", "sap.material.material-number", "material-number"),
            Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")
        ]);
        var workload = Workload(
            ["windchill", "SAP"],
            ["sap.material.material-number"]);

        var block = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(workload, context));

        Assert.Equal("windchill-sap-v2", block.CatalogVersion);
        Assert.Contains(block.Rules, rule => rule.Rule.RuleId == "WC_SAP_PART_MATERIAL");
        Assert.Contains(block.Rules, rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK");
        Assert.DoesNotContain(block.Rules, rule => rule.Rule.RuleId == "WC_CHANGE_TO_SAP_MOVEMENT");
        Assert.Equal(
            ["part-number", "material-number"],
            block.Rules
                .Single(rule => rule.Rule.RuleId == "WC_SAP_PART_MATERIAL")
                .Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void ContextPackageDefaultsRelationshipMappingsToEmptyAndContextToNull()
    {
        var context = Context([]);

        Assert.Empty(context.RelationshipMappings);
        Assert.Null(context.RelationshipContext);
    }

    [Theory]
    [MemberData(nameof(UnselectedWorkloads))]
    public void Build_ReturnsNullForNarrowOrNonmatchingWorkloads(QuestionWorkloadPlan? workload)
    {
        var block = new WindchillSapRelationshipContextBuilder().Build(
            workload,
            Context([Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")]));

        Assert.Null(block);
    }

    public static IEnumerable<object?[]> UnselectedWorkloads()
    {
        yield return [null];
        yield return [Workload(["SAP"], ["sap.stock.blocked"])];
        yield return [Workload(["Windchill", "Codebeamer"], ["sap.stock.blocked"])];
        yield return [Workload(["Windchill", "SAP"], ["unrelated.field"])];
    }

    [Fact]
    public void Build_MarksJoinEligibleRulesUnresolvedWithoutExplicitMappingEvidence()
    {
        var rule = BuildFor("WC_SAP_PART_TO_STOCK", [], [
            Fact("SAP", "material-1", "sap.stock.blocked", "blocked-stock")
        ]);

        Assert.Equal("unresolved", rule.ResolutionStatus);
        Assert.Empty(rule.Mappings);
        Assert.Single(rule.Facts);
    }

    [Fact]
    public void Build_PreservesResolvedOneToManyMappingsAndEveryTargetIdInSourceOrder()
    {
        var mappings = new[]
        {
            Mapping("mapping-1", "material-2", "mapping-evidence-1", "mapping-citation-1"),
            Mapping("mapping-2", "material-1", "mapping-evidence-2", "mapping-citation-2")
        };
        var rule = BuildFor(
            "WC_SAP_PART_TO_STOCK",
            mappings,
            [
                Fact("SAP", "material-2", "sap.stock.blocked", "blocked-2"),
                Fact("SAP", "material-1", "sap.stock.blocked", "blocked-1")
            ]);

        Assert.Equal("resolved", rule.ResolutionStatus);
        Assert.Equal(["mapping-1", "mapping-2"], rule.Mappings.Select(mapping => mapping.MappingId));
        Assert.Equal(["material-2", "material-1"], rule.Mappings.Select(mapping => mapping.TargetEntityId));
        Assert.Equal(["blocked-2", "blocked-1"], rule.Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void Build_PreservesCanonicalMappingsAndRequestedWindchillFactsForTargetRootedQueries()
    {
        var mapping = Mapping("mapping-1", "material-1", "mapping-evidence-1", "mapping-citation-1") with
        {
            RuleId = "WC_SAP_PART_MATERIAL",
            SourceEvidenceIds = ["windchill-evidence"],
            TargetEvidenceIds = ["sap-evidence"],
            SourceCitationIds = ["windchill-citation"],
            TargetCitationIds = ["sap-citation"],
            EvidenceIds = ["windchill-evidence", "sap-evidence"],
            CitationIds = ["windchill-citation", "sap-citation"]
        };
        var windchillFact = Fact("Windchill", "part-1", "windchill.part.number", "windchill-number");
        var unrequestedFact = Fact("Windchill", "part-1", "windchill.part.state", "windchill-state");
        var context = Context(
            [windchillFact, unrequestedFact],
            [mapping]);
        var workload = Workload(
            ["SAP", "Windchill"],
            ["sap.material.material-number", "windchill.part.number"]);

        var relationshipContext = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(workload, context));
        var rule = Assert.Single(
            relationshipContext.Rules,
            candidate => candidate.Rule.RuleId == "WC_SAP_PART_MATERIAL");
        var returnedMapping = Assert.Single(rule.Mappings);

        Assert.Equal("resolved", rule.ResolutionStatus);
        Assert.Equal(("Windchill", "part-1", "SAP", "material-1"),
            (returnedMapping.SourceApplication, returnedMapping.SourceEntityId,
                returnedMapping.TargetApplication, returnedMapping.TargetEntityId));
        Assert.Equal(["windchill-evidence"], returnedMapping.SourceEvidenceIds);
        Assert.Equal(["sap-evidence"], returnedMapping.TargetEvidenceIds);
        Assert.Equal(["windchill-number"], rule.Facts.Select(fact => fact.FactId));
    }

    [Fact]
    public void Build_PreservesTraversalBindingAndOnlyRequestedSapFactsPerTarget()
    {
        var requested = Fact("SAP", "stock-metric-1", "sap.stock.blocked", "blocked-1");
        var otherField = Fact("SAP", "stock-metric-1", "sap.material.material-number", "material-number");
        var otherTarget = Fact("SAP", "stock-metric-2", "sap.stock.blocked", "blocked-2");
        var traversal = Traversal() with
        {
            TargetEntityIds = ["material-1", "material-2"],
            SourceEvidenceIds = ["blocked-1-evidence", "blocked-2-evidence"],
            RequestedFieldIds = ["sap.stock.blocked", "sap.material.material-number"],
            TargetFacts =
            [
                new WindchillSapRelationshipTargetFacts
                {
                    EntityId = "material-1",
                    RelatedFactEntityIds = ["stock-metric-1"]
                },
                new WindchillSapRelationshipTargetFacts
                {
                    EntityId = "material-2",
                    RelatedFactEntityIds = ["stock-metric-2"]
                }
            ],
            SnapshotRevision = 7,
            AuthorizationDecisionId = "decision-1"
        };
        var context = Context([requested, otherField, otherTarget]) with
        {
            RelationshipTraversals = [traversal]
        };

        var relationshipContext = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context));
        var result = Assert.Single(relationshipContext.RelationshipTraversals);

        Assert.Equal(7, result.SnapshotRevision);
        Assert.Equal("decision-1", result.AuthorizationDecisionId);
        Assert.Equal(125, result.ResolutionDurationMs);
        Assert.Equal(["sap.stock.blocked"], result.RequestedFieldIds);
        Assert.Equal(["material-1", "material-2"], result.TargetFacts.Select(target => target.EntityId));
        Assert.Equal(["stock-metric-1"], result.TargetFacts[0].RelatedFactEntityIds);
        Assert.Equal(["stock-metric-2"], result.TargetFacts[1].RelatedFactEntityIds);
        Assert.Equal(["blocked-1"], result.TargetFacts[0].Facts.Select(fact => fact.FactId));
        Assert.Equal(["blocked-1-citation"], result.TargetFacts[0].Facts.Single().CitationIds);
        Assert.Equal(["blocked-2"], result.TargetFacts[1].Facts.Select(fact => fact.FactId));
        Assert.Equal(["blocked-2-citation"], result.TargetFacts[1].Facts.Single().CitationIds);
        Assert.Equal(
            "resolved",
            Assert.Single(
                relationshipContext.Rules,
                rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK").ResolutionStatus);
    }

    [Fact]
    public void Build_PreservesEnvelopeFactOwnershipAndDoesNotInventMissingFacts()
    {
        var zeroFact = Fact("SAP", "STOCK-1", "sap.stock.blocked", "zero-stock") with
        {
            ExactSourceValue = JsonDocument.Parse("0").RootElement.Clone()
        };
        var envelope = RelationshipResult(
            ["material-1", "material-2"],
            [zeroFact],
            "partial");
        envelope = envelope with
        {
            Relationship = envelope.Relationship with
            {
                PolicyEvidenceIds = ["relationship-policy-evidence"]
            },
            RecordResolution = envelope.RecordResolution with
            {
                Candidates = envelope.RecordResolution.Candidates
                    .Select(candidate => candidate with
                    {
                        SupportingEvidenceIds = ["relationship-policy-evidence"]
                    })
                    .ToArray()
            },
            Traversal = envelope.Traversal with
            {
                StructuralEdgeReferences = envelope.Traversal.StructuralEdgeReferences
                    .Select(edge => edge with
                    {
                        EvidenceIds = ["relationship-policy-evidence"]
                    })
                    .ToArray()
            }
        };
        var context = Context([zeroFact]) with
        {
            RelationshipTraversals =
            [
                Traversal() with
                {
                    SourceEvidenceIds = ["relationship-policy-evidence"]
                }
            ],
            RelationshipResults = [envelope]
        };

        var result = Assert.Single(Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context)).RelationshipResults);

        Assert.Equal("part-1", result.Source.CanonicalId);
        Assert.Equal(["material-1", "material-2"], result.Targets.Select(target => target.CanonicalId));
        Assert.Equal("STOCK-1", Assert.Single(result.RetrievedFactIds).OwnerEntityId);
        Assert.Equal("material-1", Assert.Single(result.RetrievedFactIds).MaterialEntityId);
        Assert.Equal("STOCK-1", Assert.Single(result.RetrievedFactIds).StockMetricEntityId);
        Assert.Equal(["relationship-policy-evidence"], result.Relationship.PolicyEvidenceIds);
        Assert.All(
            result.RecordResolution.Candidates,
            candidate => Assert.Equal(["relationship-policy-evidence"], candidate.SupportingEvidenceIds));
        Assert.All(
            result.Traversal.StructuralEdgeReferences,
            edge => Assert.Equal(["relationship-policy-evidence"], edge.EvidenceIds));
        Assert.Equal("zero-stock", Assert.Single(context.EngineeringFacts).FactId);
        Assert.Equal(0m, Assert.Single(context.EngineeringFacts).ExactSourceValue.GetDecimal());
        Assert.Equal(1, result.Completeness.ReturnedFactCount);
        Assert.Equal("partial", result.Completeness.Status);
    }

    [Fact]
    public void Build_PreservesFallbackStockBoundToTheResolvedMaterialWithoutCitationOrStructuralEdge()
    {
        const string materialId = "material-1";
        const string materialNativeId = "MAT-NATIVE-1";
        const string stockEntityId = "STOCK-1";
        const string stockNativeId = $"{materialNativeId}:Blocked stock";
        var sourceFact = Fact("SAP", stockEntityId, "sap.stock.blocked", "fallback-stock");
        var fallbackStock = sourceFact with
        {
            CanonicalEntityKind = "stock-metric",
            ExactSourceValue = JsonDocument.Parse("0").RootElement.Clone(),
            SourceValueType = EngineeringFactValueType.Quantity,
            ValueType = EngineeringFactValueType.Quantity,
            DerivationStatus = EngineeringFactDerivationStatus.Fallback,
            EvidenceIds = [],
            CitationIds = [],
            CitationEligible = false,
            SourceNativeId = stockNativeId,
            NativeRecordKind = "stock-metric",
            Provenance = sourceFact.Provenance with
            {
                NativeId = stockNativeId
            }
        };
        var baseEnvelope = RelationshipResult([materialId], [fallbackStock], "complete");
        var envelope = baseEnvelope with
        {
            Targets =
            [
                new RelationshipEntityReference("SAP", "material", materialId, materialNativeId)
            ],
            Traversal = baseEnvelope.Traversal with
            {
                StructuralEdgeReferences =
                [
                    new RelationshipStructuralEdgeReference(
                        "edge-part-material",
                        "part-1",
                        materialId,
                        "REPRESENTS_SAME_PRODUCT",
                        [])
                ]
            }
        };

        var block = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                Context([fallbackStock]) with { RelationshipResults = [envelope] }));
        var result = Assert.Single(block.RelationshipResults);

        Assert.Equal(stockEntityId, Assert.Single(result.RetrievedFactIds).OwnerEntityId);
        Assert.Equal(stockEntityId, Assert.Single(result.RetrievedFactIds).StockMetricEntityId);
        Assert.Equal(fallbackStock.FactId, Assert.Single(result.RetrievedFactIds).FactId);
        Assert.DoesNotContain(
            result.Traversal.StructuralEdgeReferences,
            edge => edge.TargetEntityId == stockEntityId || edge.SourceEntityId == stockEntityId);
    }

    [Theory]
    [InlineData("wrong-rule")]
    [InlineData("wrong-application")]
    [InlineData("wrong-kind")]
    [InlineData("wrong-basis")]
    [InlineData("missing-evidence")]
    [InlineData("cross-target-fact")]
    [InlineData("wrong-snapshot")]
    [InlineData("wrong-authorization")]
    [InlineData("ineligible-citation")]
    public void Build_RejectsInvalidRelationshipResultReferencesAndBindings(string invalidCase)
    {
        var fact = Fact("SAP", "STOCK-1", "sap.stock.blocked", "stock-fact");
        var result = RelationshipResult(["material-1"], [fact], "complete");
        var contextFact = fact;
        switch (invalidCase)
        {
            case "wrong-rule":
                result = result with
                {
                    Relationship = result.Relationship with { CatalogRuleId = "unknown-rule" }
                };
                break;
            case "wrong-application":
                result = result with
                {
                    Targets = [result.Targets[0] with { Application = "Windchill" }]
                };
                break;
            case "wrong-kind":
                result = result with
                {
                    Source = result.Source with { CanonicalKind = "material" }
                };
                break;
            case "wrong-basis":
                result = result with
                {
                    Relationship = result.Relationship with { Basis = "record-resolution-evidence" }
                };
                break;
            case "missing-evidence":
                result = result with
                {
                    Relationship = result.Relationship with { PolicyEvidenceIds = ["not-in-package"] }
                };
                break;
            case "cross-target-fact":
                result = result with
                {
                    Targets =
                    [
                        result.Targets[0],
                        new RelationshipEntityReference("SAP", "material", "material-2")
                    ],
                    RecordResolution = result.RecordResolution with
                    {
                        SelectedTargetIds = ["material-1", "material-2"],
                        Candidates =
                        [
                            result.RecordResolution.Candidates[0],
                            new RelationshipResolutionCandidate(
                                "material-2",
                                0.9,
                                new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber"),
                                ["stock-fact-evidence"],
                                "selected")
                        ]
                    },
                    RetrievedFactIds =
                    [
                        result.RetrievedFactIds[0] with { MaterialEntityId = "material-2" }
                    ],
                    Completeness = new RelationshipResultCompleteness(
                        "partial", 2, 2, 1, 1, false, "requested-facts-missing-for-some-targets")
                };
                break;
            case "wrong-snapshot":
                result = result with
                {
                    Traversal = result.Traversal with { SnapshotRevision = 2 }
                };
                break;
            case "wrong-authorization":
                result = result with
                {
                    Traversal = result.Traversal with { AuthorizationDecisionId = "decision-other" }
                };
                break;
            case "ineligible-citation":
                contextFact = fact with { CitationEligible = false };
                break;
        }

        var context = Context([contextFact]) with { RelationshipResults = [result] };
        var block = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context));

        Assert.Empty(block.RelationshipResults);
    }

    [Fact]
    public void Build_PreservesAmbiguousAndUnresolvedTraversalsWithoutTargetFacts()
    {
        var traversals = new[]
        {
            Traversal() with
            {
                TargetEntityIds = ["material-no-fact"],
                SourceEvidenceIds = []
            },
            Traversal() with
            {
                ResolutionStatus = "ambiguous",
                AmbiguityStatus = "multiple-candidates",
                TargetEntityIds = ["material-1", "material-2"],
                SourceEvidenceIds = []
            },
            Traversal() with
            {
                ResolutionStatus = "unresolved",
                AmbiguityStatus = "no-candidate",
                TargetEntityIds = [],
                SourceEvidenceIds = []
            }
        };
        var context = Context([]) with { RelationshipTraversals = traversals };

        var relationshipContext = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context));

        Assert.Equal(["resolved", "ambiguous", "unresolved"],
            relationshipContext.RelationshipTraversals.Select(traversal => traversal.ResolutionStatus));
        Assert.All(relationshipContext.RelationshipTraversals, traversal =>
            Assert.All(traversal.TargetFacts, target => Assert.Empty(target.Facts)));
        Assert.Empty(relationshipContext.RelationshipTraversals[2].TargetFacts);
    }

    [Fact]
    public void Build_PreservesRelationshipOnlyResolutionWithoutRequestedFacts()
    {
        var traversal = Traversal() with
        {
            RequestedFieldIds = [],
            SourceEvidenceIds = []
        };
        var workload = new QuestionWorkloadPlan(
            [QuestionWorkloadCategory.RelationshipExplanation],
            [],
            ["Windchill", "SAP"],
            [],
            [],
            false);
        var context = Context([]) with { RelationshipTraversals = [traversal] };

        var block = Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(workload, context));

        Assert.Empty(block.Rules);
        Assert.Equal("resolved", Assert.Single(block.RelationshipTraversals).ResolutionStatus);
        Assert.Empty(block.RelationshipTraversals.Single().RequestedFieldIds);
    }

    [Fact]
    public void Build_MarksConflictingTargetsForOneMappingAmbiguous()
    {
        var mappings = new[]
        {
            Mapping("mapping-conflict", "material-1", "mapping-evidence-1", "mapping-citation-1"),
            Mapping("mapping-conflict", "material-2", "mapping-evidence-2", "mapping-citation-2")
        };
        var rule = BuildFor("WC_SAP_PART_TO_STOCK", mappings, []);

        Assert.Equal("ambiguous", rule.ResolutionStatus);
        Assert.Equal(["material-1", "material-2"], rule.Mappings.Select(mapping => mapping.TargetEntityId));
    }

    [Fact]
    public void Build_RejectsMappingReferencesAbsentFromCompiledEvidenceAndCitations()
    {
        var mapping = Mapping(
            "mapping-1",
            "material-1",
            "missing-evidence",
            "missing-citation");
        var context = Context([], []) with
        {
            RelationshipMappings = [mapping]
        };
        var rule = Assert.Single(Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], ["sap.stock.blocked"]),
                context)).Rules, candidate => candidate.Rule.RuleId == "WC_SAP_PART_TO_STOCK");

        Assert.Equal("unresolved", rule.ResolutionStatus);
        Assert.Empty(rule.Mappings);
    }

    [Fact]
    public void Build_PreservesPreferredProductJoinEligibilityAndTaxonomyRestrictions()
    {
        var preferredProduct = BuildFor(
            "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
            [Mapping("preferred-product", "material-1", "mapping-evidence-1", "mapping-citation-1")],
            [
                Fact("Windchill", "part-1", "windchill.part.preferred-product-id", "preferred-product"),
                Fact("SAP", "material-1", "sap.material.preferred-product-id", "sap-preferred-product")
            ]);
        var taxonomy = BuildFor(
            "WC_SAP_MATERIAL_TYPE_TAXONOMY",
            [Mapping("taxonomy", "material-1", "mapping-evidence-1", "mapping-citation-1")],
            [
                Fact("Windchill", "part-1", "windchill.part.product-view", "product-view"),
                Fact("SAP", "material-1", "sap.material.material-type", "material-type")
            ]);

        Assert.Equal("unresolved", preferredProduct.ResolutionStatus);
        Assert.Empty(preferredProduct.Mappings);
        Assert.Equal("mapping-required", taxonomy.ResolutionStatus);
        Assert.Empty(taxonomy.Mappings);
    }

    [Fact]
    public void Compile_CopiesOnlyExplicitMappingsAndDoesNotConvertGraphEdges()
    {
        var mapping = Mapping(
            "mapping-1",
            "material-1",
            "mapping-evidence-1",
            "mapping-citation-1");
        var input = new ContextCompilationInput(
            new RuntimeRequestContext("request-1", "trace-1", null, null),
            "investigation-1",
            null,
            new ImpactScope(new HashSet<string>(), 1, new HashSet<string>(), null),
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            new EvidenceRetrievalResult(
                "investigation-1",
                [new RelationshipEvidence(
                    "graph-relationship",
                    "part-1",
                    "material-1",
                    "related",
                    null,
                    ["graph-evidence"])],
                [],
                [],
                [],
                "source-v1",
                "ontology-v1",
                "decision-1",
                "request-1",
                "trace-1"),
            new ContextBudget(10_000))
        {
            WorkloadPlan = Workload(
                ["Windchill", "SAP"],
                ["sap.stock.blocked"]),
            RelationshipMappings = [mapping]
        };

        var package = Assert.IsType<ContextPackage>(new ContextCompiler().Compile(input).Package);
        var packageWithoutMappings = Assert.IsType<ContextPackage>(
            new ContextCompiler().Compile(input with
            {
                RelationshipMappings = Array.Empty<WindchillSapRelationshipMappingEvidence>()
            }).Package);

        Assert.Equal([mapping], package.RelationshipMappings);
        Assert.NotEqual(packageWithoutMappings.PackageId, package.PackageId);
        Assert.Equal("unresolved", Assert.Single(
            Assert.IsType<WindchillSapRelationshipContextBlock>(package.RelationshipContext).Rules,
            rule => rule.Rule.RuleId == "WC_SAP_PART_TO_STOCK").ResolutionStatus);
        Assert.DoesNotContain(
            package.RelationshipMappings,
            candidate => candidate.MappingId == "graph-relationship");
    }

    private static WindchillSapRelationshipRuleContext BuildFor(
        string ruleId,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> mappings,
        IReadOnlyList<EngineeringFactEvidence> facts)
    {
        var rule = Catalog.Rules.Single(candidate => candidate.RuleId == ruleId);
        var matchingField = rule.FactualFieldIds.First();
        return Assert.Single(Assert.IsType<WindchillSapRelationshipContextBlock>(
            new WindchillSapRelationshipContextBuilder().Build(
                Workload(["Windchill", "SAP"], [matchingField]),
                Context(facts, mappings))).Rules, context => context.Rule.RuleId == ruleId);
    }

    private static QuestionWorkloadPlan Workload(
        IReadOnlyList<string> applications,
        IReadOnlyList<string> fields) =>
        new(
            [QuestionWorkloadCategory.ExactStructuredFact],
            fields,
            applications,
            [],
            [],
            false);

    private static ContextPackage Context(
        IReadOnlyList<EngineeringFactEvidence> facts,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence>? mappings = null)
    {
        var sources = (mappings ?? [])
            .SelectMany(mapping => mapping.EvidenceIds.Select((evidenceId, index) =>
                new EvidenceSourceReference(
                    evidenceId,
                    "relationship-mapping",
                    "mapping-source",
                    mapping.MappingId,
                    null,
                    null,
                    null,
                    "mapping-provenance",
                    "decision-1",
                    mapping.CitationIds.ElementAtOrDefault(index))))
            .ToArray();
        return new ContextPackage(
            new RuntimeRequestContext("request-1", "trace-1", null, null),
            "investigation-1",
            "package-1",
            "1.0",
            "1.0",
            "decision-1",
            null,
            new ImpactScope(new HashSet<string>(), 1, new HashSet<string>(), null),
            [],
            sources,
            [])
        {
            EngineeringFacts = facts,
            RelationshipMappings = mappings ?? Array.Empty<WindchillSapRelationshipMappingEvidence>()
        };
    }

    private static WindchillSapRelationshipMappingEvidence Mapping(
        string mappingId,
        string targetEntityId,
        string evidenceId,
        string citationId) =>
        new(
            mappingId,
            "WC_SAP_PART_TO_STOCK",
            "Windchill",
            "part-1",
            "SAP",
            targetEntityId,
            [evidenceId],
            [citationId],
            new EngineeringFactProvenance(
                "mapping-source",
                "mapping-provider",
                mappingId,
                null,
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-12-02T00:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative));

    private static WindchillSapRelationshipTraversalEvidence Traversal() =>
        new()
        {
            RuleId = "WC_SAP_PART_MATERIAL",
            RelationshipType = "REPRESENTS_SAME_PRODUCT",
            RelationshipBasis = "approved-project-assumption",
            ResolutionStatus = "resolved",
            ResolutionMethod = "material-number",
            ResolutionScore = 0.91,
            ResolutionDurationMs = 125,
            AmbiguityStatus = "none",
            CandidatesConsidered =
            [
                new WindchillSapRelationshipTraversalCandidate
                {
                    EntityId = "material-1",
                    Score = 0.91,
                    MatchedFieldPair = "part.number=material.number"
                }
            ],
            SourceApplication = "Windchill",
            SourceEntityType = "part",
            SourceEntityId = "part-1",
            TargetApplication = "SAP",
            TargetEntityType = "material",
            TargetEntityIds = ["material-1"],
            TraversalPath =
            [
                new WindchillSapRelationshipTraversalStep
                {
                    Application = "Windchill",
                    EntityType = "part",
                    EntityId = "part-1"
                },
                new WindchillSapRelationshipTraversalStep
                {
                    Application = "SAP",
                    EntityType = "material"
                }
            ],
            SourceEvidenceIds = ["blocked-1-evidence"],
            RequestedFieldIds = ["sap.stock.blocked"],
            SnapshotRevision = 1,
            AuthorizationDecisionId = "decision-1"
        };

    private static RelationshipResultEnvelope RelationshipResult(
        IReadOnlyList<string> targetIds,
        IReadOnlyList<EngineeringFactEvidence> facts,
        string completenessStatus)
    {
        var targetRefs = targetIds
            .Select(targetId => new RelationshipEntityReference("SAP", "material", targetId))
            .ToArray();
        var factReferences = facts
            .Select(fact =>
            {
                var materialId = targetIds[0];
                var isStockMetric = !string.Equals(fact.SourceEntityId, materialId, StringComparison.Ordinal);
                return new RelationshipRetrievedFactReference(
                    fact.FactId,
                    fact.SourceEntityId,
                    fact.FieldId,
                    materialId,
                    isStockMetric ? fact.SourceEntityId : null);
            })
            .ToArray();
        var candidates = targetIds
            .Select(targetId => new RelationshipResolutionCandidate(
                targetId,
                0.96,
                new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber"),
                facts.SelectMany(fact => fact.EvidenceIds).Distinct(StringComparer.Ordinal).ToArray(),
                "selected"))
            .ToArray();
        var edges = targetIds
            .Select(targetId => new RelationshipStructuralEdgeReference(
                $"edge-part-{targetId}",
                "part-1",
                targetId,
                "REPRESENTS_SAME_PRODUCT",
                facts.SelectMany(fact => fact.EvidenceIds).Distinct(StringComparer.Ordinal).ToArray()))
            .Concat(factReferences
                .Where(reference => reference.StockMetricEntityId is not null)
                .Select(reference => new RelationshipStructuralEdgeReference(
                    $"edge-{reference.MaterialEntityId}-{reference.StockMetricEntityId}",
                    reference.MaterialEntityId,
                    reference.StockMetricEntityId!,
                    "HAS_STOCK_METRIC",
                    facts.Single(fact => fact.FactId == reference.FactId).EvidenceIds)))
            .ToArray();
        var returnedFactCount = factReferences.Select(reference => reference.FactId)
            .Distinct(StringComparer.Ordinal).Count();
        var reason = completenessStatus == "complete"
            ? null
            : "requested-facts-missing-for-some-targets";
        return new RelationshipResultEnvelope(
            new RelationshipEntityReference("Windchill", "part", "part-1", "WT-PART-1"),
            new RelationshipResultMetadata(
                "REPRESENTS_SAME_PRODUCT",
                "windchill-to-sap",
                "WC_SAP_PART_MATERIAL",
                "windchill-sap-v2",
                "approved-project-assumption",
                facts.SelectMany(fact => fact.EvidenceIds).Take(1).ToArray()),
            targetRefs,
            new RelationshipRecordResolution(
                "exact-identity-field",
                targetIds,
                [new RelationshipIdentityFieldPair("esiMaterialNumber", "materialNumber")],
                0.96,
                candidates,
                "not-ambiguous",
                "windchill-sap-v2"),
            new RelationshipTraversal(
                "part-material-stock-v1",
                edges,
                factReferences
                    .Where(reference => reference.StockMetricEntityId is not null)
                    .Select(reference => reference.StockMetricEntityId!)
                    .ToArray(),
                "investigation-1",
                1,
                "decision-1"),
            factReferences,
            new RelationshipResultCompleteness(
                completenessStatus,
                targetIds.Count,
                targetIds.Count,
                returnedFactCount,
                returnedFactCount,
                false,
                reason),
            1.0);
    }

    private static EngineeringFactEvidence Fact(
        string application,
        string entityId,
        string fieldId,
        string factId) =>
        new(
            "1.0",
            factId,
            "investigation-1",
            1,
            application,
            entityId,
            application.Equals("SAP", StringComparison.OrdinalIgnoreCase) ? "material" : "part",
            fieldId,
            fieldId,
            fieldId,
            EngineeringFactRole.EntityAttribute,
            JsonDocument.Parse("\"value\"").RootElement.Clone(),
            EngineeringFactValueType.Identifier,
            EngineeringFactValueType.Identifier,
            null,
            null,
            null,
            null,
            null,
            [],
            null,
            null,
            null,
            null,
            null,
            null,
            EngineeringFactFreshness.Current,
            EngineeringFactCompleteness.Complete,
            EngineeringFactDerivationStatus.Raw,
            null,
            [],
            [$"{factId}-evidence"],
            [$"{factId}-citation"],
            true,
            EngineeringFactAuthority.SourceAuthoritative,
            new EngineeringFactProvenance(
                application,
                "test-provider",
                entityId,
                null,
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-12-02T00:00:00Z"),
                EngineeringFactAuthority.SourceAuthoritative),
            "decision-1");
}
