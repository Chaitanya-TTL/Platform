# Windchill-SAP Relationship Retrieval Guide

This guide documents the five Windchill-SAP relationship rules used by the pilot. The executable authority is the versioned relationship catalog. Runtime requests receive only selected catalog entries; the full human-readable guide is not loaded into prompts.

Source: **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.

The supplied PDF establishes relationship semantics but does not supply record-level mappings or enumerate Windchill Part/SAP Material pairs. It must not be used as an instance-level join.

## Stable catalog rules

### WC_SAP_PART_MATERIAL — `RELATED_PRODUCT_RECORD`

The project-assumption rule connects a Windchill Part to an SAP Material. Part and Material identifiers remain distinct. It supports one-to-many resolution, but target resolution is permitted only through validated explicit non-graph mapping evidence. Identifier-string equality and fuzzy matching are prohibited.

### WC_SAP_PREFERRED_PRODUCT_CONTEXT

`preferredProductId` can supply supporting product context. It is context-only and not join-eligible until source authority, population, uniqueness, and cardinality rules are verified.

### WC_SAP_PART_TO_STOCK

This source-authoritative path uses explicit non-graph mapping evidence to resolve a Windchill Part to an SAP Material and then retrieve SAP stock records. SAP supplies stock quantities, plants, units, currency, freshness, and technical record metadata. Windchill does not contain a mapped stock record, and stock values must not be inferred from Windchill fields.

### WC_CHANGE_TO_SAP_MOVEMENT

This non-causal path follows a Change Notice's `affectedParts` to Windchill Parts, explicit Part-to-Material mapping evidence, SAP Materials, and SAP material movements. SAP supplies movement identifiers, types, posting dates, quantity/value deltas, units, and currencies. A later posting date or descriptive match does not prove that a Change Notice caused a movement.

### WC_SAP_MATERIAL_TYPE_TAXONOMY

This mapping-required rule compares Windchill product view/material composition context with SAP material type only through a governed taxonomy mapping. Raw or similar values must not be treated as equal; resolution is unavailable without an approved mapping.
