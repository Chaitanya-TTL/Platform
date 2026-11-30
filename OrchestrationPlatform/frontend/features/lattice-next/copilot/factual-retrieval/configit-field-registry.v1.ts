import { FACTUAL_EVIDENCE_CONTRACT_VERSION } from "../../contracts/factual-evidence-v1";
import { FACTUAL_FIELD_REGISTRY } from "../../contracts/factual-field-registry.v1";
import type {
  FactValueTypeV1,
  GenericFactRoleV1,
} from "../../contracts/factual-evidence-v1";

export type ConfigitFieldDefinitionV1 = {
  fieldId: string;
  displayLabel: string;
  sourceFieldNames: readonly string[];
  nativeRecordKinds: readonly string[];
  valueType: FactValueTypeV1;
  factRole: GenericFactRoleV1;
  repeatable: boolean;
  normalizationAllowed: boolean;
  requiredContextDimensions: readonly string[];
  citationRequired: boolean;
  freshnessRequirement: "preserve" | "require-known" | "not-applicable";
  conflictScope: readonly string[];
};

const conflictScope = [
  "subject",
  "application",
  "source-entity",
  "field",
  "dimensions",
  "temporal",
] as const;

const fields: readonly ConfigitFieldDefinitionV1[] =
  FACTUAL_FIELD_REGISTRY.fields
    .filter((field) => field.sourceApplication === "configit")
    .map((field) => ({
      fieldId: field.fieldId,
      displayLabel: field.displayLabel,
      sourceFieldNames: field.sourceFieldNames,
      nativeRecordKinds: field.nativeRecordKinds,
      valueType: field.valueType ?? "structured",
      factRole: field.factRole ?? "entity-attribute",
      repeatable: field.repeatable ?? false,
      normalizationAllowed: field.normalizationAllowed ?? false,
      requiredContextDimensions: field.requiredContextDimensions ?? [],
      citationRequired: field.citationRequired,
      freshnessRequirement: field.freshnessRequirement ?? "preserve",
      conflictScope: field.conflictScope ?? conflictScope,
    }));

export const CONFIGIT_FIELD_REGISTRY_V1 = {
  contractVersion: FACTUAL_EVIDENCE_CONTRACT_VERSION,
  registryId: "configit-authoring-facts",
  registryVersion: "1.0",
  sourceApplication: "configit",
  adapterId: "configit-facts",
  adapterVersion: "1.0",
  fields,
} as const;

export type ConfigitFieldV1 = (typeof CONFIGIT_FIELD_REGISTRY_V1.fields)[number];

export function resolveConfigitFields(sourceFieldName: string): readonly ConfigitFieldV1[] {
  return CONFIGIT_FIELD_REGISTRY_V1.fields.filter((registration) =>
    registration.sourceFieldNames.includes(sourceFieldName),
  );
}
