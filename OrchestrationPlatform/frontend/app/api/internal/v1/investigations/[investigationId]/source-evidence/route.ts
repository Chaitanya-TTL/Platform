import { NextResponse } from "next/server";
import {
  ImpactEvidenceAuthorizationError,
  authorizeImpactEvidenceRequest,
  loadImpactEvidenceAuthorizationConfiguration,
} from "@/features/lattice-next/plm-brain/universal/impact-evidence-authorization";
import { projectSourceEvidence } from "@/features/lattice-next/kernel/application/source-evidence-projection";
import { asInvestigationId } from "@/features/lattice-next/kernel/contracts/investigation-identity";
import { serverKernel } from "@/features/lattice-next/kernel/server/server-kernel-runtime";
import {
  FACTUAL_FIELD_REGISTRY,
  getFieldDefinitionsById,
} from "@/features/lattice-next/contracts/factual-field-registry.v1";

export const dynamic = "force-dynamic";
export const runtime = "nodejs";
type Context = { params: Promise<{ investigationId: string }> };

interface SourceEvidenceFilters {
  sourceApplications: readonly string[];
  relevantEntityIds: readonly string[];
  exactIdentifiers: readonly string[];
}

interface QuestionWorkloadNeeds {
  categories: readonly string[];
  fieldIds: readonly string[];
  sourceApplications: readonly string[];
  concepts: readonly string[];
  temporalFields: readonly string[];
  explicitOnePerApplication: boolean;
}

interface SourceEvidenceQuestionNeeds {
  originalQuestion?: string;
  questionWorkloadPlan?: QuestionWorkloadNeeds;
}

function isStringArray(value: unknown): value is string[] {
  return Array.isArray(value) && value.every((item) => typeof item === "string");
}

function isSourceEvidenceFilters(value: unknown): value is SourceEvidenceFilters {
  if (!value || typeof value !== "object") return false;
  const body = value as Record<string, unknown>;
  return isStringArray(body.sourceApplications) &&
    isStringArray(body.relevantEntityIds) &&
    isStringArray(body.exactIdentifiers);
}

function parseQuestionWorkloadNeeds(value: unknown): QuestionWorkloadNeeds | undefined {
  if (!value || typeof value !== "object") return undefined;
  const workload = value as Record<string, unknown>;
  if (
    !isStringArray(workload.categories) ||
    !isStringArray(workload.fieldIds) ||
    !isStringArray(workload.sourceApplications) ||
    !isStringArray(workload.concepts) ||
    !isStringArray(workload.temporalFields) ||
    typeof workload.explicitOnePerApplication !== "boolean"
  ) {
    return undefined;
  }

  return {
    categories: workload.categories,
    fieldIds: workload.fieldIds,
    sourceApplications: workload.sourceApplications,
    concepts: workload.concepts,
    temporalFields: workload.temporalFields,
    explicitOnePerApplication: workload.explicitOnePerApplication,
  };
}

function parseQuestionNeeds(value: unknown): SourceEvidenceQuestionNeeds {
  if (!value || typeof value !== "object") return {};
  const body = value as Record<string, unknown>;
  const workloadPlan = parseQuestionWorkloadNeeds(body.questionWorkloadPlan);
  return {
    ...(typeof body.originalQuestion === "string"
      ? { originalQuestion: body.originalQuestion }
      : {}),
    ...(workloadPlan ? { questionWorkloadPlan: workloadPlan } : {}),
  };
}

function normalizeSearchText(value: string): string {
  return value.trim().replace(/\s+/g, " ").toLocaleLowerCase("en-US");
}

function fieldAliases(fieldId: string): readonly string[] {
  return getFieldDefinitionsById(fieldId).flatMap((field) => [
    ...field.aliases,
    ...field.sourceFieldNames,
    ...field.sourceDisplayLabels,
    field.displayLabel,
  ]);
}

function recordSearchText(
  record: ReturnType<typeof projectSourceEvidence>["records"][number],
): string {
  return normalizeSearchText([
    record.title,
    record.searchableText,
    record.sourceFieldName,
  ].filter(Boolean).join(" "));
}

function matchesRequestedFields(
  record: ReturnType<typeof projectSourceEvidence>["records"][number],
  workload: QuestionWorkloadNeeds | undefined,
): boolean {
  if (!workload || workload.fieldIds.length === 0) return true;
  if (workload.categories.some((category) =>
    ["application-inventory", "source-passage", "subject-impact", "exhaustive-investigation"]
      .includes(category),
  )) {
    return true;
  }

  if (workload.fieldIds.some((fieldId) => getFieldDefinitionsById(fieldId).length !== 1)) {
    return true;
  }

  const aliases = [...new Set(workload.fieldIds.flatMap(fieldAliases))]
    .map(normalizeSearchText)
    .filter(Boolean);
  if (aliases.length === 0) return true;

  const searchableText = recordSearchText(record);
  return aliases.some((alias) => searchableText.includes(alias));
}

function conceptSearchTerms(concepts: readonly string[]): readonly string[] {
  const allAliases = FACTUAL_FIELD_REGISTRY.fields.flatMap((field) => [
    ...field.aliases,
    ...field.sourceFieldNames,
    ...field.sourceDisplayLabels,
    field.displayLabel,
  ]);
  const terms = concepts.flatMap((concept) => {
    const normalizedConcept = normalizeSearchText(concept);
    if (!normalizedConcept) return [];
    const relatedAliases = allAliases.filter((alias) => {
      const normalizedAlias = normalizeSearchText(alias);
      return normalizedAlias.length > 0 &&
        (normalizedConcept.includes(normalizedAlias) ||
          normalizedAlias.includes(normalizedConcept));
    });
    return [normalizedConcept, ...relatedAliases.map(normalizeSearchText)];
  });
  return [...new Set(terms)];
}

function matchesConcepts(
  record: ReturnType<typeof projectSourceEvidence>["records"][number],
  terms: readonly string[],
): boolean {
  if (terms.length === 0) return true;
  const searchableText = recordSearchText(record);
  return terms.some((term) => searchableText.includes(term));
}

function matchesFilters(
  record: ReturnType<typeof projectSourceEvidence>["records"][number],
  filters: SourceEvidenceFilters,
): boolean {
  return (filters.sourceApplications.length === 0 ||
      filters.sourceApplications.some((application) =>
        application.toLocaleLowerCase("en-US") === record.sourceApplication.toLocaleLowerCase("en-US"),
      )) &&
    (filters.relevantEntityIds.length === 0 ||
      filters.relevantEntityIds.some((entityId) => record.canonicalEntityIds.includes(entityId))) &&
    (filters.exactIdentifiers.length === 0 ||
      filters.exactIdentifiers.some((identifier) =>
        record.sourceRecordId === identifier ||
        record.canonicalEntityIds.includes(identifier) ||
        record.searchableText.includes(identifier),
      ));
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
    if (!isSourceEvidenceFilters(body)) {
      return NextResponse.json({ message: "A source-evidence query with string-array filters is required." }, { status: 400 });
    }
    const questionNeeds = parseQuestionNeeds(body);

    const snapshot = await serverKernel.load(asInvestigationId(investigationId));
    if (!snapshot) {
      return NextResponse.json({ message: "Investigation was not found." }, { status: 404 });
    }
    if (String(snapshot.identity.investigationId) !== investigationId) {
      return NextResponse.json({ message: "The snapshot belongs to another investigation." }, { status: 409 });
    }

    const projection = projectSourceEvidence(snapshot);
    const scopedRecords = projection.records.filter((record) =>
      matchesFilters(record, body) &&
      matchesRequestedFields(record, questionNeeds.questionWorkloadPlan),
    );
    const concepts = conceptSearchTerms(questionNeeds.questionWorkloadPlan?.concepts ?? []);
    const matchingConceptRecords = scopedRecords.filter((record) =>
      matchesConcepts(record, concepts),
    );
    const conceptFilterApplied = concepts.length > 0 && matchingConceptRecords.length > 0;
    const records = conceptFilterApplied
      ? matchingConceptRecords
      : scopedRecords;
    return NextResponse.json({
      contractVersion: "1.0",
      investigationId,
      snapshotRevision: projection.snapshotRevision,
      snapshotLifecycle: projection.snapshotLifecycle,
      snapshotCompleteness: projection.snapshotCompleteness,
      sourceVersion: String(projection.snapshotRevision),
      authorizationDecisionId: authorization.decisionId,
      requestId: authorization.requestId,
      traceId: authorization.traceId,
      records,
      queryDiagnostics: {
        conceptFilterApplied,
        conceptMatchCount: conceptFilterApplied ? matchingConceptRecords.length : 0,
      },
      diagnostics: {
        ...projection.diagnostics,
        returnedRecordCount: records.length,
      },
    });
  } catch (error) {
    if (error instanceof ImpactEvidenceAuthorizationError) {
      return NextResponse.json({ message: "The service request is not authorized." }, { status: error.status });
    }
    if (error instanceof SyntaxError) {
      return NextResponse.json({ message: "The request body is invalid." }, { status: 400 });
    }
    console.error("The protected source-evidence service failed.", error);
    return NextResponse.json({ message: "The protected source-evidence service is unavailable." }, { status: 503 });
  }
}
