from types import SimpleNamespace
import pytest
from codebeamer_extractor.enrichment import CodebeamerEnrichmentService
from codebeamer_extractor.models import AttachmentsResponse, RelationsResponse, TrackerItem

class FakeClient:
    async def get_item(self, item_id): return TrackerItem(id=item_id, name="Dynamic requirement")
    async def get_relations(self, item_id): return RelationsResponse(itemId={"id": item_id}, itemCount=0, isLastPage=True)
    async def get_attachments(self, item_id): return AttachmentsResponse(total=0, attachments=[])

class FakeClientWithReferenceUris(FakeClient):
    async def get_relations(self, item_id):
        return RelationsResponse.model_validate({
            "itemId": {"id": item_id},
            "itemCount": 1,
            "isLastPage": True,
            "oslcTraceLinkTargetUris": ["https://windchill.example/part/42"],
            "externalReferences": ["https://windchill.example/part/42?revision=A%2Fb"],
        })

@pytest.mark.asyncio
async def test_enrichment_marks_loaded_empty_collections():
    value = await CodebeamerEnrichmentService(FakeClient()).enrich(42)
    assert value.contractVersion == "2.0"
    assert value.status == "complete"
    assert value.item.status == "loaded"
    assert value.relations.status == "loaded-empty"
    assert value.attachments.status == "loaded-empty"

@pytest.mark.asyncio
async def test_enrichment_honours_not_requested():
    value = await CodebeamerEnrichmentService(FakeClient()).enrich(42, include_relations=False, include_attachments=False)
    assert value.relations.status == "not-requested"
    assert value.attachments.status == "not-requested"

@pytest.mark.asyncio
async def test_enrichment_preserves_reference_uri_fields():
    value = await CodebeamerEnrichmentService(FakeClientWithReferenceUris()).enrich(42)
    references = value.relations.data.model_dump()
    assert references["oslcTraceLinkTargetUris"] == ["https://windchill.example/part/42"]
    assert references["externalReferences"] == ["https://windchill.example/part/42?revision=A%2Fb"]
