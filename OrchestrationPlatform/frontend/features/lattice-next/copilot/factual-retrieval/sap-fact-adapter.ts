import {
  FACTUAL_FIELD_REGISTRY,
  type FactualFieldDefinitionV1,
} from "../../contracts/factual-field-registry.v1";
import type {
  EngineeringIntelligenceInvestigationV1,
  IntelligenceEntity,
  IntelligenceSourceFieldMetadata,
} from "../../contracts/intelligence-v1";
import { mapMetadataBackedFacts } from "./metadata-backed-fact-adapter";
import type {
  CanonicalFactAdapterInputV1,
  GenericFactSourceAdapterV1,
} from "./source-fact-adapter";

const SAP_FIELDS = FACTUAL_FIELD_REGISTRY.fields.filter((field) =>
  field.sourceApplication === "sap",
);

function parentEntityKinds(
  investigation: EngineeringIntelligenceInvestigationV1,
  entity: IntelligenceEntity,
): ReadonlySet<string> {
  const parentIds = investigation.relationships
    .filter((relationship) =>
      relationship.family === "structure" &&
      relationship.targetEntityId === entity.id,
    )
    .map((relationship) => relationship.sourceEntityId);
  const parentKinds = investigation.entities
    .filter((candidate) => parentIds.includes(candidate.id))
    .map((candidate) => candidate.kind);
  return new Set([entity.kind, ...parentKinds]);
}

function resolveSapField(
  investigation: EngineeringIntelligenceInvestigationV1,
  entity: IntelligenceEntity,
  candidate: IntelligenceSourceFieldMetadata,
): FactualFieldDefinitionV1 | undefined {
  if (candidate.sourceProvenance?.source !== "sap") return undefined;

  const kinds = parentEntityKinds(investigation, entity);
  const recordKind = candidate.nativeRecordKind ?? entity.kind;
  const applicableFields = SAP_FIELDS.filter((field) =>
    field.canonicalEntityKinds.some((kind) => kinds.has(kind)) &&
    field.nativeRecordKinds.includes(recordKind),
  );
  const labelMatches = candidate.sourceFieldName === "value"
    ? applicableFields.filter((field) =>
        field.sourceDisplayLabels.includes(entity.displayName) ||
        field.sourceFieldNames.includes(entity.displayName),
      )
    : [];
  if (labelMatches.length === 1) return labelMatches[0];
  if (labelMatches.length > 1) return undefined;

  const sourceNameMatches = applicableFields.filter((field) =>
    field.sourceFieldNames.includes(candidate.sourceFieldName),
  );
  return sourceNameMatches.length === 1 ? sourceNameMatches[0] : undefined;
}

export const sapFactSourceAdapterV1: GenericFactSourceAdapterV1 = {
  adapterId: "sap-registered-facts",
  adapterVersion: "1.0",
  sourceApplication: "sap",
  map(input: CanonicalFactAdapterInputV1) {
    const { investigation } = input;
    return mapMetadataBackedFacts(
      {
        ...investigation,
        sources: investigation.sources.filter((source) => source.source === "sap"),
      },
      [],
      [],
      (entity, candidate) => resolveSapField(investigation, entity, candidate),
    );
  },
};
