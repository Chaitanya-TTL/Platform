import type { IntelligenceEntity } from "../../contracts/intelligence-v1";

function normalizedIdentifier(value: string): string {
  return value.trim().normalize("NFKC").toLocaleLowerCase("en-US");
}

export function acceptedSubjectIncludesEntity(
  candidateIds: readonly string[],
  entity: IntelligenceEntity,
): boolean {
  const normalizedCandidateIds = new Set(candidateIds.map(normalizedIdentifier));
  const textProperty = (key: string) => {
    const property = entity.properties[key];
    return property?.type === "text" ? property.text : undefined;
  };
  const identifiers = [
    entity.id,
    entity.provenance.nativeId,
    entity.provenance.source === "windchill" ? textProperty("Part ID") : undefined,
    entity.provenance.source === "windchill" ? textProperty("partNumber") : undefined,
    entity.provenance.source === "sap" ? textProperty("materialNumber") : undefined,
    entity.provenance.source === "sap" ? textProperty("Material Number") : undefined,
  ];
  return identifiers.some((identifier) =>
    Boolean(identifier && normalizedCandidateIds.has(normalizedIdentifier(identifier))),
  );
}
