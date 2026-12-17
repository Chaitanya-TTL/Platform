import { afterEach, describe, expect, it, vi } from "vitest";

vi.mock("server-only", () => ({}));

import {
  mapEngineeringImpactRuntimeCall,
  mapEngineeringImpactRuntimeOutcome,
  readEngineeringImpactRuntimeRoutingConfiguration,
  routeEngineeringImpactAnswer,
  type EngineeringImpactRuntimeRoutingConfiguration,
} from "../engineering-impact-runtime-routing";

const readyConfiguration: EngineeringImpactRuntimeRoutingConfiguration = {
  enabled: true,
  runtimeEndpointAvailable: true,
  runtimeCredentialProviderAvailable: true,
};

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("engineering impact runtime routing", () => {
  it("defaults the server-side feature flag to disabled", () => {
    vi.stubEnv("LATTICE_AI_RUNTIME_ENGINEERING_IMPACT_ANSWERS_ENABLED", "");

    expect(readEngineeringImpactRuntimeRoutingConfiguration()).toMatchObject({
      enabled: false,
      runtimeEndpointAvailable: false,
      runtimeCredentialProviderAvailable: false,
    });
  });

  it("enables runtime routing by default in development", () => {
    vi.stubEnv("NODE_ENV", "development");
    vi.stubEnv("LATTICE_AI_RUNTIME_ENGINEERING_IMPACT_ANSWERS_ENABLED", "");

    const configuration = readEngineeringImpactRuntimeRoutingConfiguration({
      endpointConfigured: true,
      credentialProviderConfigured: true,
    });

    expect(configuration.enabled).toBe(true);
    expect(routeEngineeringImpactAnswer(
      { question: "Summarize this investigation.", investigationId: "INV-123" },
      configuration,
    )).toEqual({ route: "runtime" });
  });

  it("keeps a supported explicit impact question on the existing path when disabled", () => {
    const route = routeEngineeringImpactAnswer(
      { question: "What is impacted if Requirement R-123 changes?", investigationId: "INV-123" },
      { ...readyConfiguration, enabled: false },
    );

    expect(route).toEqual({ route: "legacy" });
  });

  it.each([
    "Tell me about R-123.",
    "Summarize this investigation.",
    "What applications are connected?",
    "What is the Configit work-item status?",
    "What is the Configit rule expression?",
    "What evidence exists across systems?",
  ])("routes investigation questions through the runtime: %s", (question) => {
    expect(routeEngineeringImpactAnswer(
      { question, investigationId: "INV-123" },
      readyConfiguration,
    )).toEqual({ route: "runtime" });
  });

  it.each([
    "What is impacted?",
    "What is impacted if R-123 or R-456 changes?",
    "Why is it impacted?",
  ])("routes impact intent to runtime so it can resolve or clarify without legacy fallback: %s", (question) => {
    expect(routeEngineeringImpactAnswer(
      { question, investigationId: "INV-123" },
      readyConfiguration,
    )).toEqual({ route: "runtime" });
  });

  it("does not route without an active investigation", () => {
    expect(routeEngineeringImpactAnswer(
      { question: "What is impacted if R-123 changes?", investigationId: null },
      readyConfiguration,
    )).toEqual({ route: "legacy" });
  });

  it("blocks enabled routing when the endpoint or server credential provider is unavailable", () => {
    expect(routeEngineeringImpactAnswer(
      { question: "What is impacted if R-123 changes?", investigationId: "INV-123" },
      { ...readyConfiguration, runtimeEndpointAvailable: false },
    )).toEqual({
      route: "blocked",
      failureCode: "ai-runtime-rollout-blocked",
      message: "Engineering impact answers are temporarily unavailable while the runtime connection is being configured.",
    });

    expect(routeEngineeringImpactAnswer(
      { question: "What is impacted if R-123 changes?", investigationId: "INV-123" },
      { ...readyConfiguration, runtimeCredentialProviderAvailable: false },
    )).toMatchObject({ route: "blocked", failureCode: "ai-runtime-rollout-blocked" });
  });

  it("selects the runtime when impact intent and server readiness gates pass", () => {
    expect(routeEngineeringImpactAnswer(
      { question: "Show the downstream engineering impact of R-123.", investigationId: "INV-123" },
      readyConfiguration,
    )).toEqual({ route: "runtime" });
  });

  it("maps_answer_to_one_assistant_message_with_supported_citations", () => {
    const citation = {
      citationId: "cite:source:sap%3AMAT-200",
      kind: "source" as const,
      label: "SAP MAT-200",
      source: "SAP",
      nativeId: "MAT-200",
    };

    const presentation = mapEngineeringImpactRuntimeOutcome({
      disposition: "Answer",
      summary: "Requirement R-123 is linked to an operational material.",
      impacts: [{
        explanation: "The linked material is SAP MAT-200.",
        sourceIds: [citation.citationId, "missing-source"],
      }],
      citations: [
        citation,
        {
          citationId: "cite:source:unreferenced",
          kind: "source",
          label: "Unreferenced source",
        },
        {
          citationId: "uninspectable-source-id",
          kind: "source",
          label: "Uninspectable source",
        },
      ],
    });

    expect(presentation.status).toBe("answer");
    expect(presentation.assistantMessage).toEqual({
      role: "assistant",
      content: [
        "Requirement R-123 is linked to an operational material.",
        "The linked material is SAP MAT-200. (cite:source:sap%3AMAT-200)",
      ].join("\n\n"),
    });
    expect(presentation.citations).toEqual([citation]);
  });

  it("maps_clarification_and_abstention_to_visible_non_answers", () => {
    const clarification = mapEngineeringImpactRuntimeOutcome({
      disposition: "Clarify",
      issues: [{ message: "Select one explicit requirement identifier." }],
    });
    const abstention = mapEngineeringImpactRuntimeOutcome({
      disposition: "Abstain",
      issues: [{ message: "The available evidence does not support an impact answer." }],
    });

    expect(clarification).toMatchObject({
      status: "clarification",
      assistantMessage: {
        role: "assistant",
        content: "Select one explicit requirement identifier.",
      },
      citations: [],
    });
    expect(abstention).toMatchObject({
      status: "abstention",
      assistantMessage: {
        role: "assistant",
        content: "The available evidence does not support an impact answer.",
      },
      citations: [],
    });
  });

  it("maps_denial_and_failure_without_legacy_fallback", () => {
    const denied = mapEngineeringImpactRuntimeOutcome({ disposition: "Deny" });
    const unavailable = mapEngineeringImpactRuntimeOutcome({ disposition: "Failed" });

    expect(denied).toMatchObject({
      status: "denied",
      assistantMessage: {
        role: "assistant",
        content: "You are not authorized to access this investigation.",
      },
      citations: [],
    });
    expect(unavailable).toMatchObject({
      status: "unavailable",
      assistantMessage: {
        role: "assistant",
        content: "Engineering impact answers are temporarily unavailable.",
      },
      citations: [],
    });
    expect("legacyAnswer" in denied).toBe(false);
    expect("legacyAnswer" in unavailable).toBe(false);
  });

  it("omits_uninspectable_source_references", () => {
    const presentation = mapEngineeringImpactRuntimeOutcome({
      disposition: "Answer",
      summary: "A supported answer.",
      impacts: [{
        explanation: "The linked item is affected.",
        sourceIds: ["raw-source-id", "cite:source:known"],
      }],
      citations: [
        {
          citationId: "raw-source-id",
          kind: "source",
          label: "Raw source",
        },
        {
          citationId: "cite:source:unreferenced",
          kind: "source",
          label: "Unreferenced source",
        },
      ],
    });

    expect(presentation.citations).toEqual([]);
    expect(presentation.assistantMessage.content).not.toContain("(cite:");
  });

  it("keeps malformed empty outcomes visible without turning them into answers", () => {
    expect(mapEngineeringImpactRuntimeOutcome({
      disposition: "Answer",
      summary: null,
      impacts: [],
      citations: [],
    })).toMatchObject({
      status: "unavailable",
      assistantMessage: {
        role: "assistant",
        content: "The runtime did not provide a usable impact summary.",
      },
      citations: [],
    });

    expect(mapEngineeringImpactRuntimeOutcome({
      disposition: "Clarify",
      issues: [],
    }).assistantMessage.content).toBe("Please identify the requirement or item you want to assess.");
  });

  it("shows a runtime retrieval failure message without converting it into an investigation answer", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1" },
        disposition: "Failed",
        summary: null,
        impacts: [],
        facts: [],
        applicationContexts: [],
        sourceEvidence: [],
        sources: [],
        issues: [{
          code: "source-evidence-unavailable",
          message: "Source evidence retrieval is unavailable.",
        }],
      },
    }, 7);

    expect(answer).toMatchObject({
      answer: "Source evidence retrieval is unavailable.",
      claims: [],
      runtime: {
        disposition: "Failed",
        issues: [{ code: "source-evidence-unavailable" }],
      },
    });
  });

  it("reports a runtime request timeout accurately instead of implying configuration is pending", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "unavailable",
      code: "runtime-request-timeout",
    }, 7);

    expect(answer).toMatchObject({
      answer: "The engineering impact runtime request timed out before it returned an answer.",
      runtime: {
        disposition: "Unavailable",
        diagnosticCode: "runtime-request-timeout",
      },
    });
  });

  it("maps detailed runtime impacts and source links into the existing Copilot answer contract", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1", conversationId: "thread-1", turnId: "turn-1" },
        disposition: "Answer",
        summary: "Requirement R-123 has a direct material impact and an indirect cross-system path.",
        impacts: [{
          claimId: "impact-1",
          explanation: "Direct impact: the linked material is SAP MAT-200.",
          evidenceIds: ["evidence-1"],
          sourceIds: ["citation-1", "provenance-1"],
        }, {
          claimId: "impact-2",
          explanation: "Indirect impact: the downstream Windchill record may require review through the cross-system relationship.",
          evidenceIds: ["evidence-2"],
          sourceIds: ["citation-2"],
        }],
        sources: [{
          evidenceId: "evidence-1",
          sourceType: "record",
          sourceSystem: "SAP",
          recordId: "MAT-200",
          provenanceId: "provenance-1",
          authority: "PLM Brain",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "citation-1",
          deepLink: "https://plm.example/records/MAT-200",
        }, {
          evidenceId: "evidence-2",
          sourceType: "record",
          sourceSystem: "Windchill",
          recordId: "WT-9001",
          provenanceId: "provenance-2",
          authority: "PLM Brain",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "citation-2",
          deepLink: "https://plm.example/records/WT-9001",
        }],
        issues: [{
          code: "partial-evidence",
          message: "Indirect paths are not available in the current evidence package.",
          claimId: "impact-1",
        }],
        contextPackageId: "context-1",
        semanticSupportStatus: "partial",
      },
    }, 7);

    expect(answer).toMatchObject({
      snapshotRevision: 7,
      runtime: {
        disposition: "Answer",
        contextPackageId: "context-1",
        semanticSupportStatus: "partial",
        issues: [{ code: "partial-evidence", claimId: "impact-1" }],
      },
      uncertainties: ["Indirect paths are not available in the current evidence package."],
      claims: [{
        text: "Direct impact: the linked material is SAP MAT-200.",
        kind: "fact",
        citationIds: ["cite:source:citation-1"],
      }, {
        text: "Indirect impact: the downstream Windchill record may require review through the cross-system relationship.",
        kind: "fact",
        citationIds: ["cite:source:citation-2"],
      }],
    });
    expect(answer.citations).toEqual(expect.arrayContaining([
      expect.objectContaining({
        citationId: "cite:source:citation-1",
        label: "SAP MAT-200",
        deepLink: "https://plm.example/records/MAT-200",
      }),
      expect.objectContaining({
        citationId: "cite:source:citation-2",
        label: "Windchill WT-9001",
        deepLink: "https://plm.example/records/WT-9001",
      }),
    ]));
    expect(answer.answer).toContain("(cite:source:citation-1)");
    expect(answer.answer).toContain("(cite:source:citation-2)");
    expect(answer.answer).toContain("Indirect paths are not available in the current evidence package.");
  });

  it("renders partial coverage, supported chains with citations, and unresolved relationship gaps", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1" },
        disposition: "Answer",
        completeness: "partial",
        issueCodes: ["application-summary-unavailable"],
        summary: "A useful partial answer.",
        impacts: [{
          claimId: "impact-1",
          explanation: "The linked material may require engineering review.",
          evidenceIds: ["impact-evidence"],
          sourceIds: ["impact-citation"],
        }],
        facts: [{
          factId: "blocked-stock-fact",
          exactValue: 0,
          exactValueJson: "0",
          evidenceIds: ["stock-evidence"],
          sourceIds: ["stock-citation"],
          displayMetadata: {
            displayLabel: "Blocked stock",
            sourceApplication: "SAP",
            sourceFieldName: "blockedStock",
            sourceNativeId: "MAT-200",
            unit: "EA",
            currency: null,
            precision: 0,
          },
        }],
        applicationContexts: [{
          candidateId: "windchill-participation",
          evidenceIds: ["participation-evidence"],
          sourceIds: ["participation-citation"],
        }],
        applicationSummaries: [{
          applicationKey: "Configit",
          status: "unavailable",
          summary: null,
          evidenceIds: [],
          sourceIds: [],
          omittedCandidateCount: 0,
        }, {
          applicationKey: "SAP",
          status: "no-evidence-returned",
          summary: null,
          evidenceIds: [],
          sourceIds: [],
          omittedCandidateCount: 1,
        }, {
          applicationKey: "Windchill",
          status: "summarized",
          summary: "Part WT-100 is connected to SAP material MAT-200.",
          evidenceIds: ["edge-evidence"],
          sourceIds: ["citation-1"],
          omittedCandidateCount: 0,
        }],
        impactChains: [{
          status: "supported",
          edges: [{
            sourceApplication: "Windchill",
            sourceRecordId: "WT-100",
            targetApplication: "SAP",
            targetRecordId: "MAT-200",
            relationshipType: "material-association",
            basis: "Selected relationship envelope",
            status: "accepted",
            evidenceIds: ["edge-evidence"],
            sourceIds: ["citation-1"],
          }],
        }],
        unresolvedRelationshipGaps: [{
          sourceApplication: "Windchill",
          targetApplication: "Configit",
          status: "unresolved",
          reasonCode: "relationship-not-established",
        }],
        sources: [{
          evidenceId: "edge-evidence",
          sourceType: "record",
          sourceSystem: "SAP",
          recordId: "MAT-200",
          provenanceId: "edge-provenance",
          authority: "PLM Brain",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "citation-1",
        }, {
          evidenceId: "impact-evidence",
          sourceType: "record",
          sourceSystem: "Windchill",
          recordId: "WT-100",
          provenanceId: "impact-provenance",
          authority: "PLM Brain",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "impact-citation",
        }, {
          evidenceId: "stock-evidence",
          sourceType: "record",
          sourceSystem: "SAP",
          recordId: "MAT-200",
          provenanceId: "stock-provenance",
          authority: "PLM Brain",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "stock-citation",
        }, {
          evidenceId: "participation-evidence",
          sourceType: "record",
          sourceSystem: "Windchill",
          recordId: "WT-100",
          provenanceId: "participation-provenance",
          authority: "PLM Brain",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "participation-citation",
        }],
        issues: [],
      },
    }, 7);

    expect(answer.answer).toContain("Partial answer:");
    expect(answer.answer).toContain("Completeness: partial.");
    expect(answer.answer).toContain("Potential engineering implications:");
    expect(answer.answer).toContain("Source facts:\nBlocked stock: 0 EA (SAP MAT-200)");
    expect(answer.answer).toContain("Application participation:");
    expect(answer.answer).toContain("Coverage issue codes: application-summary-unavailable");
    expect(answer.answer).toContain("Configit: Summary unavailable");
    expect(answer.answer).toContain(
      "No evidence was returned; this does not establish that there are no impacts.",
    );
    expect(answer.answer).toContain("1 candidate was omitted to meet the prompt budget.");
    expect(answer.answer).toContain("Windchill WT-100 -> SAP MAT-200 via material-association.");
    expect(answer.answer).toContain("Basis: Selected relationship envelope. Status: accepted.");
    expect(answer.answer).toContain("(cite:source:citation-1)");
    expect(answer.answer).toContain("relationship not established (unresolved)");
    expect(answer.citations).toContainEqual(expect.objectContaining({
      citationId: "cite:source:citation-1",
      label: "SAP MAT-200",
    }));
    expect(answer.runtime).toMatchObject({
      completeness: "partial",
      issueCodes: ["application-summary-unavailable"],
      impactChains: [{ status: "supported" }],
      unresolvedRelationshipGaps: [{ reasonCode: "relationship-not-established" }],
    });
    expect(answer.runtime?.applicationSummaries).toEqual(expect.arrayContaining([
      expect.objectContaining({ applicationKey: "Configit", status: "unavailable" }),
    ]));
  });

  it("renders explicit empty relationship coverage without claiming there are no impacts", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1" },
        disposition: "Answer",
        completeness: "partial",
        issueCodes: ["relationship-evidence-unavailable"],
        summary: "Some application evidence was summarized.",
        impacts: [],
        applicationSummaries: [{
          applicationKey: "Configit",
          status: "summarized",
          summary: "Configuration evidence was reviewed.",
          evidenceIds: ["configit-evidence"],
          sourceIds: [],
          omittedCandidateCount: 0,
        }],
        impactChains: [],
        unresolvedRelationshipGaps: [],
        sources: [],
        issues: [],
      },
    }, 7);

    expect(answer.answer).toContain("Completeness: partial.");
    expect(answer.answer).toContain("Supported relationship chains:");
    expect(answer.answer).toContain("No supported chain is established");
    expect(answer.answer).toContain("Unresolved relationship gaps:");
    expect(answer.answer).toContain("does not establish that other relationships do not exist");
    expect(answer.answer.toLowerCase()).not.toContain("no impacts");
  });

  it("shows a safe narration failure diagnostic while preserving the generic issue code", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1" },
        disposition: "Answer",
        completeness: "partial",
        issueCodes: ["wc-sap-narration-unavailable"],
        summary: "WC→SAP impact summary SAP Material MAT-200.",
        impacts: [],
        sources: [],
        issues: [{
          code: "wc-sap-narration-unavailable",
          message: "The deterministic impact evidence is retained (diagnostic: narration-provider-failed).",
        }],
      },
    }, 7);

    expect(answer.answer).toContain("diagnostic: narration-provider-failed");
    expect(answer.runtime).toMatchObject({
      issueCodes: ["wc-sap-narration-unavailable"],
      issues: [{ code: "wc-sap-narration-unavailable" }],
    });
  });

  it("maps exact facts and application participation only when their response sources are present", () => {
    const answer = mapEngineeringImpactRuntimeCall({
      status: "response",
      response: {
        investigationId: "INV-123",
        requestContext: { requestId: "request-1", traceId: "trace-1" },
        disposition: "Answer",
        summary: "Requirement R-123 has a supported impact. Windchill reports 2.50 kg, SAP reports 2.50 kg and 3.00 kg, and the SAP accounting line is -125.75 USD.",
        impacts: [{
          claimId: "impact-1",
          explanation: "The linked part may be affected.",
          evidenceIds: ["impact-evidence-1"],
          sourceIds: ["impact-citation-1"],
        }],
        facts: [{
          factId: "fact-weight-1",
          exactValue: 2.5,
          exactValueJson: "2.50",
          evidenceIds: ["fact-evidence-1"],
          sourceIds: ["fact-citation-1"],
          displayMetadata: {
            displayLabel: "Weight",
            sourceApplication: "Windchill",
            sourceFieldName: "weight",
            sourceNativeId: "WT-123",
            unit: "kg",
            currency: null,
            precision: 2,
          },
        }, {
          factId: "fact-weight-duplicate-1",
          exactValue: 2.5,
          exactValueJson: "2.50",
          evidenceIds: ["fact-weight-duplicate-evidence-1"],
          sourceIds: ["fact-weight-duplicate-citation-1"],
          displayMetadata: {
            displayLabel: "Weight",
            sourceApplication: "SAP",
            sourceFieldName: "weight",
            sourceNativeId: "WT-456",
            unit: "kg",
            currency: null,
            precision: 2,
          },
        }, {
          factId: "fact-weight-conflict-1",
          exactValue: 3,
          exactValueJson: "3.00",
          evidenceIds: ["fact-weight-conflict-evidence-1"],
          sourceIds: ["fact-weight-conflict-citation-1"],
          displayMetadata: {
            displayLabel: "Weight",
            sourceApplication: "SAP",
            sourceFieldName: "weight",
            sourceNativeId: "WT-789",
            unit: "kg",
            currency: null,
            precision: 2,
          },
        }, {
          factId: "fact-sap-amount-1",
          exactValue: -125.75,
          exactValueJson: "-125.75",
          evidenceIds: ["sap-fact-evidence-1"],
          sourceIds: ["sap-fact-citation-1"],
          displayMetadata: {
            displayLabel: "Accounting line amount",
            sourceApplication: "SAP",
            sourceFieldName: "amount",
            sourceNativeId: "SYNTH-SAP-101",
            unit: null,
            currency: "USD",
            precision: 2,
          },
        }, {
          factId: "unmapped-fact",
          exactValue: "unsupported",
          evidenceIds: ["missing-evidence"],
          sourceIds: ["missing-citation"],
        }],
        applicationContexts: [{
          candidateId: "participation-1",
          evidenceIds: ["participation-evidence-1"],
          sourceIds: ["participation-citation-1"],
        }],
        sourceEvidence: [{
          passageId: "source-evidence-1",
          explanation: "The source record confirms the material is used in the assembly.",
          evidenceIds: ["source-evidence-id-1"],
          sourceIds: ["source-evidence-citation-1"],
        }],
        sources: [{
          evidenceId: "impact-evidence-1",
          sourceType: "record",
          sourceSystem: "SAP",
          recordId: "MAT-200",
          provenanceId: "impact-provenance-1",
          authority: "PLM Brain",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "impact-citation-1",
        }, {
          evidenceId: "fact-evidence-1",
          sourceType: "engineering-fact",
          sourceSystem: "Windchill",
          recordId: "WT-123",
          provenanceId: "fact-provenance-1",
          authority: "SourceAuthoritative",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "fact-citation-1",
        }, {
          evidenceId: "fact-weight-duplicate-evidence-1",
          sourceType: "engineering-fact",
          sourceSystem: "SAP",
          recordId: "WT-456",
          provenanceId: "fact-weight-duplicate-provenance-1",
          authority: "SourceAuthoritative",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "fact-weight-duplicate-citation-1",
        }, {
          evidenceId: "fact-weight-conflict-evidence-1",
          sourceType: "engineering-fact",
          sourceSystem: "SAP",
          recordId: "WT-789",
          provenanceId: "fact-weight-conflict-provenance-1",
          authority: "SourceAuthoritative",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "fact-weight-conflict-citation-1",
        }, {
          evidenceId: "sap-fact-evidence-1",
          sourceType: "engineering-fact",
          sourceSystem: "SAP",
          recordId: "SYNTH-SAP-101",
          provenanceId: "sap-fact-provenance-1",
          authority: "SourceAuthoritative",
          provider: "SAP",
          authorizationDecisionId: "decision-1",
          citationId: "sap-fact-citation-1",
        }, {
          evidenceId: "participation-evidence-1",
          sourceType: "application-participation",
          sourceSystem: "Windchill",
          recordId: "WT-123",
          provenanceId: "participation-provenance-1",
          authority: "SourceAuthoritative",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "participation-citation-1",
        }, {
          evidenceId: "source-evidence-id-1",
          sourceType: "source-evidence-passage",
          sourceSystem: "Windchill",
          recordId: "WT-123",
          provenanceId: "source-evidence-provenance-1",
          authority: "SourceAuthoritative",
          provider: "Windchill",
          authorizationDecisionId: "decision-1",
          citationId: "source-evidence-citation-1",
        }],
        issues: [],
      },
    }, 7);

    expect(answer.claims).toEqual(expect.arrayContaining([
      expect.objectContaining({
        text: "Weight: 2.50 kg (Windchill WT-123)",
        kind: "fact",
        citationIds: ["cite:source:fact-citation-1"],
      }),
      expect.objectContaining({
        text: "Accounting line amount: -125.75 USD (SAP SYNTH-SAP-101)",
        kind: "fact",
        citationIds: ["cite:source:sap-fact-citation-1"],
      }),
      expect.objectContaining({
        text: "Application participation: Windchill WT-123.",
        kind: "fact",
        citationIds: ["cite:source:participation-citation-1"],
      }),
      expect.objectContaining({
        text: "The source record confirms the material is used in the assembly.",
        kind: "fact",
        citationIds: ["cite:evidence:source-evidence-citation-1"],
      }),
    ]));
    expect(answer.answer).toContain("Requirement R-123 has a supported impact.");
    expect(answer.answer).toContain("The linked part may be affected.");
    expect(answer.answer).toContain("Windchill reports 2.50 kg");
    expect(answer.answer).toContain("SAP reports 2.50 kg and 3.00 kg");
    expect(answer.answer).toContain("-125.75 USD");
    expect(answer.answer).not.toContain("Facts:");
    expect(answer.answer).not.toContain("Weight: 2.50 kg (Windchill WT-123)");
    expect(answer.claims).toEqual(expect.arrayContaining([
      expect.objectContaining({
        text: "Weight: 2.50 kg (Windchill WT-123)",
        citationIds: ["cite:source:fact-citation-1"],
      }),
      expect.objectContaining({
        text: "Weight: 2.50 kg (SAP WT-456)",
        citationIds: ["cite:source:fact-weight-duplicate-citation-1"],
      }),
      expect.objectContaining({
        text: "Weight: 3.00 kg (SAP WT-789)",
        citationIds: ["cite:source:fact-weight-conflict-citation-1"],
      }),
      expect.objectContaining({
        text: "Accounting line amount: -125.75 USD (SAP SYNTH-SAP-101)",
        citationIds: ["cite:source:sap-fact-citation-1"],
      }),
    ]));
    expect(answer.answer).not.toContain("Application participation:");
    expect(answer.answer).not.toContain("The source record confirms the material is used in the assembly.");
    expect(answer.claims.filter((claim) => claim.text.startsWith("Weight:"))).toHaveLength(3);
    expect(answer.citations?.map((citation) => citation.citationId)).toEqual(expect.arrayContaining([
      "cite:source:fact-weight-duplicate-citation-1",
      "cite:source:fact-weight-conflict-citation-1",
    ]));
    expect(answer.claims.some((claim) => claim.text.includes("unmapped-fact"))).toBe(false);
    expect(answer.answer).not.toContain("Fact fact-weight-1");
    expect(answer.answer).not.toContain("fact-sap-amount-1");
    expect(answer.answer).not.toContain("unmapped-fact");
    expect(answer.citations?.map((citation) => citation.citationId)).toEqual(expect.arrayContaining([
      "cite:source:fact-citation-1",
      "cite:source:participation-citation-1",
      "cite:evidence:source-evidence-citation-1",
    ]));
  });

  it.each([
    ["denied", "Deny"],
    ["unavailable", "Unavailable"],
    ["failed", "Failed"],
  ] as const)("maps runtime %s to a single answer payload without fallback", (status, disposition) => {
    const answer = mapEngineeringImpactRuntimeCall(
      status === "denied"
        ? { status }
        : { status, code: "runtime-test-failure" },
      7,
    );
    expect(answer.runtime?.disposition).toBe(disposition);
    expect(answer.snapshotRevision).toBe(7);
    expect(answer.citations).toEqual([]);
    expect("legacyAnswer" in answer).toBe(false);
  });
});
