import type { IntelligenceEntity, IntelligenceProperty } from "../../contracts/intelligence-v1";
import { FACTUAL_FIELD_REGISTRY } from "../../contracts/factual-field-registry.v1";
import { windchillConfigitRelationshipCatalog } from "./windchill-configit-relationship-catalog";

export const WINDCHILL_CONFIGIT_RELATIONSHIP_RESOLVER_VERSION =
  "windchill-configit-relationship-resolver-v1";

export type WindchillConfigitFactScopePlan = {
  readonly linkedEntityIds: readonly string[];
  readonly exactIdentifiers: readonly string[];
  readonly fieldIds: readonly string[];
};

export type WindchillConfigitFactScopeResolutionState =
  | "assumed"
  | "unresolved"
  | "not-applicable";

export type WindchillConfigitFactScopeResolution = {
  targetEntityIds: readonly string[];
  candidateEntityIds: readonly string[];
  matches: readonly [];
  resolutionState: WindchillConfigitFactScopeResolutionState;
  catalogVersion: string;
  resolverVersion: string;
};

const unique = (values: readonly string[]): readonly string[] =>
  [...new Set(values.filter(Boolean))].sort();

const scalarText = (property: IntelligenceProperty | undefined): string | undefined =>
  typeof property?.text === "string" && property.text.trim()
    ? property.text
    : typeof property?.reference === "string" && property.reference.trim()
      ? property.reference
      : undefined;

function isAuthoritativePartEntity(entity: IntelligenceEntity): boolean {
  if (entity.provenance.source !== "windchill" ||
      entity.provenance.authority !== "source-authoritative" ||
      entity.assertion !== "fact" ||
      entity.identityQuality === "provisional") {
    return false;
  }
  const recordKind = scalarText(entity.properties.recordKind)?.toLowerCase();
  return entity.kind === "part" ||
    entity.kind === "part-occurrence" ||
    entity.kind === "part-revision" ||
    entity.kind === "source-representation" ||
    (entity.kind === "change-task" && recordKind === "part-revision");
}

function isAuthoritativeConfigitCandidate(entity: IntelligenceEntity, targetKinds: ReadonlySet<string>) {
  return entity.provenance.source === "configit" &&
    entity.provenance.authority === "source-authoritative" &&
    entity.assertion === "fact" &&
    entity.identityQuality !== "provisional" &&
    targetKinds.has(entity.kind);
}

export function resolveWindchillConfigitFactScope(
  entities: readonly IntelligenceEntity[],
  plan: WindchillConfigitFactScopePlan,
): WindchillConfigitFactScopeResolution {
  const rule = windchillConfigitRelationshipCatalog.rules[0];
  const selectedPartExists = entities
    .filter(isAuthoritativePartEntity)
    .some((entity) =>
      plan.linkedEntityIds.includes(entity.id) ||
      plan.exactIdentifiers.includes(entity.id) ||
      Boolean(entity.provenance.nativeId &&
        plan.exactIdentifiers.includes(entity.provenance.nativeId)),
    );
  const targetKinds = new Set(
    FACTUAL_FIELD_REGISTRY.fields
      .filter((field) =>
        field.sourceApplication === "configit" &&
        rule.targetFieldIds.includes(field.fieldId))
      .flatMap((field) => field.canonicalEntityKinds),
  );
  const targetEntityIds = selectedPartExists
    ? unique(entities
        .filter((entity) => isAuthoritativeConfigitCandidate(entity, targetKinds))
        .map((entity) => entity.id))
    : [];
  return {
    targetEntityIds,
    candidateEntityIds: targetEntityIds,
    matches: [],
    resolutionState: targetEntityIds.length > 0 ? "assumed" : "unresolved",
    catalogVersion: windchillConfigitRelationshipCatalog.version,
    resolverVersion: WINDCHILL_CONFIGIT_RELATIONSHIP_RESOLVER_VERSION,
  };
}
