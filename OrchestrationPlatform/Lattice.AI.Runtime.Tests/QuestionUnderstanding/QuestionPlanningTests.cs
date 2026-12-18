using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.QuestionUnderstanding;
using Lattice.AI.Runtime.ScopePlanning;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Conversation;

namespace Lattice.AI.Runtime.Tests.QuestionUnderstanding;

public sealed class QuestionPlanningTests
{
    private readonly QuestionInterpreter _interpreter = new();

    [Fact]
    public void ResolveFieldIds_PlansExplicitAndAttributeLedWindchillConfigitQuestions()
    {
        const string explicitQuestion =
            "For Windchill Part 0000003874, what is the Configit rule expression?";
        const string attributeLedQuestion =
            "What is this part's rule expression?";

        foreach (var question in new[] { explicitQuestion, attributeLedQuestion })
        {
            var applications = FactFieldNeedResolver.ResolveApplications(question);
            var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

            Assert.Contains("windchill", applications);
            Assert.Contains("configit", applications);
            Assert.Contains("windchill.part.identity", fieldIds);
            Assert.Contains("configit.rule.expression", fieldIds);
            Assert.Contains("configit.rule.identity", fieldIds);
            Assert.DoesNotContain("configit.feature.identity", fieldIds);
        }
    }

    [Fact]
    public void IsWindchillAllApplicationRequest_RequiresAllApplicationsAndWindchillAnchor()
    {
        var method = typeof(FactFieldNeedResolver).GetMethod(
            "IsWindchillAllApplicationRequest",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(method);

        bool IsAllApplicationRequest(string question, IReadOnlyList<string> applications) =>
            (bool)method!.Invoke(null, [question, applications])!;

        var applications = new[] { "Windchill", "Codebeamer", "Configit", "SAP" };
        Assert.True(IsAllApplicationRequest(
            "For Windchill Part 0000003874, show its fields across Codebeamer, Configit, and SAP.",
            applications));
        Assert.True(IsAllApplicationRequest(
            "For Windchill Part OR:wt.part.WTPart:1717121, show its fields across Codebeamer, Configit, and SAP.",
            applications));
        Assert.True(IsAllApplicationRequest(
            "For 0000003874, show its fields across Codebeamer, Configit, and SAP.",
            applications));
        foreach (var missingApplication in applications)
        {
            Assert.False(IsAllApplicationRequest(
                "For Windchill Part 0000003874, show its fields across Codebeamer, Configit, and SAP.",
                applications.Except([missingApplication], StringComparer.OrdinalIgnoreCase).ToArray()));
        }

        Assert.False(IsAllApplicationRequest(
            "For Windchill Part, show its fields across Codebeamer, Configit, and SAP.",
            applications));
    }

    [Fact]
    public void Interpret_ResolvesFieldsForWindchillAllApplicationRequest()
    {
        const string question =
            "For Windchill Part OR:wt.part.WTPart:1717121, show the Codebeamer requirement title and status, the Configit rule expression and enabled value, and the SAP material number, unrestricted stock, plant, and unit.";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Equal(
            ["codebeamer", "configit", "sap", "windchill"],
            workload.SourceApplications.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("requirement.status", workload.FieldIds);
        Assert.Contains("configit.rule.expression", workload.FieldIds);
        Assert.Contains("configit.rule.enabled", workload.FieldIds);
        Assert.Contains("sap.material.material-number", workload.FieldIds);
        Assert.Contains("sap.stock.unrestricted", workload.FieldIds);
        Assert.Contains("sap.stock.plant", workload.FieldIds);
        Assert.Contains("sap.stock.unit", workload.FieldIds);
    }

    [Fact]
    public void Interpret_DoesNotExpandWindchillPairRequestsToOtherApplications()
    {
        var pairRequests = new[]
        {
            (
                "For Windchill Part 0000003874, what is the Configit rule expression?",
                new[] { "windchill", "configit" }),
            (
                "Which requirements are linked to Windchill Part OR:wt.part.WTPart:1717121?",
                new[] { "windchill", "codebeamer" }),
            (
                "What is the unrestricted stock for the SAP Material connected to Windchill Part OR:wt.part.WTPart:1717121? Include plant and unit.",
                new[] { "windchill", "sap" })
        };

        foreach (var (question, expectedApplications) in pairRequests)
        {
            var result = _interpreter.Interpret(
                new ImpactAnswerRequest("investigation-1", question),
                RequestContext());
            var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

            Assert.Equal(
                expectedApplications.Order(StringComparer.OrdinalIgnoreCase),
                workload.SourceApplications.Order(StringComparer.OrdinalIgnoreCase));
            Assert.All(workload.FieldIds, fieldId =>
                Assert.Contains(
                    FactFieldNeedResolver.Registry.FindById(fieldId),
                    field => expectedApplications.Contains(
                        field.SourceApplication,
                        StringComparer.OrdinalIgnoreCase)));
        }
    }

    [Theory]
    [InlineData(
        "For SAP Material M-200, which Windchill Part is linked to it?",
        "windchill,sap",
        "windchill.part.identity,sap.material.material-number")]
    [InlineData(
        "For Configit Work Item 305, which Windchill Part is linked to it?",
        "windchill,configit",
        "windchill.part.identity,configit.work-item.native-id")]
    [InlineData(
        "For Codebeamer Requirement 1190, which Windchill Part is linked to it?",
        "windchill,codebeamer",
        "windchill.part.identity,codebeamer.requirement.requirement-id,requirement.native-id")]
    public void Interpret_PlansTargetRootedWindchillPairRequests(
        string question,
        string applicationsCsv,
        string fieldIdsCsv)
    {
        var expectedApplications = applicationsCsv.Split(',');
        var expectedFieldIds = fieldIdsCsv.Split(',');

        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Equal(
            expectedApplications.Order(StringComparer.OrdinalIgnoreCase),
            workload.SourceApplications.Order(StringComparer.OrdinalIgnoreCase));
        foreach (var fieldId in expectedFieldIds)
        {
            Assert.Contains(fieldId, workload.FieldIds);
        }
    }

    [Fact]
    public void ResolveFieldIds_DoesNotAddPairDefaultsToAllApplicationRequests()
    {
        const string question =
            "For Windchill Part 0000003874, show linked Codebeamer requirement title and status, the Configit rule expression and enabled value, and the SAP material number, unrestricted stock, plant, and unit.";
        var applications = new[] { "windchill", "codebeamer", "configit", "sap" };

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question, applications);

        Assert.DoesNotContain("codebeamer.requirement.requirement-id", fieldIds);
        Assert.DoesNotContain("requirement.native-id", fieldIds);
        Assert.DoesNotContain("configit.work-item.identity", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_ResolvesEveryConfigitFieldFromItsRegisteredAlias()
    {
        var configitFields = FactFieldNeedResolver.Registry.Fields
            .Where(field => string.Equals(
                field.SourceApplication,
                "configit",
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(44, configitFields.Length);
        foreach (var field in configitFields)
        {
            var alias = field.Aliases.FirstOrDefault() ?? field.DisplayLabel;
            var question = $"For Windchill Part 0000003874, what is the Configit {alias}?";
            var resolved = FactFieldNeedResolver.ResolveFieldIds(question);

            Assert.Contains(field.FieldId, resolved);
            Assert.Contains("windchill.part.identity", resolved);
        }
    }

    [Theory]
    [InlineData(
        "For Windchill Part 0000003874, show the Configit rule expressions and family codes.",
        "configit.rule.expression",
        "configit.family.code")]
    [InlineData(
        "For part 0000003874, compare rule expressions with family codes.",
        "configit.rule.expression",
        "configit.family.code")]
    [InlineData(
        "What rule descriptions and feature descriptions are available for part 0000003874?",
        "configit.rule.description",
        "configit.feature.description")]
    public void ResolveFieldIds_RecognizesPluralConfigitFieldAliasesInWindchillQuestions(
        string question,
        string expectedFirstField,
        string expectedSecondField)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("configit", result.WorkloadPlan.SourceApplications);
        Assert.Contains("windchill.part.identity", result.WorkloadPlan.FieldIds);
        Assert.Contains(expectedFirstField, result.WorkloadPlan.FieldIds);
        Assert.Contains(expectedSecondField, result.WorkloadPlan.FieldIds);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
    }

    [Fact]
    public void ResolveFieldIds_MapsUnqualifiedDescriptionsForBarePartConfigitQuestions()
    {
        const string question =
            "For `0000003874`, compare the available descriptions with the enabled values. Keep values separate if the records cannot be reliably linked.";

        var applications = FactFieldNeedResolver.ResolveApplications(question);
        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("windchill", applications);
        Assert.Contains("configit", applications);
        Assert.Contains("windchill.part.identity", fieldIds);
        Assert.Contains("configit.rule.description", fieldIds);
        Assert.Contains("configit.rule.enabled", fieldIds);
        Assert.DoesNotContain("configit.product-model.description", fieldIds);
        Assert.DoesNotContain("configit.family.description", fieldIds);
        Assert.DoesNotContain("configit.feature.description", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_MapsAttributeLedWorkItemStatusAndIdsForBarePartNumber()
    {
        const string question =
            "I’m looking at part `0000003874`—what statuses and IDs are recorded for its work items? Keep each status tied to its own item.";

        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("configit", result.WorkloadPlan.SourceApplications);
        Assert.Contains("windchill.part.identity", result.WorkloadPlan.FieldIds);
        Assert.Contains("configit.work-item.status", result.WorkloadPlan.FieldIds);
        Assert.Contains("configit.work-item.native-id", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("configit.rule.enabled", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void ResolveFieldIds_MapsOnOffValueToRuleEnabledWithoutProductDetailValue()
    {
        const string question =
            "For part `0000003874`, compare each rule expression with its on/off value. Keep records separate and cite the values.";

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("configit.rule.expression", fieldIds);
        Assert.Contains("configit.rule.enabled", fieldIds);
        Assert.DoesNotContain("configit.product-detail.value", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_DoesNotTreatEnabledValueAsProductDetailValue()
    {
        const string question =
            "For Windchill Part `0000003874`, list each Configit candidate’s family code and rule-enabled value; mark any missing values.";

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("configit.family.code", fieldIds);
        Assert.Contains("configit.rule.enabled", fieldIds);
        Assert.DoesNotContain("configit.product-detail.value", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_DoesNotTreatFamilyCodesAsRuleCodes()
    {
        const string question =
            "For part `0000003874`, what feature descriptions and family codes are present? If a description is missing, say so without dropping the codes.";

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("configit.family.code", fieldIds);
        Assert.Contains("configit.feature.description", fieldIds);
        Assert.DoesNotContain("configit.rule.code", fieldIds);
        Assert.DoesNotContain("configit.product-detail.value", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_KeepsWorkItemStatusSeparateFromRuleEnabled()
    {
        const string question =
            "For Windchill Part `0000003874`, what Configit work-item status and native ID are recorded? Keep the work-item identity and status tied to their evidence.";

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("configit.work-item.status", fieldIds);
        Assert.Contains("configit.work-item.native-id", fieldIds);
        Assert.DoesNotContain("configit.rule.enabled", fieldIds);
    }

    [Fact]
    public void ResolveFieldIds_KeepsExplicitConfigitDescriptionsAndEnabledStatusNarrow()
    {
        const string question =
            "For Windchill Part 0000003874, what is the Configit rule expression, rule description, product model description and enabled status?";

        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.Contains("configit.rule.expression", fieldIds);
        Assert.Contains("configit.rule.description", fieldIds);
        Assert.Contains("configit.product-model.description", fieldIds);
        Assert.Contains("configit.rule.enabled", fieldIds);
        Assert.DoesNotContain("configit.family.description", fieldIds);
        Assert.DoesNotContain("configit.feature.description", fieldIds);
        Assert.DoesNotContain("configit.localization.language.description", fieldIds);
        Assert.DoesNotContain("configit.work-item.status", fieldIds);
    }

    [Theory]
    [InlineData("What is the status for this part?")]
    [InlineData("Compare SAP inventory value with Configit rule expression.")]
    public void ResolveFieldIds_DoesNotActivateWindchillConfigitForUnrelatedOrAmbiguousQuestions(
        string question)
    {
        var applications = FactFieldNeedResolver.ResolveApplications(question);
        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(question);

        Assert.False(FactFieldNeedResolver.IsWindchillConfigitRelationshipQuestion(question));
        Assert.DoesNotContain("windchill.part.identity", fieldIds);
    }

    [Fact]
    public void Interpret_ExtractsOnlyAnExplicitEntityIdentifier()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", "What is impacted if Requirement R-123 changes?"),
            RequestContext());

        Assert.Equal(ImpactQuestionType.EngineeringImpact, result.Type);
        Assert.Equal("R-123", result.CandidateEntityId);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_ScopesWindchillNativeIdentifierInCrossApplicationFactPlan()
    {
        const string partId = "OR:wt.part.WTPart:1717121";
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                $"Which SAP material is explicitly mapped to Windchill Part {partId}?"),
            RequestContext());

        Assert.Equal(partId, interpretation.CandidateEntityId);

        var authorization = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-1",
            "decision-1",
            new HashSet<string> { "investigation:read-impact-evidence" },
            DateTimeOffset.UtcNow.AddMinutes(1));
        var plan = new ScopePlanner().Plan(
            interpretation,
            subject: null,
            authorization,
            RequestContext());

        Assert.Equal([partId], plan.FactEvidencePlan?.ExactIdentifiers);
    }

    [Theory]
    [InlineData("For Windchill Part 0000003874, what is the Configit rule expression?")]
    [InlineData("For Part `0000003874`, what is the Configit rule expression?")]
    public void Interpret_ScopesExplicitWindchillPartNumberWithoutTreatingItAsEntityId(
        string question)
    {
        const string partNumber = "0000003874";
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var authorization = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-1",
            "decision-1",
            new HashSet<string> { "investigation:read-impact-evidence" },
            DateTimeOffset.UtcNow.AddMinutes(1));

        var plan = new ScopePlanner().Plan(
            interpretation,
            subject: null,
            authorization,
            RequestContext());

        Assert.Null(interpretation.CandidateEntityId);
        Assert.Equal([partNumber], interpretation.ExplicitIdentifiers);
        Assert.Equal([partNumber], plan.FactEvidencePlan?.ExactIdentifiers);
    }

    [Fact]
    public void Interpret_UsesBareNumericPartAsExactSelectorForConfigitFieldQuestions()
    {
        const string partNumber = "0000003874";
        const string question =
            "For `0000003874`, compare the available descriptions with the enabled values. Keep values separate if the records cannot be reliably linked.";
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var authorization = new AuthorizationScope(
            "tenant-1",
            "subject-1",
            "policy-1",
            "decision-1",
            new HashSet<string> { "investigation:read-impact-evidence" },
            DateTimeOffset.UtcNow.AddMinutes(1));

        var plan = new ScopePlanner().Plan(
            interpretation,
            subject: null,
            authorization,
            RequestContext());

        Assert.Null(interpretation.CandidateEntityId);
        Assert.Equal([partNumber], interpretation.ExplicitIdentifiers);
        Assert.Equal([partNumber], plan.FactEvidencePlan?.ExactIdentifiers);
    }

    [Fact]
    public void Interpret_RequiresAnActiveInvestigationButAllowsInvestigationWideQuestions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(" ", "What is affected?"),
            RequestContext());

        Assert.Null(result.CandidateEntityId);
        Assert.Contains(result.ClarificationReasons, reason => reason.Contains("active investigation"));
        Assert.DoesNotContain(result.ClarificationReasons, reason => reason.Contains("explicit requirement"));
    }

    [Fact]
    public void Interpret_ClarifiesWhenQuestionContainsMultiplePossibleSubjects()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", "What impacts R-123 or REQ-987?"),
            RequestContext());

        Assert.Null(result.CandidateEntityId);
        Assert.Contains(result.ClarificationReasons, reason => reason.Contains("multiple possible"));
    }

    [Fact]
    public void Plan_UsesBoundedImpactScopeOnlyAfterExplicitResolution()
    {
        var scope = new ScopePlanner().Plan(
            new QuestionInterpretation(
                ImpactQuestionType.EngineeringImpact,
                "What changes if ABC-123 is revised?",
                null,
                "ABC-123",
                null,
                Array.Empty<string>()),
            new ResolvedEntity("windchill", "Part", "part-123", "Part"),
            new AuthorizationScope("tenant-1", "subject-1", "policy-1", "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Equal(ScopePlanningDisposition.Ready, scope.Disposition);
        Assert.Equal(3, scope.Scope?.MaxHops);
    }

    [Theory]
    [InlineData("What is the unrestricted SAP stock for this material?", "sap.stock.unrestricted", "sap")]
    [InlineData("What is the requirement title in Codebeamer?", "requirement.title", "codebeamer")]
    [InlineData("What is the enabled Configit rule?", "configit.rule.enabled", "configit")]
    [InlineData("What is the weight in Windchill?", "windchill.part.weight", "windchill")]
    public void Interpret_ResolvesExactFieldsAndApplicationsFromTheSharedRegistry(
        string question,
        string fieldId,
        string sourceApplication)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal([fieldId], result.WorkloadPlan.FieldIds);
        Assert.Contains(sourceApplication, result.WorkloadPlan.SourceApplications);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Theory]
    [InlineData("0000003874")]
    [InlineData("123")]
    public void Interpret_PreservesRequestedCodebeamerCandidateFieldsAlongsideWindchillSelector(
        string partNumber)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                $"For Windchill Part number {partNumber}, report the supplied Codebeamer candidates' IDs and titles. Treat the number only as a Windchill selector; do not equate it with a Codebeamer ID."),
            RequestContext());

        Assert.Contains("codebeamer.requirement.requirement-id", result.WorkloadPlan.FieldIds);
        Assert.Contains("requirement.title", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.identity", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("windchill.part.number", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("codebeamer", result.WorkloadPlan.SourceApplications);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
    }

    [Fact]
    public void Interpret_ResolvesSingularCategoryAndSeverityForWindchillCodebeamerQuestions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Retrieve the Windchill Part's dimensions and weight alongside every supplied Codebeamer Requirement's description, category, and severity."),
            RequestContext());

        Assert.Contains("requirement.description", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.categories", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.severities", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.dimension", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.weight", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesWindchillLatestFlagInVersionComparison()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Compare the Windchill Part's version/latest values with each Codebeamer Requirement's version/stale values. Keep the systems' fields distinct and do not infer equivalence."),
            RequestContext());

        Assert.Contains("windchill.part.version", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.latest", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.version", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.stale", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesMaterialAndChemicalCompositionForWindchillCodebeamerQuestion()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What material and chemical-composition values are recorded for the Windchill Part, and what project and tracker values are recorded for each Codebeamer Requirement? Cite the source for every value."),
            RequestContext());

        Assert.Contains("windchill.part.material-composition", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.chemical-composition", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesHyphenatedMaterialCompositionForAttributeLedQuestion()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which project and tracker contain the supplied requirements, and what material-composition value is recorded for the part? Cite each available value and identify gaps."),
            RequestContext());

        Assert.Contains("windchill.part.material-composition", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPartSourceRoleAndPluralRequirementStatuses()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "List the part's preferred product ID and source role, then the supplied requirements' titles and statuses. Do not infer which requirement belongs to the part."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.preferred-product-id", workload.FieldIds);
        Assert.Contains("windchill.part.source-role", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("requirement.status", workload.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPartNumberWhenWindchillIdentityIsRequested()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "For Windchill Part number 0000003874, give the Windchill identity and lifecycle state and every supplied Codebeamer Requirement's ID, title, and priority. Retain all candidates and distinguish assumed scope from a verified assignment."),
            RequestContext());

        Assert.Contains("windchill.part.number", result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill.part.lifecycle-state", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void IsWindchillCodebeamerPartAssignmentQuestion_RecognizesExplicitRelationshipCaveatRequest()
    {
        const string question =
            "List the Windchill Part number, preferred product ID, and source role together with each Codebeamer Requirement's ID, title, and status. Explain that values from different systems do not by themselves prove a relationship.";

        Assert.True(FactFieldNeedResolver.IsWindchillCodebeamerPartAssignmentQuestion(question));

    }

    [Fact]
    public void Interpret_ResolvesSapStockForAnExplicitWindchillPart()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the unrestricted stock for Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());

        Assert.Equal(["sap.stock.unrestricted"], result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(QuestionWorkloadCategory.ExactStructuredFact, result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_DoesNotTreatPlantFilterAsASecondRequestedStockField()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the blocked stock for SAP material MAT7893 at plant 1001?"),
            RequestContext());

        Assert.Equal(["sap.stock.blocked"], Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPlantWhenItIsTheRequestedOutput()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the plant for SAP material MAT7893?"),
            RequestContext());

        Assert.Equal(["sap.stock.plant"], Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesStockAndPlantWhenBothAreExplicitOutputs()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What are the blocked stock and plant for SAP material MAT7893?"),
            RequestContext());

        Assert.Equal(
            ["sap.stock.blocked", "sap.stock.plant"],
            Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan).FieldIds);
    }

    [Theory]
    [InlineData(
        "When was the stock snapshot for SAP material MAT7893 captured, and is it from the fallback snapshot?",
        "sap.stock.snapshot-captured-at|sap.stock.data-source")]
    [InlineData(
        "Which SAP material is explicitly mapped to Windchill Part OR:wt.part.WTPart:1717121?",
        "sap.material.material-number|windchill.part.identity")]
    [InlineData(
        "What is the blocked stock for the SAP material mapped to Windchill Part OR:wt.part.WTPart:1717121 at plant 1001?",
        "sap.stock.blocked|sap.material.material-number|windchill.part.identity")]
    [InlineData(
        "Does a shared preferredProductId by itself prove that Windchill Part OR:wt.part.WTPart:1717121 is linked to SAP material MAT7893?",
        "windchill.part.preferred-product-id|sap.material.preferred-product-id|windchill.part.identity|sap.material.material-number")]
    [InlineData(
        "Does SAP movement 4900000311 prove that Windchill Change Notice 00042 caused a material movement?",
        "windchill.change-notice.number|sap.material-movement.material-document")]
    [InlineData(
        "Can the Windchill Part OR:wt.part.WTPart:1717121's material composition be compared with SAP material type ROH without an approved taxonomy mapping?",
        "windchill.part.identity|windchill.part.material-composition|sap.material.material-type")]
    public void Interpret_ResolvesFieldsForWindchillSapRelationshipQuestions(
        string question,
        string expectedFieldIds)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Equal(
            expectedFieldIds.Split('|').OrderBy(fieldId => fieldId, StringComparer.Ordinal),
            workload.FieldIds.OrderBy(fieldId => fieldId, StringComparer.Ordinal));
        Assert.Contains("sap", workload.SourceApplications);
        if (expectedFieldIds.Contains("windchill.", StringComparison.Ordinal))
        {
            Assert.Contains("windchill", workload.SourceApplications);
        }
    }

    [Fact]
    public void Interpret_PlansProductIdentityMatchAsANarrowCrossApplicationFact()
    {
        const string question =
            "Which SAP Material matches the product identity of Windchill Part OR:wt.part.WTPart:1717121?";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal(
            ["windchill.part.identity", "sap.material.material-number"],
            result.WorkloadPlan.FieldIds);
        Assert.Equal(
            [QuestionWorkloadCategory.ExactStructuredFact],
            result.WorkloadPlan.Categories);
        Assert.True(result.WorkloadPlan.IsExactStructuredFactOnly);
    }

    [Fact]
    public void Interpret_PlansConnectedPartStockQuestionWithIdentityAndStockFields()
    {
        const string question =
            "What is the unrestricted stock for the SAP Material connected to Windchill Part OR:wt.part.WTPart:1717121? Include plant and unit.";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.Contains("sap.material.material-number", workload.FieldIds);
        Assert.Contains("sap.stock.unrestricted", workload.FieldIds);
        Assert.Contains("sap.stock.plant", workload.FieldIds);
        Assert.Contains("sap.stock.unit", workload.FieldIds);
        Assert.Equal(
            [QuestionWorkloadCategory.ExactStructuredFact],
            workload.Categories);
        Assert.True(workload.IsExactStructuredFactOnly);
    }

    [Fact]
    public void Interpret_PlansWindchillCodebeamerRelationshipWithCandidateIdentityFields()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which requirements are linked to Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("requirement.native-id", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.native-id", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.number", workload.FieldIds);
        Assert.DoesNotContain("codebeamer.requirement.priority", workload.FieldIds);
        Assert.Contains("windchill", workload.SourceApplications);
        Assert.Contains("codebeamer", workload.SourceApplications);
    }

    [Fact]
    public void Interpret_RecognizesAttributeLedPartAndRequirementQuestionWithoutApplicationNames()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "For part number 0000003874, give its revision and lifecycle state, then list every supplied requirement's ID, title, and status with citations."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill", workload.SourceApplications);
        Assert.Contains("codebeamer", workload.SourceApplications);
        Assert.Contains("windchill.part.revision", workload.FieldIds);
        Assert.Contains("windchill.part.lifecycle-state", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.requirement-id", workload.FieldIds);
        Assert.Contains("requirement.native-id", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("requirement.status", workload.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPluralPriorityForAttributeLedPartAndRequirementQuestion()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What product view is recorded for the part, and what priorities and categories are recorded for the supplied requirements? Cite each value."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.product-view", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.priority", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.categories", workload.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesPartFieldsWhenAttributesPrecedeExplicitWindchillPart()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What lifecycle state and product view are recorded for the Windchill Part, and what status and priority are recorded for each supplied Codebeamer Requirement? Cite each available value and identify missing fields."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.lifecycle-state", workload.FieldIds);
        Assert.Contains("windchill.part.product-view", workload.FieldIds);
        Assert.Contains("requirement.status", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.priority", workload.FieldIds);
    }

    [Fact]
    public void Interpret_KeepsAttributeLedLatestRevisionAndRequirementVersionFieldsDistinct()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Does the part have a latest-version flag and revision? Also report each supplied requirement's version and stale value, without treating those fields as equivalent."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.latest", workload.FieldIds);
        Assert.Contains("windchill.part.revision", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.version", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.stale", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.version", workload.FieldIds);
    }

    [Fact]
    public void Interpret_RequestsCandidateIdentityFieldsForWindchillPartRelationship()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which Codebeamer requirements relate to Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);
        var expectedFieldIds = new[]
        {
            "windchill.part.identity",
            "codebeamer.requirement.requirement-id",
            "requirement.native-id",
            "requirement.title"
        };

        Assert.Equal(
            expectedFieldIds.Order(StringComparer.Ordinal),
            workload.FieldIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Interpret_PreservesExplicitWindchillFieldsInCodebeamerCandidateQuestion()
    {
        const string question =
            "For Windchill Part number `0000003874`, report the exact part number and revision alongside every supplied Codebeamer Requirement ID and title. Cite every value. Treat the number only as a Windchill selector; state that this does not prove an individual Part-to-Requirement assignment.";

        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.number", workload.FieldIds);
        Assert.Contains("windchill.part.revision", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.requirement-id", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.value", workload.FieldIds);
        Assert.DoesNotContain("windchill.requirement.requirement-id", workload.FieldIds);
    }

    [Fact]
    public void Interpret_KeepsCandidateSummaryFieldsNarrowForWindchillRelationship()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Summarize all Codebeamer Requirement candidates in scope for OR:wt.part.WTPart:1717121, with exact IDs and titles, citations, and the assumed-scope caveat."),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.Contains("requirement.native-id", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("codebeamer.requirement.requirement-id", workload.FieldIds);
        Assert.DoesNotContain("requirement.status", workload.FieldIds);
        Assert.DoesNotContain("codebeamer.requirement.priority", workload.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesCodebeamerProjectAndTrackerValueGroups()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which Codebeamer project and tracker values are present for the supplied candidates? Cite each candidate’s available values."),
            RequestContext());

        Assert.Equal(
            new[]
            {
                "codebeamer.requirement.project-id",
                "codebeamer.requirement.project-name",
                "codebeamer.requirement.tracker-id",
                "codebeamer.requirement.tracker-name"
            }.Order(StringComparer.Ordinal),
            result.WorkloadPlan.FieldIds.Order(StringComparer.Ordinal));
        Assert.Equal(["codebeamer"], result.WorkloadPlan.SourceApplications);
    }

    [Fact]
    public void Interpret_ResolvesGenericRequirementCandidateIdAndTitleRequests()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Does the accepted investigation support reporting both an ID and a title for every supplied candidate? Assess each field per candidate and cite it."),
            RequestContext());

        Assert.Contains("requirement.native-id", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.requirement-id", result.WorkloadPlan.FieldIds);
        Assert.Contains("requirement.title", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ResolvesCodebeamerNativeCandidateIdsToSourceFactFields()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What native IDs are present for every supplied Codebeamer Requirement candidate? Cite each ID; do not compare IDs across systems."),
            RequestContext());

        Assert.Contains("requirement.native-id", result.WorkloadPlan.FieldIds);
        Assert.Contains("codebeamer.requirement.requirement-id", result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_PlansUriIndependentCodebeamerCandidateScopeNarrowly()
    {
        const string question =
            "If Windchill and Codebeamer URI values are missing or conflict, does that change this field-wired candidate scope? Report the candidates and distinguish ordinary URI facts from relationship evidence.";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Equal(
            new[]
            {
                "codebeamer.requirement.requirement-id",
                "requirement.native-id",
                "requirement.title"
            }.Order(StringComparer.Ordinal),
            workload.FieldIds.Order(StringComparer.Ordinal));
        Assert.Equal([QuestionWorkloadCategory.ExactStructuredFact], workload.Categories);
        Assert.True(workload.IsExactStructuredFactOnly);
    }

    [Fact]
    public void Interpret_PlansCompleteCodebeamerCandidateAttributesWithoutBroadEvidence()
    {
        const string question =
            "Give a complete evidence-based account of all supplied Codebeamer Requirement candidates and their available attributes—including project, tracker, category, severity, version, and stale status. Preserve exact values and provenance, and state the assumed-scope limitations.";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);
        var expectedFieldIds = new[]
        {
            "requirement.native-id",
            "requirement.title",
            "requirement.status",
            "requirement.description",
            "codebeamer.requirement.priority",
            "codebeamer.requirement.requirement-id",
            "codebeamer.requirement.version",
            "codebeamer.requirement.project-id",
            "codebeamer.requirement.project-name",
            "codebeamer.requirement.tracker-id",
            "codebeamer.requirement.tracker-name",
            "codebeamer.requirement.catalog-revision",
            "codebeamer.requirement.catalog-status",
            "codebeamer.requirement.categories",
            "codebeamer.requirement.child-names",
            "codebeamer.requirement.severities",
            "codebeamer.requirement.source-execution-id",
            "codebeamer.requirement.stale"
        };

        Assert.Equal(
            expectedFieldIds.Order(StringComparer.Ordinal),
            workload.FieldIds.Order(StringComparer.Ordinal));
        Assert.Equal([QuestionWorkloadCategory.ExactStructuredFact], workload.Categories);
        Assert.True(workload.IsExactStructuredFactOnly);
    }

    [Theory]
    [InlineData("Which exact URI evidence connects Windchill Part OR:wt.part.WTPart:1717121 to Codebeamer?")]
    [InlineData("A Codebeamer Requirement references the Windchill URI through OSLC trace links and external references.")]
    [InlineData("Compare the exact-URI Requirement links for Windchill Parts OR:wt.part.WTPart:1717121 and 0000003874.")]
    [InlineData("Summarize the verified Windchill-to-Codebeamer Requirement link for Part OR:wt.part.WTPart:1717121.")]
    [InlineData("Give a complete account of all Codebeamer Requirements linked to the two Windchill Parts.")]
    [InlineData("Summarize all Codebeamer Requirement candidates in scope for OR:wt.part.WTPart:1717121, with exact IDs and titles, citations, and the assumed-scope caveat.")]
    public void Interpret_PlansWindchillCodebeamerRelationshipAcrossQuestionPhrasings(string question)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("windchill", workload.SourceApplications);
        Assert.Contains("codebeamer", workload.SourceApplications);
        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.Contains("requirement.native-id", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
    }

    [Fact]
    public void Interpret_AddsOnlyRequestedCodebeamerStatusForWindchillRelationship()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the status of the requirements linked to Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains("requirement.native-id", workload.FieldIds);
        Assert.Contains("requirement.status", workload.FieldIds);
        Assert.Contains("requirement.title", workload.FieldIds);
        Assert.Contains("windchill.part.identity", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.native-id", workload.FieldIds);
        Assert.DoesNotContain("windchill.part.number", workload.FieldIds);
        Assert.DoesNotContain("requirement.description", workload.FieldIds);
        Assert.DoesNotContain("codebeamer.requirement.priority", workload.FieldIds);
        Assert.Contains("windchill", workload.SourceApplications);
        Assert.Contains("codebeamer", workload.SourceApplications);
    }

    [Fact]
    public void Interpret_ResolvesAvailableSapInventoryAsUnrestrictedStock()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the available SAP inventory for Windchill Part 0000003874?"),
            RequestContext());

        Assert.Equal(["sap.stock.unrestricted"], result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_ExpandsStockByPlantToStockFactsAndDimensions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Show the stock by plant for SAP Material MAT7893."),
            RequestContext());

        Assert.Contains("sap.stock.plant", result.WorkloadPlan.FieldIds);
        Assert.Contains("sap.stock.blocked", result.WorkloadPlan.FieldIds);
        Assert.Contains("sap.stock.unrestricted", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.unit", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.currency", result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain("sap.stock.record-kind", result.WorkloadPlan.FieldIds);
    }

    [Theory]
    [InlineData("What is the latest version in Windchill?", "windchill.part.latest")]
    [InlineData("What is the latest change task in Windchill?", "windchill.change-task.latest")]
    public void Interpret_ResolvesSpecificLatestAliasesWithoutMatchingRawSourceFieldNames(
        string question,
        string fieldId)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal([fieldId], result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Plan_DoesNotRequestFactsForGenericLatestMentionWithoutARequestedField()
    {
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Did the latest canonical grouping change make the runtime resolve the Windchill Part, locate the existing envelope, select MAT7893, and use that Material to retrieve 0 EA blocked stock at plant 1001?"),
            RequestContext());
        var scope = new ScopePlanner().Plan(
            interpretation,
            null,
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Empty(interpretation.RequestedFactFieldIds);
        Assert.Empty(interpretation.WorkloadPlan.FieldIds);
        Assert.Null(scope.FactEvidencePlan);
    }

    [Fact]
    public void Plan_DoesNotRequestFactsForGenericWhatPipelineQuestion()
    {
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What happened to the latest Windchill Part pipeline?"),
            RequestContext());
        var scope = new ScopePlanner().Plan(
            interpretation,
            null,
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Empty(interpretation.RequestedFactFieldIds);
        Assert.Empty(interpretation.WorkloadPlan.FieldIds);
        Assert.Null(scope.FactEvidencePlan);
    }

    [Fact]
    public void Interpret_ClassifiesSubjectQuestionWithoutARegisteredField()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is the display name for Windchill Part 0000003874?"),
            RequestContext());

        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Contains(
            QuestionWorkloadCategory.NoRequestedFact,
            result.WorkloadPlan.Categories);
    }

    [Fact]
    public void Interpret_PlansRelationshipOnlyQuestionWithoutBroadEvidenceCategories()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "How is Windchill Part OR:wt.part.WTPart:1717121 connected to SAP Material?"),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
    }

    [Theory]
    [InlineData(
        "What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?",
        false)]
    [InlineData(
        "For Windchill Part OR:wt.part.WTPart:1717121, what SAP Material is connected to it, and for each plant what is the exact blocked stock value and unit?",
        true)]
    public void Plan_KeepsExactWindchillSapQuestionsOnTheNarrowFactPath(
        string question,
        bool includesStockFacts)
    {
        var interpretation = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var plan = new ScopePlanner().Plan(
            interpretation,
            new ResolvedEntity("windchill", "Part", "canonical-part-1", "Part"),
            new AuthorizationScope(
                "tenant-1",
                "subject-1",
                "policy-1",
                "decision-1",
                new HashSet<string> { "investigation:read-impact-evidence" },
                DateTimeOffset.UtcNow.AddMinutes(1)),
            RequestContext());

        Assert.Equal("OR:wt.part.WTPart:1717121", interpretation.CandidateEntityId);
        Assert.Equal("windchill", interpretation.CandidateApplication);
        Assert.Equal("Part", interpretation.CandidateEntityType);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            interpretation.WorkloadPlan.Categories);
        Assert.True(plan.FactEvidencePlan?.Requested);
        Assert.Equal(["canonical-part-1"], plan.FactEvidencePlan?.LinkedEntityIds);
        Assert.Equal(
            ["OR:wt.part.WTPart:1717121"],
            plan.FactEvidencePlan?.ExactIdentifiers);

        if (includesStockFacts)
        {
            Assert.Contains(
                QuestionWorkloadCategory.ExactStructuredFact,
                interpretation.WorkloadPlan.Categories);
            Assert.Equal(
                ["sap.stock.blocked", "sap.stock.plant", "sap.stock.value", "sap.stock.unit"],
                interpretation.WorkloadPlan.FieldIds);
            Assert.Contains("sap.stock.blocked", plan.FactEvidencePlan!.FieldIds);
            Assert.Contains("sap.stock.plant", plan.FactEvidencePlan.FieldIds);
            Assert.Contains("sap.stock.value", plan.FactEvidencePlan.FieldIds);
            Assert.Contains("sap.stock.unit", plan.FactEvidencePlan.FieldIds);
        }
        else
        {
            Assert.Contains(
                QuestionWorkloadCategory.RelationshipExplanation,
                interpretation.WorkloadPlan.Categories);
            Assert.Empty(plan.FactEvidencePlan!.FieldIds);
        }
    }

    [Fact]
    public void Interpret_PreservesSameApplicationCandidatesForAmbiguousAlias()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What brand code is recorded for the product under investigation?"),
            RequestContext());

        Assert.Equal(2, result.WorkloadPlan.FieldIds.Count);
        Assert.Contains("configit.product-model.code", result.WorkloadPlan.FieldIds);
        Assert.Contains("configit.work-item.brand-code", result.WorkloadPlan.FieldIds);
        Assert.Equal(["configit"], result.WorkloadPlan.SourceApplications);
        Assert.Contains(
            QuestionWorkloadCategory.ExactStructuredFact,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    [Fact]
    public void Interpret_PlansSourcePassagesWithTheRequestedConcept()
    {
        const string question = "What does the source evidence say about dimensional requirements?";
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains(QuestionWorkloadCategory.SourcePassage, result.WorkloadPlan.Categories);
        Assert.Equal(["dimensional requirements"], result.WorkloadPlan.Concepts);
        Assert.Empty(result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_PlansSubjectImpactForImpactedQuestions()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "What is impacted if this requirement changes?"),
            RequestContext());

        Assert.Contains(QuestionWorkloadCategory.SubjectImpact, result.WorkloadPlan.Categories);
    }

    [Fact]
    public void Interpret_PlansExhaustiveInvestigationSummaries()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Summarize everything in this investigation."),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.WorkloadPlan.FieldIds);
    }

    [Fact]
    public void Interpret_PlansAllSapFactsAsAnExhaustiveRequest()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Provide all SAP facts associated with Windchill Part OR:wt.part.WTPart:1717121?"),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.ExhaustiveInvestigation,
            result.WorkloadPlan.Categories);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.Equal("OR:wt.part.WTPart:1717121", result.CandidateEntityId);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("?")]
    public void Interpret_ExcludesTrailingSentencePunctuationFromWindchillPartId(string punctuation)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                $"Provide all SAP facts for Windchill Part OR:wt.part.WTPart:1717121{punctuation}"),
            RequestContext());

        Assert.Equal("OR:wt.part.WTPart:1717121", result.CandidateEntityId);
        Assert.Equal("windchill", result.CandidateApplication);
        Assert.Equal("Part", result.CandidateEntityType);
    }

    [Fact]
    public void Interpret_PlansRelationshipSelectionQuestionsAsRelationshipExplanations()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Why was SAP Material MAT7893 selected for Windchill Part OR:wt.part.WTPart:1717121? Show the resolution method."),
            RequestContext());

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            result.WorkloadPlan.Categories);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("How are Configit work items and SAP materials related?", "configit", "sap", "windchill.part.identity,configit.work-item.native-id,sap.material.material-number")]
    [InlineData("How are SAP materials and Configit work items related?", "sap", "configit", "windchill.part.identity,sap.material.material-number,configit.work-item.native-id")]
    [InlineData("How are Configit work items and Codebeamer requirements connected?", "configit", "codebeamer", "windchill.part.identity,configit.work-item.native-id,codebeamer.requirement.requirement-id,requirement.native-id")]
    [InlineData("How are Codebeamer requirements and Configit work items connected?", "codebeamer", "configit", "windchill.part.identity,requirement.native-id,codebeamer.requirement.requirement-id,configit.work-item.native-id")]
    [InlineData("How are SAP materials and Codebeamer requirements linked?", "sap", "codebeamer", "windchill.part.identity,sap.material.material-number,codebeamer.requirement.requirement-id,requirement.native-id")]
    [InlineData("How are Codebeamer requirements and SAP materials linked?", "codebeamer", "sap", "windchill.part.identity,codebeamer.requirement.requirement-id,requirement.native-id,sap.material.material-number")]
    [InlineData("For Configit Work Item 305 and SAP Material M-200, how are they connected?", "configit", "sap", "windchill.part.identity,configit.work-item.native-id,sap.material.material-number")]
    [InlineData("For SAP Material M-200 and Configit Work Item 305, what relationship connects them?", "sap", "configit", "windchill.part.identity,sap.material.material-number,configit.work-item.native-id")]
    [InlineData("For Configit Work Item 305 and Codebeamer Requirement 1190, how are they related?", "configit", "codebeamer", "windchill.part.identity,configit.work-item.native-id,codebeamer.requirement.requirement-id,requirement.native-id")]
    [InlineData("For Codebeamer Requirement 1190 and Configit Work Item 305, what link exists between them?", "codebeamer", "configit", "windchill.part.identity,requirement.native-id,codebeamer.requirement.requirement-id,configit.work-item.native-id")]
    [InlineData("For SAP Material M-200 and Codebeamer Requirement 1190, how are they linked?", "sap", "codebeamer", "windchill.part.identity,sap.material.material-number,codebeamer.requirement.requirement-id,requirement.native-id")]
    [InlineData("For Codebeamer Requirement 1190 and SAP Material M-200, what relationship connects them?", "codebeamer", "sap", "windchill.part.identity,codebeamer.requirement.requirement-id,requirement.native-id,sap.material.material-number")]
    public void Plan_PlansSupportedCrossApplicationRelationshipPairs(
        string question,
        string firstApplication,
        string secondApplication,
        string expectedFieldIdsCsv)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExactStructuredFact,
            workload.Categories);
        Assert.True(workload.RequiresRelationshipTraversal);
        Assert.Contains("windchill", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(firstApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(secondApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        foreach (var fieldId in expectedFieldIdsCsv.Split(','))
        {
            Assert.Contains(fieldId, workload.FieldIds);
        }
    }

    [Theory]
    [InlineData("SAP and Configit are both used in this investigation.")]
    [InlineData("How are SAP materials and Teamcenter objects connected?")]
    [InlineData("How are Configit work items and SAP materials related, and what is the SAP unrestricted stock?")]
    public void Plan_DoesNotBroadenUnsupportedCoMentionOrMixedFactRequests(string question)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.DoesNotContain(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.False(workload.RequiresRelationshipTraversal);

        if (question.Contains("unrestricted stock", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Contains(
                QuestionWorkloadCategory.ExactStructuredFact,
                workload.Categories);
            Assert.Contains("sap.stock.unrestricted", workload.FieldIds);
        }
    }

    [Theory]
    [InlineData("Compare SAP materials and Configit work items.")]
    [InlineData("What cause relates SAP materials to Configit work items?")]
    [InlineData("Prove that SAP materials and Configit work items are connected.")]
    [InlineData("Do SAP materials share identifiers with Configit work items?")]
    public void Plan_DoesNotBroadenNonRelationshipCompareCauseProveOrShareWording(string question)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.DoesNotContain(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.False(workload.RequiresRelationshipTraversal);
    }

    [Theory]
    [InlineData("How is the SAP material related to the Configit work item through Windchill?", "sap", "configit")]
    [InlineData("How are Configit work items and Codebeamer requirements connected through the Windchill bridge?", "configit", "codebeamer")]
    [InlineData("How are SAP materials and Codebeamer requirements linked through the Windchill bridge?", "sap", "codebeamer")]
    [InlineData("What is the relationship between SAP materials and Codebeamer requirements through the Windchill bridge?", "sap", "codebeamer")]
    public void Plan_AllowsExplicitWindchillBridgeForSupportedEndpointPair(
        string question,
        string firstApplication,
        string secondApplication)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());
        var workload = Assert.IsType<QuestionWorkloadPlan>(result.WorkloadPlan);

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.True(workload.RequiresRelationshipTraversal);
        Assert.Contains("windchill", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(firstApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(secondApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("sap", "configit", "sap.material.material-number", "configit.work-item.native-id")]
    [InlineData("configit", "codebeamer", "configit.work-item.native-id", "codebeamer.requirement.requirement-id")]
    [InlineData("sap", "codebeamer", "sap.material.material-number", "codebeamer.requirement.requirement-id")]
    public void Plan_UsesEndpointApplicationsFromRequestedSourceApplications(
        string firstApplication,
        string secondApplication,
        string firstFieldId,
        string secondFieldId)
    {
        const string question = "How are they linked through the common bridge?";
        var requestedApplications = new[] { firstApplication, secondApplication };
        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(
            question,
            requestedApplications);
        var interpretation = new QuestionInterpretation(
            ImpactQuestionType.InvestigationQuestion,
            question,
            null,
            null,
            null,
            Array.Empty<string>())
        {
            RequestedFactFieldIds = fieldIds,
            RequestedSourceApplications = requestedApplications
        };
        var workload = QuestionWorkloadPlanner.Plan(
            question,
            interpretation,
            FactFieldNeedResolver.Registry);

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.True(workload.RequiresRelationshipTraversal);
        Assert.Contains("windchill", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(firstApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(secondApplication, workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(firstFieldId, workload.FieldIds);
        Assert.Contains(secondFieldId, workload.FieldIds);
    }

    [Fact]
    public void Plan_DoesNotBroadenRequestedEndpointPairWithUnsupportedTeamcenter()
    {
        const string question = "How are they linked through the common bridge?";
        var requestedApplications = new[] { "sap", "configit", "teamcenter" };
        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(
            question,
            requestedApplications);
        var interpretation = new QuestionInterpretation(
            ImpactQuestionType.InvestigationQuestion,
            question,
            null,
            null,
            null,
            Array.Empty<string>())
        {
            RequestedFactFieldIds = fieldIds,
            RequestedSourceApplications = requestedApplications
        };
        var workload = QuestionWorkloadPlanner.Plan(
            question,
            interpretation,
            FactFieldNeedResolver.Registry);

        Assert.DoesNotContain(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.False(workload.RequiresRelationshipTraversal);
    }

    [Fact]
    public void Plan_AllowsWindchillAsOnlyAdditionalRequestedApplication()
    {
        const string question = "How are they linked through the common bridge?";
        var requestedApplications = new[] { "sap", "configit", "windchill" };
        var fieldIds = FactFieldNeedResolver.ResolveFieldIds(
            question,
            requestedApplications);
        var interpretation = new QuestionInterpretation(
            ImpactQuestionType.InvestigationQuestion,
            question,
            null,
            null,
            null,
            Array.Empty<string>())
        {
            RequestedFactFieldIds = fieldIds,
            RequestedSourceApplications = requestedApplications
        };
        var workload = QuestionWorkloadPlanner.Plan(
            question,
            interpretation,
            FactFieldNeedResolver.Registry);

        Assert.Contains(
            QuestionWorkloadCategory.RelationshipExplanation,
            workload.Categories);
        Assert.True(workload.RequiresRelationshipTraversal);
        Assert.Contains("windchill", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("sap", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("configit", workload.SourceApplications, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Interpret_ExtractsExplicitTopicForCrossApplicationRepresentationQuestion()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "How is Steering represented across SAP, Configit, Windchill, and Codebeamer?"),
            RequestContext());

        Assert.Equal(["Steering"], result.WorkloadPlan.Concepts);
        Assert.True(result.WorkloadPlan.IsExplicitCrossApplicationTopic);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.NoRequestedFact,
            result.WorkloadPlan.Categories);
        Assert.Contains("sap", result.WorkloadPlan.SourceApplications);
        Assert.Contains("configit", result.WorkloadPlan.SourceApplications);
        Assert.Contains("windchill", result.WorkloadPlan.SourceApplications);
        Assert.Contains("codebeamer", result.WorkloadPlan.SourceApplications);
    }

    [Fact]
    public void Interpret_DoesNotExtractTopicForExhaustiveInvestigationSummary()
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Summarize everything captured in this Steering investigation."),
            RequestContext());

        Assert.False(result.WorkloadPlan.IsExplicitCrossApplicationTopic);
        Assert.Empty(result.WorkloadPlan.Concepts);
    }

    [Theory]
    [InlineData(
        "What is the unrestricted SAP stock for this material?",
        QuestionWorkloadCategory.ExactStructuredFact,
        "sap.stock.unrestricted")]
    [InlineData(
        "What does the source evidence say about dimensional requirements?",
        QuestionWorkloadCategory.SourcePassage,
        "")]
    [InlineData(
        "What is impacted if this requirement changes?",
        QuestionWorkloadCategory.SubjectImpact,
        "")]
    [InlineData(
        "Summarize everything in this investigation.",
        QuestionWorkloadCategory.ExhaustiveInvestigation,
        "")]
    public void Interpret_MapsSteeringReplayQuestionsToExpectedWorkloads(
        string question,
        QuestionWorkloadCategory category,
        string expectedFieldId)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Contains(category, result.WorkloadPlan.Categories);
        Assert.Equal(
            string.IsNullOrEmpty(expectedFieldId)
                ? Array.Empty<string>()
                : new[] { expectedFieldId },
            result.WorkloadPlan.FieldIds);
        Assert.False(result.WorkloadPlan.ExplicitOnePerApplication);
    }

    [Fact]
    public void Interpret_PlansApplicationInventoryAndFollowUpCategories()
    {
        var inventory = _interpreter.Interpret(
            new ImpactAnswerRequest(
                "investigation-1",
                "Which applications participated in this investigation?"),
            RequestContext());
        var followUp = QuestionWorkloadPlanner.Plan(
            "Why does that happen?",
            new ConversationTurnInterpretation(
                ConversationTurnType.FollowUpExplanation,
                [],
                ["REQ-123"],
                new ConversationFilterDelta(null, null, null, null, null),
                ConversationOutputDimension.Explanation,
                false,
                [],
                false),
            FactualFieldRegistry.Load());

        Assert.Contains(
            QuestionWorkloadCategory.ApplicationInventory,
            inventory.WorkloadPlan.Categories);
        Assert.Contains(
            QuestionWorkloadCategory.FollowUpOrClarification,
            followUp.Categories);
    }

    [Fact]
    public async Task ConversationTurnInterpreter_PreservesTheOriginalQuestionForRetrieval()
    {
        const string question = "Why does that happen?";
        var interpreted = await new ConversationTurnInterpreter().InterpretAsync(
            new ConversationTurnInput(
                question,
                "investigation-1",
                "conversation-1",
                "turn-1",
                null,
                null),
            RequestContext(),
            CancellationToken.None);

        Assert.Equal(question, interpreted.OriginalQuestion);
        Assert.Contains(
            QuestionWorkloadCategory.FollowUpOrClarification,
            interpreted.WorkloadPlan?.Categories ?? []);
    }

    [Theory]
    [InlineData("Give one concrete fact per application for SAP and Windchill.", true)]
    [InlineData("Give one concrete fact and citation for each: Windchill, Configit, Codebeamer, and SAP.", true)]
    [InlineData("Give 1 fact per application for SAP and Windchill.", true)]
    [InlineData("Give one fact per application.", false)]
    public void Interpret_EnablesOnePerApplicationOnlyForExplicitApplicationSets(
        string question,
        bool expected)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Equal(expected, result.WorkloadPlan.ExplicitOnePerApplication);
    }

    [Theory]
    [InlineData("What is an unregistered source attribute?")]
    [InlineData("What is the status?")]
    public void Interpret_BroadensUnresolvedFieldNeedsWithoutClarifying(string question)
    {
        var result = _interpreter.Interpret(
            new ImpactAnswerRequest("investigation-1", question),
            RequestContext());

        Assert.Empty(result.WorkloadPlan.FieldIds);
        Assert.DoesNotContain(
            QuestionWorkloadCategory.ExactStructuredFact,
            result.WorkloadPlan.Categories);
        Assert.Empty(result.ClarificationReasons);
    }

    private static RuntimeRequestContext RequestContext() =>
        new("request-1", "4bf92f3577b34da6a3ce929d0e0e4736", null, null);
}
