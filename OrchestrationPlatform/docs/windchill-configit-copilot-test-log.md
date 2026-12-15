# Windchill → Configit Copilot replay log

## Run metadata

- Investigation: `lattice-3285c5d7-5827-400e-9fbe-5a945c1d33bd`
  (`steering`, revision 3)
- Servers: started from this checkout; frontend `http://localhost:3000`,
  API `http://localhost:5212`
- Readiness: frontend Lattice page HTTP 200; API Swagger HTTP 200
- Frontend process ID: `84760`; API process ID: `172716`
- Evaluation suite: [question set](./windchill-configit-copilot-question-set.md)
- Replay method: one new Copilot conversation per question to avoid
  conversation-history contamination; elapsed time runs from submit through a
  completed `/run` response and non-empty final answer article
- Latency target: under 20 seconds from submit to final rendered answer;
  no timeout changes are being used as a substitute for pipeline optimization

## Initial easy replay (historical)

Record browser elapsed time from submit through final render. Correlate each
case with runtime traces by request/trace ID. Record the resolution state,
requested fields, candidate/fact counts, missing-field coverage, citation
counts, and stage durations. Do not copy source values or prompt/answer
payloads into default runtime logs.

| Case | Copilot response / disposition | Quality | Browser elapsed | Correlated runtime result / notes |
|---|---|---|---:|---|
| E1 | “No authoritative Configit candidate facts were supplied for the requested fields. Not supplied: Expression. No individual Windchill Part-to-Configit assignment is verified; the approved mappings are field-level only.” / Answer | **Unsatisfactory**: requested rule expression and citations were absent. | 19,771 ms | HTTP 200; request `8a6da4a4-a465-432a-88c6-1a363b916154`, trace `067b9cc03fcb5c6675a7f7334112b21b`, snapshot 3. Plan selected the pair but had 0 linked IDs and 0 exact identifiers; retrieval returned 0 facts and resolution `unresolved` (0 targets/candidates); context marked the requested expression missing. A fallback retrieved 165 source passages. |
| E2 | Pending | Pending | Pending | Pending |
| E3 | Pending | Pending | Pending | Pending |
| E4 | Pending | Pending | Pending | Pending |
| E5 | Pending | Pending | Pending | Pending |
| E6 | Pending | Pending | Pending | Pending |
| E7 | Pending | Pending | Pending | Pending |
| E8 | Pending | Pending | Pending | Pending |
| E9 | Pending | Pending | Pending | Pending |
| E10 | Pending | Pending | Pending | Pending |

## Easy replay rerun (2026-12-10)

All ten questions were sent in fresh conversations against the current running
build. Elapsed time includes the completed `/run` response and non-empty
rendered answer. All requests returned HTTP 200; no timeout settings changed.

| Case | Copilot response / disposition | Quality | Browser elapsed | Correlated runtime result / notes |
|---|---|---|---:|---|
| E1 | Expressions for Configit candidates 2–5; field-wiring caveat retained. | Pass; all four values returned and evidence panel shows each expression with its candidate identifier. | 2,904 ms | Request `d4870215-6eb7-4cd4-814a-760a4d0ce40c`, trace `f654dac81e5bef72a14226152be34057`; resolution `assumed`, 11 candidates; 8 facts; requested/missing fields 1/0; retrieval 2,151 ms; no model invocation. |
| E2 | Rule descriptions marked not supplied for candidates 2–5; candidates retained. | Pass; missing values are explicit. | 2,795 ms | Request `2ece3a29-1146-43ed-806f-57ab2b9b67db`, trace `c165b0423c9417d4d10b79e4a2cc633e`; resolution `assumed`, 11 candidates; 4 facts; requested/missing fields 1/1; retrieval 2,160 ms; no model invocation. |
| E3 | `true` enabled value reported for candidates 2–5. | Pass; exact values preserved. | 754 ms | Request `2c8fd4af-9e2a-4222-80ed-b0795a257989`, trace `8859c146a21a80544f66a4f4fa63aa6a`; resolution `assumed`, 11 candidates; 8 facts; requested/missing fields 1/0; retrieval 122 ms; no model invocation. |
| E4 | No authoritative feature-description facts supplied; absence stated without inventing a value. | Pass; no unsupported description or Part assignment. | 1,159 ms | Request `069f1240-219c-4dff-abb1-fbf70641c1df`, trace `6f2fda372178deae4210f56874d622bd`; resolution `assumed`, 11 candidates; 0 facts; requested/missing fields 1/1; retrieval 182 ms; no model invocation. The 10 compiler rejections were unrelated Windchill digests, not Configit facts. |
| E5 | Family codes 2–5 returned. | Pass; all supplied codes retained. | 939 ms | Request `f7fe01c2-673d-42b0-b39b-7326aacf27e6`, trace `62dfe9e4fc7182f0b605d2c7408edd0b`; resolution `assumed`, 11 candidates; 4 facts; requested/missing fields 1/0; retrieval 173 ms; no model invocation. |
| E6 | Attribute-led routing returned the same four expressions as E1. | Pass; application names were not required and the assignment caveat remained. | 2,827 ms | Request `034ee512-d735-4cd5-9fde-8c7d54ed347c`, trace `51aea136945aca5e3ba0b58c493f981c`; resolution `assumed`, 11 candidates; 8 facts; requested/missing fields 1/0; retrieval 2,143 ms; no model invocation. |
| E7 | `true` enabled value reported for candidates 2–5. | Pass; attribute-led routing preserved exact values. | 723 ms | Request `b8b24d73-ef39-4231-8bc3-2cc21af45f5d`, trace `9f8b4f77af7f0293c1ff0303899c165d`; resolution `assumed`, 11 candidates; 8 facts; requested/missing fields 1/0; retrieval 127 ms; no model invocation. |
| E8 | No authoritative feature-description facts supplied; absence stated without inventing a value. | Pass; no unsupported description or Part assignment. | 1,115 ms | Request `b71d859b-2abf-4d5c-a82c-e4a60a4a929d`, trace `c01cfb627eb29a9a88598471e6e8c31a`; resolution `assumed`, 11 candidates; 0 facts; requested/missing fields 1/1; retrieval 147 ms; no model invocation. The 10 compiler rejections were unrelated Windchill digests, not Configit facts. |
| E9 | Family codes 2–5 returned. | Pass; attribute-led routing returned the supplied values. | 932 ms | Request `cb492994-9238-4752-bcb9-70c06ea7b7e2`, trace `957cb9ebf6aae44d6c39357c73b16b54`; resolution `assumed`, 11 candidates; 4 facts; requested/missing fields 1/0; retrieval 196 ms; no model invocation. |
| E10 | Native ID `305` and status `InProgress` remain on separate records; missing counterpart values are stated. | Pass; no unsupported ID/status join. Minor wording artifact: “Work-item status” is repeated because it is both the source record label and requested field label. | 950 ms | Request `ae2062f7-8e41-40ae-b5a7-06b15dad4478`, trace `ec4332ab01e18172e25e5a8e12113336`; resolution `assumed`, 11 candidates; 3 facts; requested/missing fields 2/0; retrieval 132 ms; no model invocation. Evidence-panel spot-check confirmed `305` and `InProgress` remain separate. |

Evidence-panel spot-checks on E1 and E10 exposed the exact source values and
candidate/work-item identity facts; the answer prose does not contain inline
source IDs. Completed browser responses ranged from 723 ms to 2,904 ms
(average 1,510 ms). The prior E1 failure was not reproduced: the current run
resolved the field-level candidate scope and returned all four expressions.

## Medium replay (20 questions)

The M-series explicitly names Windchill and Configit. The A-series asks about
the same attributes without naming either application. Each prompt was sent in
a fresh conversation. The browser waited for the `/run` response to finish and
for answer text to render; these are completed-response timings, not first-token
measurements. All requests returned HTTP 200. No timeout settings were changed.

| Case | Copilot response / disposition | Quality | Browser elapsed | Correlated runtime result / notes |
|---|---|---|---:|---|
| M1 | Four candidate expressions and `true` enabled values, candidates 2–5; assignment caveat retained. | Pass; evidence panel available. | 3,089 ms | Request `1a0eae54-013a-4993-8dec-ac923b82153e`; retrieval 2,192 ms; API response 2,253 ms; no model invocation. |
| M2 | Family codes 2–5 and `true` enabled values for candidates 2–5; assignment caveat retained. | Pass; all requested values present. | 1,080 ms | Request `fb5aa789-df7e-438a-a5d9-03a4ea746f09`; retrieval 183 ms; API response 250 ms; no model invocation. |
| M3 | Family codes 2–5 and expressions for candidates 2–5; assignment caveat retained. | Pass; values kept in corresponding records. | 1,183 ms | Request `d2dfaaf0-7490-4394-b3d8-8b15e261ffb2`; retrieval 194 ms; API response 264 ms; no model invocation. |
| M4 | All four expressions shown; rule descriptions explicitly marked not supplied. | Pass; no candidate filtered out. | 1,146 ms | Request `fc660790-890a-43e8-97e5-3a6001c84ef6`; retrieval 180 ms; API response 241 ms; no model invocation. |
| M5 | Family codes 2–5 retained; feature description marked not supplied. | Pass; missing description did not drop codes. | 1,108 ms | Request `76c724c7-73ff-4c8f-b85b-48bd74feb4c7`; retrieval 201 ms; API response 272 ms; no model invocation. |
| M6 | Native ID `305` and status `InProgress` shown on separate work-item records. | Pass; deliberately does not join unlinked evidence. | 989 ms | Request `c68e6ef1-c160-4838-af9f-53b771fd1a00`; retrieval 191 ms; API response 247 ms; no model invocation. |
| M7 | All four expressions and enabled values; rule descriptions marked not supplied. | Pass; no filtering of missing descriptions. | 3,022 ms | Request `06c9d58a-4c27-45e9-980d-9e9b356fc702`; retrieval 2,173 ms; API response 2,232 ms; no model invocation. |
| M8 | Per-candidate family codes, expressions, and enabled values for candidates 2–5; assignment caveat retained. | Pass; candidates remain separate. | 1,233 ms | Request `72ee7482-c808-4c59-a16a-669ec3cf4cc8`; retrieval 203 ms; API response 274 ms; no model invocation. |
| M9 | Rule descriptions and feature description marked not supplied; all four expressions retained. | Pass; coverage gaps explicit. | 1,096 ms | Request `18c8f212-47c9-4440-9a6a-4b83cf1710b1`; retrieval 183 ms; API response 245 ms; no model invocation. |
| M10 | Expressions, enabled values, and family codes for candidates 2–5; no direct Part assignment claimed. | Pass; assignment boundary explicit. | 1,270 ms | Request `cca453ad-4946-4358-87ef-35ac4d79323b`; retrieval 206 ms; API response 269 ms; no model invocation. |
| A1 | Four expressions and `true` enabled values; assignment caveat retained. | Pass; attribute-only routing selected the same evidence. | 3,025 ms | Request `0ccd1ed9-8409-4055-912b-d203393a74ff`; retrieval 2,138 ms; API response 2,203 ms; no model invocation. |
| A2 | Family codes 2–5 and matching expressions for candidates 2–5; assignment caveat retained. | Pass; no unsupported Part assignment. | 3,106 ms | Request `4cca65a7-be4b-4793-a233-e280cdb7f4b9`; retrieval 2,196 ms; API response 2,257 ms; no model invocation. |
| A3 | Four expressions and `true` enabled values; assignment caveat retained. | Pass; no false/unknown values were supplied. | 1,147 ms | Request `7b2eb357-869f-48ef-8500-d9996d893fca`; retrieval 215 ms; API response 291 ms; no model invocation. |
| A4 | All four expressions shown; each rule description marked not supplied. | Pass; no candidate filtered out. | 1,175 ms | Request `f16d29af-3888-4d32-ba39-b70d4dcc37e8`; retrieval 203 ms; API response 270 ms; no model invocation. |
| A5 | Family codes 2–5 retained; feature description marked not supplied. | Pass; missing description did not drop codes. | 1,154 ms | Request `038e5dc3-d6ec-4353-861b-878570fe46cf`; retrieval 221 ms; API response 313 ms; no model invocation. |
| A6 | Native ID `305` and status `InProgress` shown on separate work-item records. | Pass; deliberately does not join unlinked evidence. | 1,165 ms | Request `842495df-2964-45ac-9ceb-160c947d2cce`; retrieval 218 ms; API response 304 ms; no model invocation. |
| A7 | All four expressions and enabled values; rule descriptions marked not supplied. | Pass; attribute-only routing preserved gaps. | 3,187 ms | Request `e403b825-7345-4066-8ae4-d8281c10ca1a`; retrieval 2,167 ms; API response 2,246 ms; no model invocation. |
| A8 | Family codes 2–5 and expressions for candidates 2–5; assignment caveat retained. | Pass; no unsupported relationship asserted. | 1,120 ms | Request `b4afc748-6d5d-4e9c-9e82-e305852cfa43`; retrieval 190 ms; API response 254 ms; no model invocation. |
| A9 | Enabled values reported; rule descriptions marked not supplied; no unsupported joins. | Pass; requested fields remain separate. | 1,229 ms | Request `27073d4e-e1fb-4257-a4cd-835b2ba55097`; retrieval 208 ms; API response 277 ms; no model invocation. |
| A10 | Expressions, enabled values, and work-item status retained as separate record types; no direct assignment claimed. | Pass; source separation preserved. | 1,181 ms | Request `8a5c46b3-7bd8-432b-896a-f76781bb2ea1`; retrieval 190 ms; API response 271 ms; no model invocation. |

Across the M/A replay, completed browser responses ranged from 989 ms to
3,187 ms. The first request after idle in each measured batch spent about
2.1–2.2 seconds in retrieval; subsequent retrievals were about 180–234 ms.
Runtime traces show context compilation and response completion without a
model invocation. The UI exposes supporting source facts through “Open cited
evidence”; the answer prose does not include inline source identifiers.

## Results

The M1–M10 and A1–A10 medium replay is complete; all 20 completed responses
were under 20 seconds and met the expected value/gap/relationship boundaries.
The E1–E10 rerun is also complete; all ten completed responses were under
three seconds and met the requested value, missing-field, and relationship
boundaries. The original E1 failure remains recorded as historical evidence,
but did not recur on the current build. No production-code patch was warranted
by this replay; E10 has only the noted repeated-label wording artifact.
