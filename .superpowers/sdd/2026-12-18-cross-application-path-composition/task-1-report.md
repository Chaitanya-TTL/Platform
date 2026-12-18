# Task 1 Report: Plan Supported Cross-Application Relationship Workloads

## Status

Completed.

## Implementation

- Added supported pair recognition for Configit-SAP, Configit-Codebeamer, and SAP-Codebeamer in either application order.
- Added Windchill bridge inclusion and pair-specific minimum identity fields to the existing field/application resolver.
- Added relationship workload planning with `RequiresRelationshipTraversal` for supported relationship-only pair questions.
- Preserved unsupported pairs and application co-mentions on their existing workloads.
- Kept mixed relationship-plus-structured-fact requests on the exact structured fact path.
- Left existing one-hop and unrelated workload behavior unchanged.

## TDD

- Added 12 positive planner cases: broad and exact-identifier forms for all three pairs in both application orders.
- Added negative cases for application co-mention, unsupported Teamcenter pairing, and mixed relationship-plus-SAP-stock fact requests.
- Confirmed the positive cases failed before implementation.
- Ran the focused `QuestionPlanningTests` suite after implementation.

## Verification

- Focused test: 121 passed, 0 failed.
- The test process required `DOTNET_ROLL_FORWARD=Major` because the workspace targets .NET 9 while only .NET 8 and 10 runtimes are currently installed.
- Existing NuGet source-mapping warnings remain; no task-related package or dependency changes were made.

## Files Changed

- `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

## Concerns

- None for the requested Task 1 scope. Frontend Responses-v1 and other pre-existing workspace edits were not modified.
