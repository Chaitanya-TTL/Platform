import type { IntelligenceEntity } from "../../contracts/intelligence-v1";

export function attachLiveWindchillPartNumber(
  entities: readonly IntelligenceEntity[],
  sourceEntityId: string,
  partNumber: string | undefined,
  discoveryProviderMode: string | undefined,
): IntelligenceEntity[] {
  const normalized = partNumber?.trim();
  if (!normalized || discoveryProviderMode !== "live") return [...entities];

  return entities.map((entity) => {
    if (
      entity.id !== sourceEntityId ||
      entity.provenance.source !== "windchill" ||
      entity.provenance.authority !== "source-authoritative"
    ) return entity;

    return {
      ...entity,
      properties: {
        ...entity.properties,
        partNumber: { type: "text", text: normalized },
      },
    };
  });
}

export function attachLiveWindchillPartResourceUri(
  entities: readonly IntelligenceEntity[],
  sourceEntityId: string,
  resourceUri: string | undefined,
  discoveryProviderMode: string | undefined,
  evidenceId: string,
): IntelligenceEntity[] {
  if (!resourceUri || discoveryProviderMode !== "live") return [...entities];

  return entities.map((entity) => {
    if (
      entity.id !== sourceEntityId ||
      entity.provenance.source !== "windchill" ||
      entity.provenance.authority !== "source-authoritative"
    ) return entity;

    return {
      ...entity,
      properties: {
        ...entity.properties,
        windchillResourceUri: { type: "text", text: resourceUri },
      },
      sourceFieldMetadata: {
        ...entity.sourceFieldMetadata,
        windchillResourceUri: [
          ...(entity.sourceFieldMetadata?.windchillResourceUri ?? []),
          {
            sourceValue: resourceUri,
            sourceFieldName: "@odata.id",
            sourceProvenance: entity.provenance,
            sourceAuthority: "source-authoritative",
            observedAt: entity.provenance.observedAt,
            citationIds: [evidenceId],
            citationLinkageOrigin: "source-extraction",
          },
        ],
      },
    };
  });
}