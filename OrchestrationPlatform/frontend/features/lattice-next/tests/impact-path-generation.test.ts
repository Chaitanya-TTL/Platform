import { describe, expect, it } from "vitest";
import { enrichInvestigationWithValidatedRelationships } from "../plm-brain/enrichment/enrich-investigation-with-validated-relationships";
import { enrichInvestigationWithOntology } from "../plm-brain/universal/ontology-evaluator";
import { buildSprint1A5GoldenInvestigation, ontology } from "./sprint-1a5-fixture-support";
import { investigation, mappings, now } from "./plm-brain-validated-fixture";

describe("Sprint 1A.5 impact path generation", () => {
  it("builds a two-edge Configit-to-Codebeamer path through Windchill", () => {
    const graph = buildSprint1A5GoldenInvestigation().knowledgeGraph;
    const path = graph?.relationshipPaths.find((candidate) =>
      candidate.sourceEntityId === "configit:model" &&
      candidate.targetEntityId === "cb:req" &&
      candidate.relationshipIds.length === 2,
    );

    expect(path).toBeDefined();
    expect(path?.relationshipIds).toHaveLength(2);
    expect(path?.steps.map((step) => step.traversal)).toEqual(["inverse", "forward"]);
    expect(path?.relationshipIds.map((id, index) =>
      graph?.resolvedRelationships.find((relationship) => relationship.id === id)?.evidence
        .some((evidence) => evidence.mappingId === (index === 0 ? "MAP-WC-CONFIGIT-001" : "MAP-WC-CB-001")),
    )).toEqual([true, true]);
    expect(graph?.relationshipPaths.some((candidate) =>
      candidate.sourceEntityId === "configit:model" &&
      candidate.targetEntityId === "cb:req" &&
      candidate.relationshipIds.length === 1,
    )).toBe(false);
  });

  it("does not build the two-edge path when its Codebeamer edge is missing", () => {
    const governed = enrichInvestigationWithValidatedRelationships(investigation, {
      mappings: mappings.filter((mapping) => mapping.mappingId !== "MAP-WC-CB-001"),
      now: () => now,
    });
    const graph = enrichInvestigationWithOntology(governed, ontology, 1).knowledgeGraph;

    expect(graph?.relationshipPaths.some((path) =>
      path.sourceEntityId === "configit:model" &&
      path.targetEntityId === "cb:req",
    )).toBe(false);
  });

  it("generates impact paths and chains from ontology-resolved fixture relationships", () => {
    const graph = buildSprint1A5GoldenInvestigation().knowledgeGraph;
    expect(graph?.resolvedRelationships.length).toBeGreaterThan(0);
    expect(graph?.impactPaths.length).toBeGreaterThan(0);
    expect(graph?.impactChains?.length).toBeGreaterThan(0);
    expect(graph?.impactPaths.every((path) => path.impactEligible)).toBe(true);
    expect(graph?.impactChains?.every((chain) => chain.supportingEvidenceIds.length > 0)).toBe(true);
  });

  it("does not promote unmatched canonical fallback relationships to impact paths", () => {
    const canonical = buildSprint1A5GoldenInvestigation();
    const fallbackRelationship = {
      ...canonical.relationships[0],
      id: "fixture:unmatched-sap-configit",
      kind: "unverified-association",
      sourceEntityId: "sap:material",
      targetEntityId: "configit:model",
      evidenceIds: [],
    };
    const graph = enrichInvestigationWithOntology({
      ...canonical,
      relationships: [...canonical.relationships, fallbackRelationship],
    }, ontology, 2).knowledgeGraph;
    const fallbackPaths = graph?.relationshipPaths.filter((path) =>
      path.relationshipIds.includes(fallbackRelationship.id),
    ) ?? [];
    expect(fallbackPaths.length).toBeGreaterThan(0);
    expect(fallbackPaths.every((path) => !path.impactEligible)).toBe(true);
    expect(graph?.impactPaths.some((path) => fallbackPaths.includes(path))).toBe(false);
  });
});
