# Test Infrastructure: Offline & Live AutoCAD / Civil 3D Verification

## Test Philosophy & Two-Tier Architecture
1. **Offline Verification Tier (No AutoCAD Process Required)**:
   - Deterministic, repeatable checks running on .NET 10 / PowerShell / Git without launching AutoCAD or modifying DWG files.
   - All `.NET` test projects build into `$env:TEMP\TeamworkTestBuild\` via `"-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\"` so no build artifacts pollute the repository.
   - Covers source encoding, command catalog parity, MCP bridge contracts & safety, WinForms/WPF UI & accessibility, pure geometry/algorithm cores, and synthetic scaling benchmarks.
2. **Live CAD Verification Tier (Opaque-Box & Non-Destructive)**:
   - Executes against a live AutoCAD Civil 3D 2027 session via the in-process HTTP bridge (`http://127.0.0.1:18888`) and external MCP tools when a live host is available.
   - All mutating actions (drawing tables, primitives, inserting schedule tables, Civil 3D corridor/surface/sample line edits) MUST execute in a temporary scratch drawing (`acad.Documents.Add()`) and discard without saving (`doc.Close(false)`).
   - **Critical safety rule**: NEVER mutate or save `C3D-GT-2024.dwg` or any existing production drawing.

---

## Tier A — Offline Test Suites (`tests/`)

### A1. Source, Encoding & Git Hygiene Checks
| Suite | Type | Scope | Command |
|---|---|---|---|
| `git diff --check` | Git CLI | Whitespace errors & conflict markers | `git diff --check` |
| `tests/SourceEncodingChecks` | PowerShell | Valid UTF-8 (no damage / no `U+FFFD`) on `.cs/.csproj/.resx/.json/.ps1`, Vietnamese lookup literals in `06.ProfileAndProfileView.cs`, and strict UTF-8 no-BOM + zero `U+FFFD` on `docs/**/*.md` & `MyFirstProject/Documentation/**/*.md` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\SourceEncodingChecks\RunChecks.ps1` |
| `tests/ClipRecoveryChecks` | PowerShell | Extracts 10 production static methods across `MyFirstProject/Acad Tool/34.AT_Clip3dSolid*.cs` and verifies solid/surface clip recovery invariants | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ClipRecoveryChecks\RunChecks.ps1` |

### A2. Pure .NET / WinForms / WPF Offline Suites
Run with:
```powershell
$dotnet = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$outRoot = "$env:TEMP\TeamworkTestBuild\"
```

| Suite | Project Path | Scope | Extra Args |
|---|---|---|---|
| `CommandCatalogChecks` | `tests\CommandCatalogChecks\CommandCatalogChecks.csproj` | Scans `[CommandMethod]` across all 3 projects (0 duplicates), verifies 1:1 parity between `ToolPaletteDataReader` & `ToolPalette.json` (UTF-8 no-BOM), prefix-to-group rules, `NewCommand.ps1` hardening | `—` |
| `McpBridgeSafetyChecks` | `tests\McpBridgeSafetyChecks\McpBridgeSafetyChecks.csproj` | Policy/risk classification, FIFO `McpRequestGate`, `McpOperationJournal`, `McpNameResolver`, `McpFilePolicy`, `McpQueryAndFilterCore`, `McpCivilEngineeringCore`, `McpCogoCsvCore`, `McpDimensionTruthCore`, `McpBridgeContractCore` boundary & redaction contracts | `—` |
| `WinFormsUiChecks` | `tests\WinFormsUiChecks\WinFormsUiChecks.csproj` | STA-thread `FormBuilder` / `FieldGroup` / `WaitCursor` / `ToolTip` disposal runtime checks + static UI/persistence/accessibility audit across standardized hotspot forms | `—` |
| `PerformanceBenchmarkChecks` | `tests\PerformanceBenchmarkChecks\PerformanceBenchmarkChecks.csproj` | Synthetic N=1,000 vs N=10,000 sub-quadratic scaling benchmarks & source-invariant checks (`SuppressRegenerateTable` try/finally pairing, no full-ModelSpace scan in refactored services) | `—` |
| `PaletteChecks` | `tests\PaletteChecks\PaletteChecks.csproj` | Production WPF `ToolPaletteControl` regression checks, Vietnamese search, category ordering, scope filters, reload invalidation, optional `--benchmark` & `--snapshot` | `—` |
| `AssistantChecks` | `tests\AssistantChecks\AssistantChecks.csproj` | Pure .NET assistant logic, JSON/routing/intent safety checks | `—` |
| `AssistantUiChecks` | `tests\AssistantUiChecks\AssistantUiChecks.csproj` | Assistant WPF/WinForms UI checks (outputs UI snapshot artifacts into temp directory) | `-- "$env:TEMP\TeamworkTestBuild\ui"` |
| `SampleLineMergeChecks` | `tests\SampleLineMergeChecks\SampleLineMergeChecks.csproj` | `CTS_Gop_Nhom_Coc` snapshot & merge planning checks | `—` |
| `SampleLineMoveChecks` | `tests\SampleLineMoveChecks\SampleLineMoveChecks.csproj` | `CTS_Dich_Chuyen_Coc` pure arithmetic & source-contract checks | `—` |
| `ProfileSamplingChecks` | `tests\ProfileSamplingChecks\ProfileSamplingChecks.csproj` | Profile sampling & elevation interpolation checks | `—` |
| `PropertySetCompareChecks` | `tests\PropertySetCompareChecks\PropertySetCompareChecks.csproj` | `AT_Kiem_Tra_Property_Set_Giong_Nhau` core comparison logic | `—` |
| `CutFillSolidChecks` | `tests\CutFillSolidChecks\CutFillSolidChecks.csproj` | `CTT_Tao_Khoi_Dao_Dap_3D_Solid` core geometry & volume calculation checks | `—` |
| `SolidUnionChecks` | `tests\SolidUnionChecks\SolidUnionChecks.csproj` | `AT_Gop_3D_Solid` pure union/grouping core checks | `—` |
| `RuntimeSafetyChecks` | `tests\RuntimeSafetyChecks\RuntimeSafetyChecks.csproj` | `MyFirstProject.Shared.Geometry` null/boundary/numeric safety checks | `—` |
| `TextContentChecks` | `tests\TextContentChecks\TextContentChecks.csproj` | `AT_Copy_Noi_Dung_Text` pure filtering & source-contract checks | `—` |
| `CatalogChecks` | `tests\CatalogChecks\CatalogChecks.csproj` | Subassembly catalog parser checks *(optional offline suite requiring local Civil 3D 2027 `enu` disk path)* | `-- "C:\ProgramData\Autodesk\C3D 2027\enu" "$env:TEMP\TeamworkTestBuild\cat"` |

Standard invocation pattern for any `.csproj` suite above:
```powershell
& $dotnet run --project tests\<Suite>\<Suite>.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
```

---

## Tier B — Live AutoCAD / Civil 3D Verification Matrix (Requires Running CAD Host)

| # | Feature | Source | Tier 1 (Unit/Contract) | Tier 2 (Boundary/Edge) | Tier 3 (Cross-Feature) | Tier 4 (Real-World) |
|---|---|---|---|---|---|---|
| 1 | Multi-Doc Selection (R1) | ORIGINAL_REQUEST §R1 | Active & explicit name (`McpNameResolver`) | Non-existent / ambiguous drawing, case-insensitivity | Draw in Doc B while Doc A active | Switch between open drawings |
| 2 | Output Pagination & Filtering (R2) | ORIGINAL_REQUEST §R2 | `summary_only` & `ParseCivilInspectOptions` | Empty drawing, `page`/`page_size`/`max_items` bounds | Pagination with `entity_type` | Large model token budget control |
| 3 | ModelSpace Civil 3D & Table Inspection (R3) | ORIGINAL_REQUEST §R3 | Detect Parcels, Surfaces, Tables | Zero entities, mixed entities | Inspect after drawing table | Read-only live inspection |
| 4 | Rich Parcel & Segment Extraction (R3) | ORIGINAL_REQUEST §R3 | Area, Perimeter, Centroid, BBox | Parcels with no style, complex loops | Parcels with Property Sets | Live site parcel inspection |
| 5 | Clean Native Table Drawing (R4) | ORIGINAL_REQUEST §R4 | Native `AcDbTable` & `ValidateTableRequestSpec` | Blank cells, zero rows, large tables | Table with preview export | Draw parcel summary table |
| 6 | Preview Framing & Table Bounds (R4) | ORIGINAL_REQUEST §R4 | Table bbox calculated | Table at `[0,0]` in UTM drawing | Preview includes table (external Python server) | Tight visual framing PNG |
| 7 | Property Set Definition & Values (R6) | ORIGINAL_REQUEST §R6 | List defs, read values, attach, `ValidatePropertySetActionSpec` | Missing def, invalid handle (`ValidateHandleHex`) | Attach to parcels + read back | Classification in scratch DWG |
| 8 | AEC Schedule Table Tools (R6) | ORIGINAL_REQUEST §R6 | List styles, insert table, update, `ValidateScheduleTableInsertSpec` | Style not found, empty target set | Insert for classified parcels | Live schedule table generation |
| 9 | .NET 10 Build Compliance (R5) | ORIGINAL_REQUEST §R5 | `BuildProject.ps1 -LowMemory` (`0 Error(s)`) | Rebuild cleanliness | Assembly timestamp / `build_id` | Production DLL build check |
| 10 | Non-Destructive Live Verification (R5) | ORIGINAL_REQUEST §R5 | Scratch drawing creation | `Close(false)` without saving | Zero dirty flags on user drawings | Live verification on scratch DWG |
