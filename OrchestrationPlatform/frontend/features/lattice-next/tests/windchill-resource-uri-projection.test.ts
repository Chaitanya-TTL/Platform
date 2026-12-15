import { describe, expect, it } from "vitest";
import type { IntelligenceEntity } from "../contracts/intelligence-v1";
import { attachLiveWindchillPartResourceUri } from "../plm-brain/source-adapters/windchill-part-identity";

const sourcePart: IntelligenceEntity = {
  id: "windchill:part:42",
  kind: "part-occurrence",
  displayName: "Part P-42",
  identityQuality: "native",
  assertion: "fact",
  properties: { partNumber: { type: "text", text: "P-42" } },
  provenance: {
    source: "windchill",
    provider: "windchill_extractor",
    nativeId: "OR:wt.part.WTPart:42",
    observedAt: "2026-12-08T00:00:00Z",
    authority: "source-authoritative",
  },
  temporal: {
    capturedAt: "2026-12-08T00:00:00Z",
    assembledAt: "2026-12-08T00:00:00Z",
    freshness: "current",
  },
};

describe("Windchill Part resource URI projection", () => {
  it("attaches the unchanged URI only to the live source-authoritative Part", () => {
    const uri =
      "https://windchill.example/Windchill/servlet/odata/v5/ProdMgmt/Parts('OR:wt.part.WTPart:42')?revision=A%2Fb";
    const evidenceId = "windchill:evidence:resource-uri:42";
    const otherPart = { ...sourcePart, id: "windchill:part:43" };
    const result = attachLiveWindchillPartResourceUri(
      [sourcePart, otherPart],
      sourcePart.id,
      uri,
      "live",
      evidenceId,
    );

    expect(result[0].properties.windchillResourceUri).toEqual({
      type: "text",
      text: uri,
    });
    expect(result[0].sourceFieldMetadata?.windchillResourceUri).toEqual([
      {
        sourceValue: uri,
        sourceFieldName: "@odata.id",
        sourceProvenance: sourcePart.provenance,
        sourceAuthority: "source-authoritative",
        observedAt: sourcePart.provenance.observedAt,
        citationIds: [evidenceId],
        citationLinkageOrigin: "source-extraction",
      },
    ]);
    expect(result[1].properties.windchillResourceUri).toBeUndefined();
    expect(sourcePart.properties.windchillResourceUri).toBeUndefined();
  });

  it("does not attach a URI from a non-live or non-authoritative source", () => {
    const uri = "https://windchill.example/part/42";
    const syntheticPart: IntelligenceEntity = {
      ...sourcePart,
      provenance: { ...sourcePart.provenance, authority: "poc-synthetic" },
    };

    expect(
      attachLiveWindchillPartResourceUri(
        [sourcePart],
        sourcePart.id,
        uri,
        "fixture",
        "windchill:evidence:resource-uri:42",
      )[0].properties.windchillResourceUri,
    ).toBeUndefined();
    expect(
      attachLiveWindchillPartResourceUri(
        [syntheticPart],
        sourcePart.id,
        uri,
        "live",
        "windchill:evidence:resource-uri:42",
      )[0].properties.windchillResourceUri,
    ).toBeUndefined();
  });
});
