import { NextResponse } from "next/server";
import {
  ImpactEvidenceAuthorizationError,
  authorizeImpactEvidenceRequest,
  loadImpactEvidenceAuthorizationConfiguration,
} from "@/features/lattice-next/plm-brain/universal/impact-evidence-authorization";
import {
  createFactualEvidenceService,
  FactualEvidenceServiceError,
  type FactEvidencePlanV1,
} from "@/features/lattice-next/copilot/factual-retrieval/factual-evidence-service";
import { serverKernel } from "@/features/lattice-next/kernel/server/server-kernel-runtime";
import { windchillSapRelationshipCatalog } from "@/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog";
import { FACTUAL_FIELD_REGISTRY } from "@/features/lattice-next/contracts/factual-field-registry.v1";

export const dynamic = "force-dynamic";
export const runtime = "nodejs";
type Context = { params: Promise<{ investigationId: string }> };

const service = createFactualEvidenceService((id) => serverKernel.load(id));

function isStringArray(value: unknown): value is string[] {
  return Array.isArray(value) && value.every((item) => typeof item === "string");
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

function isRelationshipTraversal(
  value: unknown,
  linkedEntityIds: readonly string[],
  fieldIds: readonly string[],
): boolean {
  if (!isRecord(value)) return false;
  const rule = windchillSapRelationshipCatalog.rules.find(
    (candidate) => candidate.ruleId === value.ruleId,
  );
  const requestedFieldIds = value.requestedFieldIds;
  const resolvedTargetEntityIds = value.resolvedTargetEntityIds;
  const allowedFieldIds = new Set(FACTUAL_FIELD_REGISTRY.fields
    .filter((field) => field.sourceApplication === value.targetApplication)
    .map((field) => field.fieldId));
  return value.ruleId === "WC_SAP_PART_MATERIAL" &&
    rule?.joinEligible === true &&
    value.sourceApplication === "windchill" &&
    rule.sourceKinds.some((kind) => kind.toLowerCase() === String(value.sourceEntityType).toLowerCase()) &&
    typeof value.sourceEntityId === "string" &&
    value.sourceEntityId.length > 0 &&
    value.targetApplication === "sap" &&
    rule.targetKinds.some((kind) => kind.toLowerCase() === String(value.targetEntityType).toLowerCase()) &&
    isStringArray(requestedFieldIds) &&
    requestedFieldIds.length === fieldIds.length &&
    requestedFieldIds.every((fieldId) => fieldIds.includes(fieldId) && allowedFieldIds.has(fieldId)) &&
    isStringArray(resolvedTargetEntityIds) &&
    resolvedTargetEntityIds.length > 0 &&
    resolvedTargetEntityIds.every((entityId) => entityId.length > 0) &&
    new Set(resolvedTargetEntityIds).size === resolvedTargetEntityIds.length &&
    linkedEntityIds.length === 1 &&
    linkedEntityIds[0] === value.sourceEntityId;
}

function isFactEvidencePlan(value: unknown): value is FactEvidencePlanV1 {
  if (!isRecord(value)) return false;
  const { linkedEntityIds, sourceApplications, fieldIds, exactIdentifiers } = value;
  if (
    value.requested !== true ||
    !isStringArray(linkedEntityIds) ||
    !isStringArray(sourceApplications) ||
    !isStringArray(fieldIds) ||
    !isStringArray(exactIdentifiers) ||
    typeof value.reasonCode !== "string"
  ) return false;

  const relationshipTraversal = value.relationshipTraversal;
  return relationshipTraversal === undefined ||
    isRelationshipTraversal(relationshipTraversal, linkedEntityIds, fieldIds);
}

function isBoundFactEvidenceRequest(value: unknown): value is {
  plan: FactEvidencePlanV1;
  sourceVersion?: string | null;
  ontologyVersion?: string | null;
} {
  if (!isRecord(value)) return false;
  const body = value;
  const isUnbound = body.sourceVersion == null && body.ontologyVersion == null;
  const isBound = typeof body.sourceVersion === "string" &&
    typeof body.ontologyVersion === "string";
  return isFactEvidencePlan(body.plan) &&
    (isUnbound || isBound);
}

export async function POST(request: Request, context: Context) {
  try {
    const { investigationId } = await context.params;
    const authorization = await authorizeImpactEvidenceRequest(
      request,
      investigationId,
      "investigation:read-impact-evidence",
      { configuration: loadImpactEvidenceAuthorizationConfiguration() },
    );
    const body: unknown = await request.json();
    if (!isBoundFactEvidenceRequest(body)) {
      return NextResponse.json({
        code: "INVALID_FACT_EVIDENCE_REQUEST",
        message: "A bound fact-evidence query is required.",
      }, { status: 400 });
    }

    const binding = typeof body.sourceVersion === "string" &&
        typeof body.ontologyVersion === "string"
      ? { sourceVersion: body.sourceVersion, ontologyVersion: body.ontologyVersion }
      : undefined;
    return NextResponse.json(await service.retrieveFacts(
      investigationId,
      body.plan,
      binding,
      authorization,
    ));
  } catch (error) {
    if (error instanceof ImpactEvidenceAuthorizationError) {
      return NextResponse.json({ message: "The service request is not authorized." }, { status: error.status });
    }
    if (error instanceof FactualEvidenceServiceError) {
      return NextResponse.json({ message: error.message }, { status: error.status });
    }
    if (error instanceof SyntaxError) {
      return NextResponse.json({ message: "The request body is invalid." }, { status: 400 });
    }
    console.error("The protected fact-evidence service failed.", error);
    return NextResponse.json({ message: "The protected fact-evidence service is unavailable." }, { status: 503 });
  }
}
