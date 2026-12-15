import type {
  IntelligenceEntity,
  IntelligenceProperty,
} from "../../contracts/intelligence-v1";
import { windchillCodebeamerRelationshipCatalog } from "./windchill-codebeamer-relationship-catalog";

export const WINDCHILL_CODEBEAMER_RELATIONSHIP_RESOLVER_VERSION =
  "windchill-codebeamer-relationship-resolver-v2";

export type WindchillCodebeamerFactScopePlan = {
  readonly linkedEntityIds: readonly string[];
  readonly exactIdentifiers: readonly string[];
  readonly fieldIds: readonly string[];
};

export type WindchillCodebeamerFactScopeResolutionState =
  | "assumed"
  | "unresolved"
  | "not-applicable";

export type WindchillCodebeamerFactScopeResolution = {
  targetEntityIds: readonly string[];
  candidateEntityIds: readonly string[];
  matches: readonly [];
  resolutionState: WindchillCodebeamerFactScopeResolutionState;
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

function isRequirementEntity(entity: IntelligenceEntity): boolean {
  return entity.provenance.source === "codebeamer" &&
    entity.provenance.authority === "source-authoritative" &&
    entity.assertion === "fact" &&
    entity.identityQuality !== "provisional" &&
    entity.kind === "requirement";
}

export function resolveWindchillCodebeamerFactScope(
  entities: readonly IntelligenceEntity[],
  plan: WindchillCodebeamerFactScopePlan,
): WindchillCodebeamerFactScopeResolution {
  const rule = windchillCodebeamerRelationshipCatalog.rules.find(
    (candidate) => candidate.ruleId === "WC_CODEBEAMER_PART_REQUIREMENT",
  );
  if (!rule) {
    return {
      targetEntityIds: [],
      candidateEntityIds: [],
      matches: [],
      resolutionState: "not-applicable",
      catalogVersion: windchillCodebeamerRelationshipCatalog.version,
      resolverVersion: WINDCHILL_CODEBEAMER_RELATIONSHIP_RESOLVER_VERSION,
    };
  }

  const selectedPartExists = entities.filter(isAuthoritativePartEntity).some((entity) =>
    plan.linkedEntityIds.includes(entity.id) ||
    plan.exactIdentifiers.includes(entity.id) ||
    Boolean(entity.provenance.nativeId &&
      plan.exactIdentifiers.includes(entity.provenance.nativeId)),
  );
  const targetEntityIds = selectedPartExists
    ? unique(entities.filter(isRequirementEntity).map((entity) => entity.id))
    : [];
  return {
    targetEntityIds,
    candidateEntityIds: targetEntityIds,
    matches: [],
    resolutionState: targetEntityIds.length > 0 ? "assumed" : "unresolved",
    catalogVersion: windchillCodebeamerRelationshipCatalog.version,
    resolverVersion: WINDCHILL_CODEBEAMER_RELATIONSHIP_RESOLVER_VERSION,
  };
}
