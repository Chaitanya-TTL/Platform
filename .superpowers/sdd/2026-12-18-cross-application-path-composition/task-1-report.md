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

## Fix Round — 2026-12-18

### Fixes

- Replaced the cross-pair relationship trigger's legacy broad term set with a pair-specific relationship/link/connection intent.
- Added explicit negative handling for `compare`, `cause`, `prove`, and `share` so those terms do not broaden pair workloads.
- Allowed an explicitly named Windchill bridge when exactly two supported endpoint applications remain (Configit/SAP, Configit/Codebeamer, or SAP/Codebeamer).
- Added an overload path that combines endpoint applications from the question and `RequestedSourceApplications`, including requests where the question itself names no applications.
- Preserved mixed relationship-plus-structured-fact handling and existing one-hop behavior.

### Covering Tests

- Added false-positive coverage for compare, cause, prove, and share wording.
- Added explicit Windchill bridge coverage for Configit-SAP, Configit-Codebeamer, and SAP-Codebeamer endpoint pairs.
- Added `RequestedSourceApplications` coverage for Configit-SAP, Configit-Codebeamer, and SAP-Codebeamer when the question names no endpoint applications.
- Retained the existing mixed-fact and supported-pair assertions in `QuestionPlanningTests`.

### Exact Command

```powershell
$env:DOTNET_ROLL_FORWARD='Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~QuestionPlanningTests" --logger "console;verbosity=minimal"
```

### Output

```text
Passed!  - Failed:     0, Passed:   132, Skipped:     0, Total: 132, Duration: 3 s
```

## Fix Round 2 — 2026-12-18

### Fix

- Reject cross-application relationship workload classification when `RequestedSourceApplications` includes an application outside the supported endpoint pair and optional Windchill bridge. Explicit Teamcenter mentions in question text remain rejected.

### Covering Tests

- Added a negative relationship-only SAP/Configit request whose `RequestedSourceApplications` also includes Teamcenter.
- Added positive coverage for SAP/Configit with Windchill as the only additional requested application.

### Exact Command

```powershell
$env:DOTNET_ROLL_FORWARD='Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~QuestionPlanningTests" --logger "console;verbosity=minimal"
```

### Output

```text
Passed!  - Failed:     0, Passed:   134, Skipped:     0, Total: 134, Duration: 3 s
```

The regression test failed before the resolver fix and passed afterward. Existing NU1507 package-source mapping warnings remain.
