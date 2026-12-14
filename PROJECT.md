# Project: AutoCAD & Civil 3D MCP Server Optimization

## Architecture
- **In-Process C# HTTP Bridge**: `AT_McpBridgeServer` (`partial class`) in `Civil3D_Tools` (`MyFirstProject/Acad Tool/38.AT_KhoiDongMcpBridge.cs` + `38.AT_McpBridge_*.cs` + `MyFirstProject/Shared/Mcp/*.cs`). Runs `HttpListener` on `http://127.0.0.1:18888`. Validates Host/Origin/Pairing Token, classifies risk via `McpBridgePolicy`, serializes requests FIFO via `McpRequestGate`, marshals to the AutoCAD Main UI Thread via `Control.Invoke`, locks documents via `doc.LockDocument()`, and executes database transactions with `OpenMode.ForWrite` or `OpenMode.ForRead`.
- **External Python MCP Server** *(external, untouched outside workspace)*: `C:\Dropbox\0.AI AGENT\11.Autocad Drawing\autocad_mcp_server.py`. Exposes MCP tools over stdio to Antigravity and communicates with the C# bridge via HTTP JSON payloads.
- **Tool Schemas** *(external, untouched outside workspace)*: `C:\Users\hoang\.gemini\antigravity\mcp\autocad-mcp\*.json`. Defines tool parameters and contracts for Antigravity.
- **Build Infrastructure**: `BuildProject.ps1` (`-LowMemory`) targeting .NET 10 (`net10.0-windows`, `x64`), compiling output to `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\{ProjectName}\bin\{Config}\`.

## Feature Inventory
| # | Feature | Description | Milestone | Source |
|---|---------|-------------|-----------|--------|
| 1 | Multi-Document Selection (R1) | All MCP tools target active document by default; accept `document_id` / `document_name` (and `expected_document_id` / `expected_revision` guards) without silent hijacking | M1 | ORIGINAL_REQUEST §R1 |
| 2 | Output Pagination & Filtering (R2) | `civil3d_inspect` and C# `/civil` support `summary_only`, `entity_type` filtering, `target_name`, `max_items`, and `page` / `page_size` pagination via `McpBridgeContractCore` | M1 | ORIGINAL_REQUEST §R2 |
| 3 | ModelSpace Civil 3D & Table Inspection (R3) | `InspectModelSpace` and `autocad_inspect_drawing` detect Civil 3D entities (Parcels, Alignments, Surfaces, Corridors, Tables) in ModelSpace | M2 | ORIGINAL_REQUEST §R3 |
| 4 | Rich Parcel & Segment Extraction (R3) | Extract Parcel `Area`, `Perimeter2d`, `Centroid`, `BoundingBox`, `TaxId`, `SiteId`, `StyleId`, `StyleName`, and `ParcelSegment` info | M2 | ORIGINAL_REQUEST §R3 |
| 5 | Clean Native Table Drawing (R4) | Create native `AcDbTable` entities (`CreateNativeTable`) with `SuppressRegenerateTable` batching, formula detection, and blank `DBText` guard | M3 | ORIGINAL_REQUEST §R4 |
| 6 | Preview Framing & Table Bounds (R4) | Include `TABLE` bounds in `InspectModelSpace` & `/export-pdf` / preview rendering (Python preview framing resides in external server) | M3 | ORIGINAL_REQUEST §R4 |
| 7 | Property Set Definition & Value MCP Tools (R6) | List Property Set Definitions; read, attach, set manual values, and import from template via `/propsets` & `38.AT_McpBridge_PropertySets.cs` | M4 | ORIGINAL_REQUEST §R6 |
| 8 | AEC Schedule Table MCP Tools (R6) | List Schedule Table Styles & existing tables, insert `AEC_SCHEDULE_TABLE`, and trigger updates via `/table` / `/propsets` & `38.AT_McpBridge_ScheduleTables.cs` | M4 | ORIGINAL_REQUEST §R6 |
| 9 | .NET 10 Build Compliance & Modular Split (R5) | 0-error `BuildProject.ps1 -LowMemory` build + endpoint-scoped `38.AT_McpBridge_*.cs` split and pure C# `McpBridgeContractCore` tests | M5 | ORIGINAL_REQUEST §R5 |
| 10 | Non-Destructive Live E2E Verification (R5) | Execute live tests only in scratch drawing (`acad.Documents.Add()`, `doc.Close(false)`) without mutating production DWGs | M5 | ORIGINAL_REQUEST §R5 |

## Milestones
| # | Name | Scope | Dependencies | Status |
|---|------|-------|-------------|--------|
| M1 | Multi-Doc Context & Output Pagination | R1 & R2: Document resolution (`McpDocumentTracker` / `McpNameResolver`), `summary_only`, filtering, pagination | none | DONE |
| M2 | Civil 3D & Parcel Entity Inspection | R3: ModelSpace inspection for Civil 3D objects/Tables, enriched Parcel geometry/statistics (`38.AT_McpBridge_CivilInspection*.cs`) | M1 | DONE |
| M3 | Native Table Drawing & Preview Framing | R4: Native `AcDbTable` creation (`38.AT_McpBridge_NativeTable.cs`), `McpBridgeContractCore.ValidateTableRequestSpec`, blank text guard; external Python framing untouched outside workspace | M1 | DONE (C# bridge) |
| M4 | Property Set & AEC Schedule Table Tools | R6: Property Set & Schedule Table endpoints (`38.AT_McpBridge_PropertySets.cs`, `38.AT_McpBridge_ScheduleTables.cs`) + `McpBridgeContractCore` specs | M1, M2 | DONE (C# bridge) |
| M5 | Build Compliance, Split Hardening & E2E Verification | R5: Endpoint-scoped split (`<= 800` lines/file), `McpBridgeContractChecks` offline suite, `BuildProject.ps1 -LowMemory` (`0 Error(s)`); live AutoCAD E2E pending live CAD host | M1, M2, M3, M4 | OFFLINE_VERIFIED (live CAD E2E pending host) |

## Interface Contracts

### 1. Document Targeting & Context Resolution
- Parameters: `document_id: Optional[str] = None`, `document_name: Optional[str] = None`, `expected_document_id: Optional[str] = None`, `expected_revision: Optional[int] = None`
- JSON Payload: `{"document_name": "...", "document_id": "...", ...}`
- C# Resolution (`ResolveTargetDocument` in `38.AT_KhoiDongMcpBridge.cs` & `McpDocumentTracker` in `38.AT_McpBridge_SafetyAndDispatch.cs`):
  - If `document_id` is specified: resolve exact open drawing by `DocumentId`, or return `404 not_found`.
  - Else if `string.IsNullOrWhiteSpace(document_name)`: target `Application.DocumentManager.MdiActiveDocument`. Never hijack to another drawing.
  - Else: resolve via `McpNameResolver.Resolve` (`fullPath` -> exact file name, case-insensitive). Return `409 ambiguous_document` on duplicate matches or `404 not_found` when missing.
  - Mutations honor `expected_document_id` / `expected_revision` (`409 document_changed` / `409 stale_revision` with `nothing_ran: true`).

### 2. Civil 3D Inspection Contract (`/civil` & `civil3d_inspect`)
- Parameters (validated & clamped via `McpBridgeContractCore.ParseCivilInspectOptions`):
  - `document_name: Optional[str] = None`
  - `action: str = "inspect_all"` (`"inspect_all"`, `"summary"`, `"alignments"`, `"surfaces"`, `"corridors"`, `"parcels"`, `"pipe_networks"`)
  - `summary_only: bool = False` (When true, returns counts, names, styles, lengths, and basic bounds; omits PVI coordinates and sample line lists)
  - `entity_type: Optional[str] = None` (Filter by specific type, e.g. `"parcels"`, `"alignments"`, `"surfaces"`, default `"all"`)
  - `target_name: Optional[str] = None` (Filter by entity name)
  - `max_items: int = 200` (clamped to `[1, 5000]`)
  - `page: int = 1` (`>= 1`), `page_size: int = 50` (clamped to `[1, 500]`)

### 3. ModelSpace Drawing Inspection Contract (`/inspect` & `autocad_inspect_drawing`)
- Added entity types in JSON response:
  - `TABLE`: `{ "handle": "...", "position": [X, Y, Z], "width": W, "height": H, "rows": R, "columns": C }`
  - `CIVIL_PARCEL`: `{ "handle": "...", "name": "...", "number": N, "area_m2": A, "perimeter_m": P, "site": "...", "style": "...", "bounding_box": [minX, minY, maxX, maxY], "centroid": [cX, cY] }`
  - `CIVIL_ALIGNMENT`: `{ "handle": "...", "name": "...", "length": L, "style": "..." }`
  - `CIVIL_SURFACE`: `{ "handle": "...", "name": "...", "type": "TIN", "style": "..." }`
  - `CIVIL_CORRIDOR`: `{ "handle": "...", "name": "...", "style": "..." }`

### 4. Table Drawing Contract (`/table` or `/draw` & `autocad_draw_table`)
- Payload:
  ```json
  {
    "document_name": null,
    "position": [X, Y, Z],
    "title": "Title String",
    "headers": ["Col 1", "Col 2", ...],
    "rows": [["val1", "val2"], ...],
    "column_widths": [W1, W2, ...],
    "row_height": 8.0,
    "text_height": 2.5,
    "table_style": "Standard",
    "layer": "BANG_THONG_KE"
  }
  ```
- C# validates specs via `McpBridgeContractCore.ValidateTableRequestSpec`, creates a single `Autodesk.AutoCAD.DatabaseServices.Table` (`ATable`), batches cell writes inside `SuppressRegenerateTable(true)` / `try..finally`, detects `=` formulas without creating blank `DBText` entities, and commits transaction.
- Returns `{ "status": "success", "handle": "...", "width": W, "height": H, "bounding_box": [minX, minY, maxX, maxY] }`.

### 5. Property Set & Schedule Table Contract (`/propsets`, `/table`, `/property_sets`, `/schedule_tables`)
- Endpoints in C# (`38.AT_McpBridge_PropertySets.cs`, `38.AT_McpBridge_ScheduleTables.cs`, `38.AT_McpBridge_TableAndPropertySets.cs`) and external Python tools:
  - `property_set_list(document_name=None)`: Lists all definitions in `AEC_PROPERTY_SET_DEFS`.
  - `property_set_read(handles=None, object_types=None, layer=None, property_set_name=None, document_name=None)`: Reads property values attached to matching entities (`McpBridgeContractCore.ValidateHandleHex`).
  - `property_set_attach(handles, property_set_name, values={}, document_name=None)`: Attaches property set and writes manual property values (supports `per_handle_values` via `ValidatePropertySetActionSpec`).
  - `property_set_import(source_drawing_path, property_set_names=[], schedule_table_styles=[], document_name=None)`: Imports definition objects from source drawing.
  - `schedule_table_list(document_name=None)`: Lists Schedule Table Styles and existing `AEC_SCHEDULE_TABLE` entities.
  - `schedule_table_insert(style_name, position, selection_handles=[], document_name=None)`: Inserts a schedule table entity (validated via `ValidateScheduleTableInsertSpec`).
  - `schedule_table_update(handle=None, document_name=None)`: Triggers recalculation/update of schedule tables.

### 6. HTTP Endpoints & Envelope
- Supported C# HTTP routes: `/health`, `/operation`, `/status`, `/inspect`, `/civil`, `/clear`, `/draw`, `/lisp`, `/reload`, `/manage`, `/table`, `/propsets`, `/bulk`, `/export-pdf`, `/assistant/*`.
- Typed error envelope: `{ "status": "error", "error_code": "...", "message": "...", "build_id": "...", "bridge_version": "...", "nothing_ran": true/false }`, with sensitive auth/token fields redacted via `McpBridgeContractCore.RedactSensitiveFieldsForLog`.

## Code Layout

### In-Repo C# MCP Bridge (`MyFirstProject/Acad Tool/`)
- `38.AT_KhoiDongMcpBridge.cs`: Command `[CommandMethod("AT_Khoi_Dong_Mcp_Bridge")]`, `[LispFunction("AT_MCP_START")]`, `HttpListener` lifecycle, document targeting, request authentication, and route dispatch.
- `38.AT_McpBridge_SafetyAndDispatch.cs`: `McpDocumentState`, `McpDocumentTracker`, `McpDispatchOptions`, FIFO `McpRequestGate` execution, `Undo` command context, `/health` & `/operation`.
- `38.AT_McpBridge_JsonAndHttpHelpers.cs`: Typed JSON accessors, diagnostic redaction (`SanitizeDiagnosticForLog`), error/JSON HTTP response writers.
- `38.AT_McpBridge_StatusAndManage.cs`: `/status`, `/manage`, `/reload`, `/clear` lifecycle handlers.
- `38.AT_McpBridge_DrawAndInspect.cs`: `/draw` and `/inspect` ModelSpace inspection & primitive drawing.
- `38.AT_McpBridge_CivilInspection.cs`: `/civil` inspection orchestration (`InspectAllCivil3DData` + pagination).
- `38.AT_McpBridge_CivilInspectionHelpers.cs`: Per-domain inspection helpers (Alignments, Surfaces, Corridors, Parcels, PipeNetworks, CogoPoints, Assemblies).
- `38.AT_McpBridge_CivilMutations.cs`: Civil 3D mutation handlers.
- `38.AT_McpBridge_CivilNativeCreate.cs`: Native Civil 3D object creation handlers.
- `38.AT_McpBridge_CivilCorridorOps.cs`: Corridor operation handlers.
- `38.AT_McpBridge_NativeTable.cs`: Native `AcDbTable` creation & `DrawStakeTableInModelSpace`.
- `38.AT_McpBridge_PropertySets.cs`: Property Set list/read/attach/import handlers.
- `38.AT_McpBridge_ScheduleTables.cs`: AEC Schedule Table list/insert/update handlers.
- `38.AT_McpBridge_TableAndPropertySets.cs`: Shared Table & PropertySet dispatch/helpers.
- `38.AT_McpBridge_BulkAndQa.cs`: `/bulk` batch operations & QA checks.
- `38.AT_McpBridge_PdfAndCogoCsv.cs`: `/export-pdf` & COGO CSV import/export handlers.
- `38.AT_McpBridge_RoadPlans.cs`: Road plan & horizontal/vertical helper endpoints.
- `38.AT_McpBridge_AssistantContext.cs`: `/assistant/*` bridge context endpoints.

### Pure C# MCP Core (`MyFirstProject/Shared/Mcp/`)
- `McpBridgeContractCore.cs`: Pure .NET contract validation (`ParseCivilInspectOptions`, `ValidateTableRequestSpec`, `ValidateHandleHex`, `ValidatePropertySetActionSpec`, `ValidateScheduleTableInsertSpec`, `RedactSensitiveFieldsForLog`).
- `McpBridgePolicy.cs`, `McpRequestGate.cs`, `McpOperationJournal.cs`, `McpNameResolver.cs`, `McpFilePolicy.cs`, `McpQueryAndFilterCore.cs`, `McpCivilEngineeringCore.cs`, `McpCogoCsvCore.cs`, `McpDimensionTruthCore.cs`.

### External Components (Outside Workspace — Untouched)
- `C:\Dropbox\0.AI AGENT\11.Autocad Drawing\autocad_mcp_server.py`: Python MCP server tools, request routing, preview rendering.
- `C:\Users\hoang\.gemini\antigravity\mcp\autocad-mcp\`: JSON schemas defining MCP tools.

### Build Script
- `BuildProject.ps1`: Solution compilation (`-LowMemory` supported) and hot-reload packaging.
