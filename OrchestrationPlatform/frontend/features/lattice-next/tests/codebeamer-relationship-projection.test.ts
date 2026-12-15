import { describe, expect, it } from "vitest";
import { projectCodebeamerIntelligence } from "../engines/project-codebeamer-intelligence";
import { mapCodebeamerRequirementFacts } from "../copilot/factual-retrieval/codebeamer-requirement-adapter";

const payload = (
  relations: Record<string, unknown>,
  item: Record<string, unknown> = {},
  requirement: Record<string, unknown> = {},
) => ({
  sourceExecutionId: "execution-1",
  status: "success",
  evidence: {
    requirement: {
      canonicalId: "codebeamer:instance:item:501",
      itemId: 501,
      name: "REQ-501",
      ...requirement,
    },
    liveEnrichment: {
      item: { status: "loaded", count: 1, data: { id: 501, ...item } },
      relations: { status: "loaded", count: 1, data: relations },
      attachments: { status: "loaded-empty", count: 0, data: {} },
    },
  },
});

describe("Codebeamer relationship URI projection", () => {
  it("projects exact requirement identity and title candidates into cited facts", () => {
    const projected = projectCodebeamerIntelligence(
      "investigation-1",
      payload(
        {},
        { name: "Live title" },
        {
          name: "Requirement title",
          requirementId: "REQ-501",
          externalKey: "CB-501",
        },
      ),
      "2026-12-08T00:00:00Z",
    )!;
    const result = mapCodebeamerRequirementFacts({ investigation: projected });
    const identityFacts = result.facts
      .filter((fact) => [
        "requirement.native-id",
        "requirement.title",
        "codebeamer.requirement.requirement-id",
      ].includes(fact.fieldId))
      .map((fact) => ({
        fieldId: fact.fieldId,
        sourceFieldName: fact.sourceFieldName,
        exactSourceValue: fact.exactSourceValue,
        sourceNativeId: fact.sourceNativeId,
        citationIds: fact.citationIds,
      }));

    expect(identityFacts).toEqual([
      {
        fieldId: "requirement.native-id",
        sourceFieldName: "requirement.itemId",
        exactSourceValue: 501,
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
      {
        fieldId: "requirement.native-id",
        sourceFieldName: "liveEnrichment.item.data.id",
        exactSourceValue: 501,
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
      {
        fieldId: "requirement.title",
        sourceFieldName: "requirement.name",
        exactSourceValue: "Requirement title",
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
      {
        fieldId: "requirement.title",
        sourceFieldName: "liveEnrichment.item.data.name",
        exactSourceValue: "Live title",
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
      {
        fieldId: "codebeamer.requirement.requirement-id",
        sourceFieldName: "requirementId",
        exactSourceValue: "REQ-501",
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
      {
        fieldId: "codebeamer.requirement.requirement-id",
        sourceFieldName: "externalKey",
        exactSourceValue: "CB-501",
        sourceNativeId: "501",
        citationIds: ["evidence:codebeamer:instance:item:501"],
      },
    ]);
  });

  it("preserves valid URI strings from item and relation source fields", () => {
    const oslcUri =
      "https://windchill.example/Windchill/servlet/odata/v5/ProdMgmt/Parts('OR:wt.part.WTPart:42')";
    const externalUri = "https://windchill.example/part?id=42&revision=A%2Fb";
    const result = projectCodebeamerIntelligence(
      "investigation-1",
      payload(
        { oslcTraceLinkTargetUris: [oslcUri] },
        { externalReferences: [externalUri] },
      ),
      "2026-12-08T00:00:00Z",
    );
    const requirement = result?.entities.find(
      (entity) => entity.id === "codebeamer:instance:item:501",
    );

    expect(requirement?.properties.oslcTraceLinkTargetUris).toEqual({
      type: "list",
      items: [oslcUri],
    });
    expect(requirement?.properties.externalReferences).toEqual({
      type: "list",
      items: [externalUri],
    });
    expect(
      requirement?.sourceFieldMetadata?.oslcTraceLinkTargetUris,
    ).toEqual([
      {
        sourceValue: [oslcUri],
        sourceFieldName: "oslcTraceLinkTargetUris",
        sourceProvenance: requirement?.provenance,
        sourceAuthority: "source-authoritative",
        observedAt: "2026-12-08T00:00:00Z",
        citationIds: ["evidence:codebeamer:instance:item:501"],
        citationLinkageOrigin: "source-extraction",
      },
    ]);
    expect(
      requirement?.sourceFieldMetadata?.externalReferences?.[0].citationIds,
    ).toEqual(["evidence:codebeamer:instance:item:501"]);
    expect(result?.evidence).toHaveLength(1);
    expect(requirement?.provenance.authority).toBe("source-authoritative");
  });

  it("does not project malformed or non-string relationship references", () => {
    const result = projectCodebeamerIntelligence(
      "investigation-1",
      payload({
        oslcTraceLinkTargetUris: ["not a URI", "https://", 42, { uri: "https://example.test/part/42" }],
        externalReferences: [null, false],
      }),
      "2026-12-08T00:00:00Z",
    );
    const requirement = result?.entities.find(
      (entity) => entity.id === "codebeamer:instance:item:501",
    );

    expect(requirement?.properties.oslcTraceLinkTargetUris).toBeUndefined();
    expect(requirement?.properties.externalReferences).toBeUndefined();
  });
});
