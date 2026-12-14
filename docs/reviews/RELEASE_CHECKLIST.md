# Danh sách Kiểm tra Phát hành (Release Checklist) — Milestone M8

Tài liệu tổng hợp kết quả triển khai, biên dịch, kiểm thử offline, đo hiệu năng tổng hợp và các giới hạn đã xác minh trước khi chốt commit cục bộ trên nhánh `master`.

---

## 1. Thông tin Git & Phạm vi Thực hiện

- **Kho mã nguồn**: `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API`
- **Nhánh làm việc**: `master`
- **Commit gốc (Base Commit)**: `3f25e346185211c2d0b22e48e1bc5e3bb90365a2` (`fix(civil3d): bao ve merge nhom coc an toan`)
- **Trạng thái các Workstream**:
  - **Đã hoàn thành (Workstream 0, 3, 4, 5, 6, 7, 8)**:
    - **M0 (Workstream 0)**: Script kiểm kê baseline `scripts/Audit-RepoBaseline.ps1` và báo cáo `docs/reviews/BASELINE_REPORT.md`.
    - **M3 (Workstream 3)**: Tách `38.AT_KhoiDongMcpBridge.cs` & `38.AT_McpBridge_TableAndPropertySets.cs` thành các partial file `<= 800` dòng, chuẩn hóa lõi hợp đồng `MyFirstProject/Shared/Mcp/McpBridgeContractCore.cs` và mở rộng `tests/McpBridgeSafetyChecks/` (504 PASS).
    - **M4 (Workstream 4)**: Đồng bộ 1:1 danh mục lệnh (`ToolPaletteDataReader.cs` <-> `ToolPalette.json` UTF-8 không BOM), chuẩn hóa `NewCommand.ps1 -Register` và thêm bộ kiểm thử `tests/CommandCatalogChecks/`.
    - **M5A & M5B (Workstream 5)**: Tách cấu trúc thuần túy các file điểm nóng Civil Tool (`07.Sampleline*.cs`, `DieuChinhDuongTuNhien/*`, `17.CTSV_XuatKhoiLuongRaExcel*.cs`, `28.CTC_TaoCooridor_DuongDoThi_RePhai*.cs`, `CorridorRePhai_InputForm*.cs`) và Acad Tool (`34.AT_Clip3dSolid*.cs`, `16.AT_TextToSolid*.cs`, `TextToSolidForm.cs`), giữ nguyên 100% logic và `tests/ClipRecoveryChecks/RunChecks.ps1`.
    - **M6 (Workstream 6)**: Chuẩn hóa `MyFirstProject/Shared/*` và các form điểm nóng (`SampleLineOffsetPolylineForm`, `TextToSolidForm`, `CorridorRePhai_InputForm`, `Clip3dSolidForm`) theo chuẩn `FormBuilder`/`FieldGroup`/`PersistentState`/`StartUserInteraction`, bổ sung `tests/WinFormsUiChecks/`.
    - **M7 (Workstream 7)**: Chuẩn hóa encoding UTF-8 không BOM cho 9 file tài liệu dưới `MyFirstProject/Documentation/*.md`, mở rộng `tests/SourceEncodingChecks/RunChecks.ps1`, đồng bộ `PROJECT.md`, `README.md`, `TEST_INFRA.md`, `THONG_KE_LENH_COMMAND_METHOD.md`.
    - **M8 (Workstream 8)**: Tối ưu hiệu năng sản xuất (`SuppressRegenerateTable`, loại bỏ quét `ModelSpace` & đọc trùng lặp, cache `ObjectId -> Name`, loại bỏ trùng lặp `parcel_segments` $O(P \times S)$), bổ sung `tests/PerformanceBenchmarkChecks/` và tài liệu này.
  - **Loại trừ hoàn toàn theo yêu cầu (Workstream 1 & 2)**:
    - **Workstream 1** (`MyFirstProject/Commands/CTS/GopNhomCoc/*`): `0` thay đổi.
    - **Workstream 2** (`BuildProject.ps1`, `Directory.Build.props`, cấu trúc `<Reference>`/`<HintPath>` trong `.csproj` hiện hữu): `0` thay đổi.
  - **Thư mục `CadBuild/`**: Giữ nguyên vẹn, không xóa, không chỉnh sửa, không stage/commit.

---

## 2. Kết quả Biên dịch Plugin (`BuildProject.ps1 -LowMemory`)

- **Lệnh thực thi**:
  ```powershell
  powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1 -LowMemory
  ```
- **Mã thoát (Exit Code)**: `0` (tổng thời gian `17.80s`; riêng MSBuild `MyFirstProject`: `16.31s`)
- **Kết quả MSBuild**: `Build succeeded. 2 Warning(s), 0 Error(s)`
- **Cảnh báo môi trường offline (không chặn build)**:
  - `NU1900`: `Unable to load the service index for source https://api.nuget.org/v3/index.json.` (2 cảnh báo trên `MyFirstProject\MyFirstProject.csproj` do chạy offline không truy cập mạng).
- **Thông tin DLL đầu ra**:
  - **Đường dẫn DLL biên dịch**: `MyFirstProject/bin/Debug/Civil3D_Tools.dll` (bản build duy nhất tại Gate 1 R2: `MyFirstProject/bin/Debug/Civil3D_Tools_ppaqat0eypm.dll`)
  - **Dung lượng**: `4,517,888` bytes
  - **SHA-256**: `5DB1027EACA7EE5B9EA85FA14EC798AD97E960F50B5D417924FB03B223543034`

---

## 3. Tổng hợp Danh mục Lệnh (`[CommandMethod]` & Tool Palette)

Kiểm chứng bởi `scripts/Audit-RepoBaseline.ps1` và `tests/CommandCatalogChecks`:

- **Tổng số `[CommandMethod]` toàn solution**: **231** (0 trùng lặp)
  - `MyFirstProject`: **221** lệnh
  - `CAD_Reloader`: **9** lệnh (`NETRELOAD`, `RELOAD`, `CADRELOAD`, `NETRELOADFILE`, `RELOADFILE`, `CADRELOADFILE`, `NETRELOADUI`, `RELOADUI`, `CADRELOADUI`)
  - `NetReload`: **1** lệnh (`NRL`)
- **Đồng bộ Tool Palette**:
  - `ToolPaletteDataReader.GetDefaultCommands()`: **218** mục (0 trùng lặp)
  - `MyFirstProject/Menu form/ToolPalette.json`: **218** mục (UTF-8 không BOM, 0 trùng lặp)
  - **0 lệnh thiếu** giữa `ToolPaletteDataReader.cs` và `ToolPalette.json`; toàn bộ 218 mục đều ánh xạ tới `[CommandMethod]` thực tế trong `MyFirstProject` hoặc `CAD_Reloader` (`RELOAD`, `RELOADUI`).
  - **5 lệnh ngoại lệ được cho phép tường minh** trong `MyFirstProject` không đưa lên palette: `SHOW_PALETTE`, `HIDE_PALETTE`, `RELOAD_PALETTE`, `PALETTE_CONFIG` (alias legacy của palette) và `AT_Text_To_Solid_Step2` (lệnh nối bước nội bộ).

---

## 4. Tổng hợp Kết quả Kiểm thử Tự động Offline (Gate 1 R2)

Toàn bộ **4/4** kiểm tra Git/PowerShell và **16/16** bộ kiểm thử `.csproj` (build tách ra `$env:TEMP\TeamworkGate1_R2\`) đều đạt **Exit Code `0`**.

### 4.1. Kiểm tra Git, Baseline & Script PowerShell (4/4 PASS)

| # | Hạng mục | Lệnh chạy chính xác | Exit Code | Thời gian | Kết quả |
|---|---|---|---:|---:|---|
| 1 | `git diff --check` | `git diff --check` | `0` | `0.10s` | Sạch (`0` lỗi khoảng trắng/xung đột) |
| 2 | `Audit-RepoBaseline` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Audit-RepoBaseline.ps1` | `0` | `6.51s` | PASS (`231` lệnh, `0` trùng, `218` palette, `0` lỗi UTF-8/`U+FFFD` trên 614 file) |
| 3 | `SourceEncodingChecks` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\SourceEncodingChecks\RunChecks.ps1` | `0` | `0.43s` | `PASS: 522 UTF-8 source files; 16 UTF-8 Markdown docs; profile label and band style lookups intact.` |
| 4 | `ClipRecoveryChecks` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ClipRecoveryChecks\RunChecks.ps1` | `0` | `2.96s` | `PASS: 30 production-method regression checks using simulated CAD objects; no live CAD.` |

### 4.2. Toàn bộ 16 Bộ Kiểm thử `.csproj` Offline (16/16 PASS)

Tất cả chạy với `"-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\"` (`-c Release --no-launch-profile`):

| # | Bộ kiểm thử | Lệnh chạy chính xác | Exit Code | Thời gian | Số lượng PASS / FAIL | Ghi chú |
|---|---|---|---:|---:|---|---|
| 1 | `AssistantChecks` | `dotnet run --project tests\AssistantChecks\AssistantChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `16.43s` | `114 PASS, 0 FAIL` | 4x `NU1900` offline |
| 2 | `AssistantUiChecks` | `dotnet run --project tests\AssistantUiChecks\AssistantUiChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile -- "$env:TEMP\TeamworkGate1_R2_Ui"` | `0` | `2.60s` | `PASS` | WinForms STA, DPI 150%, 2x `CS8604` sẵn có |
| 3 | `CatalogChecks` | `dotnet run --project tests\CatalogChecks\CatalogChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile -- "C:\ProgramData\Autodesk\C3D 2027\enu" "$env:TEMP\TeamworkGate1_R2_Catalog"` | `0` | `2.14s` | `101 PASS, 0 FAIL` | 152 Subassembly, 67 PKT hợp lệ |
| 4 | `CommandCatalogChecks` | `dotnet run --project tests\CommandCatalogChecks\CommandCatalogChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `7.64s` | `51 PASS, 0 FAIL` | 2x `NU1900` offline |
| 5 | `CutFillSolidChecks` | `dotnet run --project tests\CutFillSolidChecks\CutFillSolidChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `2.24s` | `16 PASS, 0 FAIL` | Không cảnh báo |
| 6 | `McpBridgeSafetyChecks` | `dotnet run --project tests\McpBridgeSafetyChecks\McpBridgeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `2.03s` | `504 PASS, 0 FAIL` | Hợp đồng & bảo mật MCP Bridge |
| 7 | `PaletteChecks` | `dotnet run --project tests\PaletteChecks\PaletteChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `8.20s` | `26 PASS, 0 FAIL` | 2x `NU1900` offline |
| 8 | `PerformanceBenchmarkChecks` | `dotnet run --project tests\PerformanceBenchmarkChecks\PerformanceBenchmarkChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `2.02s` | `15 PASS, 0 FAIL` | 5 benchmark + 10 bất biến mã nguồn M8 |
| 9 | `ProfileSamplingChecks` | `dotnet run --project tests\ProfileSamplingChecks\ProfileSamplingChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.89s` | `13 PASS, 0 FAIL` | Không cảnh báo |
| 10 | `PropertySetCompareChecks` | `dotnet run --project tests\PropertySetCompareChecks\PropertySetCompareChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.66s` | `30 PASS, 0 FAIL` | Không cảnh báo |
| 11 | `RuntimeSafetyChecks` | `dotnet run --project tests\RuntimeSafetyChecks\RuntimeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.66s` | `604,890 assertions PASS` | Không cảnh báo |
| 12 | `SampleLineMergeChecks` | `dotnet run --project tests\SampleLineMergeChecks\SampleLineMergeChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.90s` | `615 PASS, 0 FAIL` | Không cảnh báo |
| 13 | `SampleLineMoveChecks` | `dotnet run --project tests\SampleLineMoveChecks\SampleLineMoveChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.66s` | `74 PASS, 0 FAIL` | Không cảnh báo |
| 14 | `SolidUnionChecks` | `dotnet run --project tests\SolidUnionChecks\SolidUnionChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.84s` | `26 PASS, 0 FAIL` | Không cảnh báo |
| 15 | `TextContentChecks` | `dotnet run --project tests\TextContentChecks\TextContentChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `1.62s` | `11 PASS, 0 FAIL` | Không cảnh báo |
| 16 | `WinFormsUiChecks` | `dotnet run --project tests\WinFormsUiChecks\WinFormsUiChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkGate1_R2\" --no-launch-profile` | `0` | `2.12s` | `133 PASS, 0 FAIL` | Form layout, persistence & A11y |

---

## 5. Tối ưu Hiệu năng & Benchmark Tổng hợp (Milestone M8)

### 5.1. Bảng So sánh Điểm nóng Trước / Sau (Before vs After)

| Điểm nóng | File áp dụng | Trước khi tối ưu (Before) | Sau khi tối ưu (After) |
|---|---|---|---|
| Tạo bảng tọa độ cọc (`CreateTableCoordinate`, `CreateTableCoordinate2`) | `MyFirstProject/Extensions/02.UtilitiesCAD.cs` | Tự sinh bố cục lại sau từng lần ghi cell; khởi tạo dư `TableStyle tableStyle = new();` chưa dispose | Bọc ghi cell hàng loạt trong `table.SuppressRegenerateTable(true)` ... `try..finally { SuppressRegenerateTable(false); }` trước `GenerateLayout()`; bỏ `TableStyle` dư & đảm bảo `Dispose()` nếu chưa append |
| Tìm `SectionView` nguồn từ `Section` | `MyFirstProject/Commands/CTS/DieuChinhDuongTuNhien/DieuChinhDuongTuNhienService.cs` | Quét toàn bộ `ModelSpace` và mở `OpenMode.ForWrite` mọi `SectionView`, `SampleLine`, `SampleLineGroup`, `Surface` | Duyệt trực tiếp `CivilDocument.GetAlignmentIds()` -> `SampleLineGroup.SectionViewGroups` & `IndividualSectionViewGroup` bằng `OpenMode.ForRead`, tránh kiểm tra trùng `SampleLine` và chỉ mở `ForWrite` đúng đối tượng đích |
| Liệt kê `Alignment` có `SampleLineGroup` | `MyFirstProject/Civil Tool/17.CTSV_XuatKhoiLuongRaExcel.cs` | Quét toàn bộ `ModelSpace` để lọc `Alignment` | Dùng trực tiếp `CivilDocument.GetCivilDocument(A.Db).GetAlignmentIds()` với `OpenMode.ForRead` |
| Xuất bảng tọa độ cọc (`CTS_Tao_Bang_Toa_Do_Coc*`) | `MyFirstProject/Civil Tool/07.Sampleline.Tables.cs` | Gọi `GetSampleLineIds()` 2 lần (đếm + duyệt) và mở `SampleLine` ở `OpenMode.ForWrite` khi chỉ đọc tọa độ; mở `table1` nguồn `ForWrite` | Gọi `GetSampleLineIds()` 1 lần (`sampleLineIds.Count + 1`), đọc `SampleLine` và bảng nguồn `table1` bằng `OpenMode.ForRead` |
| Kiểm tra toàn diện Civil 3D & Parcels (`InspectAllCivil3DData`, `InspectParcels`) | `MyFirstProject/Acad Tool/38.AT_McpBridge_CivilInspection.cs`, `38.AT_McpBridge_CivilInspectionHelpers.cs` | Mở lại cùng `Alignment`/`Profile`/`Assembly` nhiều lần trong `ReadCorridorBaselines`; lặp toàn bộ `parcel_segments` vào từng `Parcel` ($O(P \times S)$) và mở mọi entity `ModelSpace` | Dùng `CivilInspectNameCache` (`Dictionary<ObjectId, string>`); lọc `ParcelSegment` bằng `RXClass`; chỉ xuất `parcel_segments` 1 lần ở cấp cao nhất (giữ `parcel_segments_count` trên từng `Parcel`) |
| Tạo bảng MCP Native & Bảng tọa độ cọc (`CreateNativeTable`, `DrawStakeTableInModelSpace`) | `MyFirstProject/Acad Tool/38.AT_McpBridge_NativeTable.cs`, `38.AT_McpBridge_CivilMutations.cs` | Ghi từng cell mà không tắt tái tạo bảng trung gian | Bọc ghi cell hàng loạt trong `tb.SuppressRegenerateTable(true)` ... `try..finally { SuppressRegenerateTable(false); }` trước `GenerateLayout()` |

### 5.2. Kết quả Benchmark Tổng hợp `N = 1,000` vs `N = 10,000` (`PerformanceBenchmarkChecks`)

| # | Kịch bản Benchmark | N = 1,000 (Thời gian / Cấp phát) | N = 10,000 (Thời gian / Cấp phát) | Tỷ lệ mở rộng `T(10k) / max(T(1k), 1ms)` | Ngưỡng đạt |
|---|---|---:|---:|---:|---:|
| 1 | `Entities (McpEntityFilterSpec + SpatialSummary + Paging)` | `0.168 ms` / `183,712 bytes` | `1.380 ms` / `1,709,112 bytes` | `1.38x` | `< 25.0x` (PASS) |
| 2 | `Table Rows (McpBridgeContractCore.ValidateTableRequestSpec)` | `0.237 ms` / `238,200 bytes` | `2.217 ms` / `2,470,160 bytes` | `2.22x` | `< 25.0x` (PASS) |
| 3 | `SampleLines Shift (DichChuyenCocCore.Calculate)` | `0.060 ms` / `80,192 bytes` | `0.219 ms` / `800,192 bytes` | `0.22x` | `< 25.0x` (PASS) |
| 4 | `SampleLines Merge (GopNhomCocCore.BuildMergePlan)` | `0.877 ms` / `586,488 bytes` | `13.686 ms` / `6,223,728 bytes` | `13.69x` | `< 25.0x` (PASS) |
| 5 | `Parcels Paging & Summary (McpPagingHelper + SpatialSummary)` | `0.243 ms` / `280,408 bytes` | `1.058 ms` / `2,662,744 bytes` | `1.06x` | `< 25.0x` (PASS) |

*(Kèm 10/10 kiểm tra bất biến mã nguồn M8 xác nhận `SuppressRegenerateTable` nằm trong `try/finally` trước `GenerateLayout()`, loại bỏ quét `ModelSpace` tại `17.CTSV` & `DieuChinhDuongTuNhienService`, loại bỏ double-pass `GetSampleLineIds()` tại `07.Sampleline.Tables.cs`, và xác minh cache + chống lặp $O(P \times S)$ trên MCP Bridge.)*

---

## 6. Giới hạn Đã Biết (Known Limitations)

1. **Chưa thực thi trực tiếp trên AutoCAD / Civil 3D 2027 đang chạy**: Không thực hiện `NETLOAD` / `RELOAD` / `BuildAndReload` vào phiên AutoCAD thật trong quá trình kiểm chứng.
2. **Chưa chạy kiểm thử E2E trên bản vẽ DWG nháp (`Close(false)`)**: Toàn bộ kiểm chứng runtime được thực hiện qua 16 bộ test thuần .NET/WinForms, dữ liệu tổng hợp (synthetic) và mô phỏng đối tượng CAD (`ClipRecoveryChecks`); hành vi thực tế của Civil 3D API (`SectionViewGroups`, `IndividualSectionViewGroup`, `AcDbTable.SuppressRegenerateTable`, giao diện WinForms trong host AutoCAD) cần được kiểm thử khói trên bản vẽ nháp khi triển khai thực tế.
3. **Không chạm bản vẽ sản xuất (Production DWGs)**: Không mở, ghi hoặc chỉnh sửa bất kỳ file `.dwg` sản xuất nào.
4. **Thành phần MCP bên ngoài không nằm trong phạm vi**: Server Python MCP (`11.Autocad Drawing\autocad_mcp_server.py`) và schema công cụ ngoài workspace không được đọc hay chỉnh sửa; lưu ý phản hồi JSON `/civil` (`inspect`) nay đặt `parcel_segments` một lần ở cấp gốc thay vì lặp lại trong từng phần tử `parcels[]`.
5. **Cảnh báo môi trường offline `NU1900`**: Khi build hoặc chạy test offline không kết nối `https://api.nuget.org/v3/index.json`, NuGet phát cảnh báo `NU1900` (không phải lỗi biên dịch, `0 Error(s)`).
