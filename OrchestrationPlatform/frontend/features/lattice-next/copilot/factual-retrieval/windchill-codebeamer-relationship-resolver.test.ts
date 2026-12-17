import { describe, expect, it } from "vitest";
import type { EngineeringProvenance, IntelligenceEntity } from "../../contracts/intelligence-v1";
import { resolveWindchillCodebeamerFactScope } from "./windchill-codebeamer-relationship-resolver";

const observedAt = "2026-12-08T12:00:00Z";

function provenance(source: "windchill" | "codebeamer", nativeId: string): EngineeringProvenance {
  return {
    source,
    provider: `${source}-fixture`,
    nativeId,
    observedAt,
    authority: "source-authoritative",
  };
}

function entity(
  id: string,
  source: "windchill" | "codebeamer",
  kind: string,
  nativeId: string,
): IntelligenceEntity {
  return {
    id,
    kind,
    displayName: id,
    identityQuality: "native",
    assertion: "fact",
    properties: {},
    sourceFieldMetadata: {},
    provenance: provenance(source, nativeId),
    temporal: { assembledAt: observedAt, capturedAt: observedAt, freshness: "current" },
  };
}

describe("resolveWindchillCodebeamerFactScope", () => {
  it("does not reverse-resolve a Windchill Part from a Codebeamer Requirement identifier", () => {
    const part = entity("windchill:part:42", "windchill", "part", "WC-42");
    const requirement = entity("codebeamer:requirement:501", "codebeamer", "requirement", "501");

    const result = resolveWindchillCodebeamerFactScope(
      [part, requirement],
      { linkedEntityIds: [], exactIdentifiers: [requirement.provenance.nativeId], fieldIds: ["requirement.native-id"] },
    );

    expect(result.targetEntityIds).toEqual([]);
    expect(result.candidateEntityIds).toEqual([]);
    expect(result.resolutionState).toBe("unresolved");
  });

  it("includes every supplied authoritative Requirement for the selected Part without URI matching", () => {
    const part = entity("windchill:part:42", "windchill", "part", "WC-42");
    const first = entity("codebeamer:requirement:501", "codebeamer", "requirement", "501");
    const second = entity("codebeamer:requirement:502", "codebeamer", "requirement", "502");

    const result = resolveWindchillCodebeamerFactScope(
      [part, first, second],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["requirement.native-id"] },
    );

    expect(result.resolutionState).toBe("assumed");
    expect(result.targetEntityIds).toEqual([first.id, second.id]);
    expect(result.candidateEntityIds).toEqual([first.id, second.id]);
    expect(result.matches).toEqual([]);
  });

  it("does not select a Part by matching its native ID to a Requirement native ID", () => {
    const part = entity("windchill:part:42", "windchill", "part", "42");
    const requirement = entity("codebeamer:requirement:42", "codebeamer", "requirement", "42");

    const result = resolveWindchillCodebeamerFactScope(
      [part, requirement],
      { linkedEntityIds: [], exactIdentifiers: [], fieldIds: ["requirement.title"] },
    );

    expect(result.resolutionState).toBe("unresolved");
    expect(result.targetEntityIds).toEqual([]);
  });

  it("excludes Requirements that are not source-authoritative facts", () => {
    const part = entity("windchill:part:42", "windchill", "part", "WC-42");
    const authoritative = entity("codebeamer:requirement:501", "codebeamer", "requirement", "501");
    const derived: IntelligenceEntity = {
      ...entity("codebeamer:requirement:502", "codebeamer", "requirement", "502"),
      provenance: {
        ...provenance("codebeamer", "502"),
        authority: "backend-derived",
      },
    };

    const result = resolveWindchillCodebeamerFactScope(
      [part, authoritative, derived],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["requirement.title"] },
    );

    expect(result.targetEntityIds).toEqual([authoritative.id]);
  });

  it("deduplicates duplicate Requirement entities by ID", () => {
    const part = entity("windchill:part:42", "windchill", "part", "WC-42");
    const requirement = entity("codebeamer:requirement:501", "codebeamer", "requirement", "501");

    const result = resolveWindchillCodebeamerFactScope(
      [part, requirement, { ...requirement }],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["requirement.title"] },
    );

    expect(result.targetEntityIds).toEqual([requirement.id]);
  });

  it("reports unresolved when no authoritative Windchill Part is selected", () => {
    const result = resolveWindchillCodebeamerFactScope(
      [],
      { linkedEntityIds: [], exactIdentifiers: ["missing-part"], fieldIds: ["requirement.title"] },
    );

    expect(result.resolutionState).toBe("unresolved");
    expect(result.targetEntityIds).toEqual([]);
  });

  it("reports unresolved when the selected Part has no supplied Requirement candidates", () => {
    const part = entity("windchill:part:42", "windchill", "part", "WC-42");

    const result = resolveWindchillCodebeamerFactScope(
      [part],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["requirement.title"] },
    );

    expect(result.resolutionState).toBe("unresolved");
    expect(result.targetEntityIds).toEqual([]);
  });
});
