# Báo cáo Baseline Kho Mã nguồn (`3f25e34`)

- **Mốc baseline (Git `HEAD`)**: `3f25e346185211c2d0b22e48e1bc5e3bb90365a2` (`fix(civil3d): bao ve merge nhom coc an toan`)
- **Nhánh**: `master` (`ahead 0`, `behind 0` so với `origin/master`)
- **Script kiểm kê tự động (read-only)**: `scripts/Audit-RepoBaseline.ps1`
- **Tài liệu đối chiếu**: `BASELINE_CHECKS.md`, `SPEC.md` §3, `git show 3f25e34:...`

---

## 1. Trạng thái Git & Quy tắc Artifact Không Commit

- **Trạng thái làm việc tiền chỉnh sửa (`git status --short`)**: chỉ có `?? CadBuild/` (được giữ nguyên vẹn, không xóa/sửa/stage).
- **Danh sách artifact không được commit/stage**:

| Mẫu / Đường dẫn | Phạm vi | Quy tắc |
|---|---|---|
| `bin` | Thư mục output biên dịch (`**/bin/`) | Không commit/stage |
| `obj` | Thư mục trung gian biên dịch (`**/obj/`) | Không commit/stage |
| `CadBuild` | Thư mục build cục bộ / worktree (`CadBuild/`) | Giữ nguyên, không xóa, không commit |
| `last_dll.txt` | Đường dẫn DLL sinh tự động cho reloader | Không commit/stage |
| `last_reload.lsp` | Script AutoLISP sinh tự động cho reloader | Không commit/stage |
| `*.dwl*` | File khóa bản vẽ AutoCAD (`*.dwl`, `*.dwl2`) | Không commit/stage |
| `*.log` | File log build / runtime / chẩn đoán | Không commit/stage |
| `scratch*` | Thư mục nháp (`scratch/`, `scratch_inspect/`) | Không commit/stage |

---

## 2. Thống kê `[CommandMethod]` tại `3f25e34`

- **Tổng số file `.cs` được quét** (`MyFirstProject`, `CAD_Reloader`, `NetReload`): **453**
- **Tổng số đăng ký `[CommandMethod]`**: **231** (Duy nhất: **231**, Trùng lặp: **0**)

| Dự án / Tiền tố | Số lượng | Ghi chú |
|---|---:|---|
| `AT` | 77 | Bao gồm lệnh nội bộ `AT_Text_To_Solid_Step2` |
| `CT` | 21 | |
| `CTA` | 9 | |
| `CTC` | 20 | |
| `CTP` | 15 | |
| `CTS` | 65 | |
| `CTT` | 10 | |
| `Legacy/Other` (`MyFirstProject`) | 4 | `SHOW_PALETTE`, `HIDE_PALETTE`, `RELOAD_PALETTE`, `PALETTE_CONFIG` |
| **Tổng `MyFirstProject`** | **221** | *(Lưu ý: `Shared/Cad/CommandGuard.cs:15` có thêm 1 ví dụ trong XML doc `/// [CommandMethod("...")]`, không phải đăng ký lệnh thật)* |
| `Reloader (CAD_Reloader)` | 9 | `NETRELOAD`, `RELOAD`, `CADRELOAD`, `NETRELOADFILE`, `RELOADFILE`, `CADRELOADFILE`, `NETRELOADUI`, `RELOADUI`, `CADRELOADUI` |
| `Reloader (NetReload)` | 1 | `NRL` |
| **Tổng cộng toàn solution** | **231** | **0 trùng lặp** |

---

## 3. Đối chiếu Danh mục Lệnh & Tool Palette (`3f25e34`)

- `ToolPaletteDataReader.GetDefaultCommands()`: **218** mục (0 trùng lặp).
- `MyFirstProject/Menu form/ToolPalette.json`: **210** mục (0 trùng lặp; đang lưu ở UTF-8 **có BOM** `EF BB BF`).
- **8 lệnh có trong `ToolPaletteDataReader.cs` nhưng thiếu trong `ToolPalette.json`**:
  `AT_Gop_3D_Solid`, `AT_Kiem_Tra_Property_Set_Giong_Nhau`, `AT_Xuat_Solid_Body_Ra_Ifc`, `CT_Cau_Hinh_Tro_Ly_AI`, `CTC_Thu_Vien_Subassembly`, `CTS_Dich_Chuyen_Coc`, `CTS_Gop_Nhom_Coc`, `CTT_Tao_Khoi_Dao_Dap_3D_Solid`.
- **0 lệnh** có trong `ToolPalette.json` nhưng thiếu trong `ToolPaletteDataReader.cs`.
- **5 `[CommandMethod]` trong `MyFirstProject` không nằm trong `ToolPaletteDataReader.cs`**:
  - 4 alias legacy trong `ToolPaletteLoader.cs`: `SHOW_PALETTE`, `HIDE_PALETTE`, `RELOAD_PALETTE`, `PALETTE_CONFIG`.
  - 1 lệnh nối bước nội bộ trong `16.AT_TextToSolid.cs`: `AT_Text_To_Solid_Step2`.
- **2 lệnh trong `ToolPaletteDataReader.cs` được định nghĩa ở `CAD_Reloader`**: `RELOAD`, `RELOADUI`.
- **0 lệnh** trong `ToolPaletteDataReader.cs` bị thiếu trên cả 3 project.

---

## 4. Điểm nóng Kích thước File & Method (`3f25e34`)

- **Số file `.cs` vượt quá 800 dòng**: **57** (trong tổng số 453 file `.cs` của 3 project)
- **Số method C# vượt quá 120 dòng**: **261**

### Top 25 file `.cs` > 800 dòng tại `3f25e34`

| File | Số dòng |
|---|---:|
| `MyFirstProject/Acad Tool/38.AT_KhoiDongMcpBridge.cs` | 4,267 |
| `MyFirstProject/Acad Tool/34.AT_Clip3dSolid.cs` | 2,425 |
| `MyFirstProject/Acad Tool/16.AT_TextToSolid.cs` | 2,120 |
| `MyFirstProject/Civil Tool 2/TrichXuatSolidKetCauAoDuongForm.cs` | 2,045 |
| `MyFirstProject/Civil Tool/17.CTSV_XuatKhoiLuongRaExcel.cs` | 1,930 |
| `MyFirstProject/Civil Tool/07.Sampleline.cs` | 1,905 |
| `MyFirstProject/Civil Tool/FixDuongTuNhienTheoCocForm.cs` | 1,887 |
| `MyFirstProject/Civil Tool/PhatSinhCocTheoBangForm.cs` | 1,857 |
| `MyFirstProject/Acad Tool/ChuyenDoiLayerForm.cs` | 1,729 |
| `MyFirstProject/Civil Tool/28.CTC_TaoCooridor_DuongDoThi_RePhai.cs` | 1,664 |
| `MyFirstProject/Civil Tool 2/BangThongKeParcelForm.cs` | 1,631 |
| `MyFirstProject/Civil Tool/TaoCogoPointForm.cs` | 1,553 |
| `MyFirstProject/Acad Tool/ChonTheoLayerForm.cs` | 1,494 |
| `MyFirstProject/Civil Tool/SectionViewDesignForm.cs` | 1,439 |
| `MyFirstProject/Civil Tool 2/25.CTC_Quan_Ly_Subassembly_DotNet.cs` | 1,414 |
| `MyFirstProject/Civil Tool/DoiTenCocQuyTacForm.cs` | 1,405 |
| `MyFirstProject/Civil Tool/23.CTSV_VeTracNgangThietKe.cs` | 1,358 |
| `MyFirstProject/Civil Tool/47.CTPO_TaoCogoPoint_TongHop.cs` | 1,319 |
| `MyFirstProject/Civil Tool 2/TrichXuatRanhGioiCorridorForm.cs` | 1,282 |
| `MyFirstProject/Civil Tool/DesignStandardManager.cs` | 1,279 |
| `MyFirstProject/Acad Tool/17.AT_InBanVe_TheoBlock.cs` | 1,251 |
| `MyFirstProject/Acad Tool/CapNhatMauLayerForm.cs` | 1,247 |
| `MyFirstProject/Acad Tool/38.AT_McpBridge_TableAndPropertySets.cs` | 1,197 |
| `MyFirstProject/Acad Tool/31.AT_CapNhatMauVaPropertySet.cs` | 1,177 |
| `MyFirstProject/Extensions/03.UtilitiesC3D.cs` | 1,147 |

*(Cùng 32 file khác có độ dài từ 828 đến 1,138 dòng, bao gồm `MyFirstProject/Civil Tool/CorridorRePhai_InputForm.cs` 828 dòng.)*

### Top 20 method C# > 120 dòng tại `3f25e34`

| File | Method | Dòng bắt đầu | Số dòng |
|---|---|---:|---:|
| `MyFirstProject/Civil Tool/DeXuatCatNgangForm.Designer.cs` | `InitializeComponent` | 16 | 705 |
| `MyFirstProject/Acad Tool/38.AT_KhoiDongMcpBridge.cs` | `InspectAllCivil3DData` | 1,247 | 682 |
| `MyFirstProject/Commands/CTT/TaoMatPhangTuFeatureline/TaoMatPhangService.Supplement.cs` | `SupplementFeatureLinesIntoExistingSurface` | 33 | 623 |
| `MyFirstProject/Civil Tool 2/TrichXuatSolidKetCauAoDuongForm.cs` | `InitializeCustomUI` | 140 | 617 |
| `MyFirstProject/Civil Tool/PhatSinhCocTheoBangForm.cs` | `InitializeComponent` | 306 | 582 |
| `MyFirstProject/Acad Tool/XuatBangCadRaExcelForm.cs` | `InitializeComponent` | 168 | 538 |
| `MyFirstProject/Civil Tool 2/17.CTC_NhanBan_Corridor.cs` | `CTC_NhanBan_Corridor` | 24 | 525 |
| `MyFirstProject/Civil Tool/36.CTP_DieuChinhDuongDo.cs` | `CTP_DieuChinhDuongDo` | 29 | 515 |
| `MyFirstProject/Civil Tool/BoTriCongDungForm.Designer.cs` | `InitializeComponent` | 16 | 514 |
| `MyFirstProject/Civil Tool/FixDuongTuNhienTheoCocForm.cs` | `InitializeComponent` | 194 | 511 |
| `MyFirstProject/Acad Tool/ChuyenDoiLayerForm.cs` | `InitializeComponent` | 165 | 509 |
| `MyFirstProject/Acad Tool/ChuanHoaBangForm.cs` | `InitializeComponent` | 152 | 496 |
| `MyFirstProject/Civil Tool 2/BangThongKeParcelForm.cs` | `InitializeComponent` | 340 | 494 |
| `MyFirstProject/Civil Tool 2/ThemSectionCorridorForm.cs` | `InitializeComponent` | 141 | 465 |
| `MyFirstProject/Civil Tool 2/NgatLienKetSolidCorridorForm.cs` | `InitializeComponent` | 127 | 462 |
| `MyFirstProject/Acad Tool/38.AT_KhoiDongMcpBridge.cs` | `InspectModelSpace` | 3,691 | 460 |
| `MyFirstProject/Acad Tool/ChonTheoLayerForm.cs` | `InitializeComponent` | 156 | 446 |
| `MyFirstProject/Civil Tool 2/TrichXuatRanhGioiCorridorForm.cs` | `InitializeComponent` | 172 | 444 |
| `MyFirstProject/Menu form/KiemTraProfileForm.Designer.cs` | `InitializeComponent` | 23 | 438 |
| `MyFirstProject/Civil Tool 2/24.CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong.cs` | `ThucHienTrichXuatSolid` | 121 | 430 |

---

## 5. Tổng hợp Kiểm tra Encoding (`3f25e34`)

- **Tổng số file nguồn & tài liệu theo dõi tại `3f25e34`** (`.cs`, `.csproj`, `.resx`, `.json`, `.ps1`, `.md`, loại trừ thư mục build/tạm): **564**
  - `.cs`: 499 | `.csproj`: 20 | `.json`: 10 | `.md`: 26 | `.ps1`: 7 | `.resx`: 2
- **`SourceEncodingChecks/RunChecks.ps1`**: PASS **483** file nguồn (`.cs`, `.csproj`, `.resx`, `.json`, `.ps1` trên `MyFirstProject`, `CAD_Reloader`, `NetReload`, `Assistant`, `AT_XREFTOBLOCK_Standalone`) và giữ nguyên các khóa tra cứu tiếng Việt tại `06.ProfileAndProfileView.cs`.
- **9 file Markdown dưới `MyFirstProject/Documentation/` bị lỗi UTF-8 (`DecoderFallbackException`)**:
  1. `MyFirstProject/Documentation/CorridorFormConfigurationImplementation.md`
  2. `MyFirstProject/Documentation/CorridorRePhai_Form_Memory_Enhancement.md`
  3. `MyFirstProject/Documentation/CorridorRePhai_Form_Memory_Summary.md`
  4. `MyFirstProject/Documentation/CTC_TaoCooridor_RePhai_Form_Update.md`
  5. `MyFirstProject/Documentation/CTC_TaoCooridor_Update_Summary.md`
  6. `MyFirstProject/Documentation/SubassemblyTargetConfigForm_Guide.md`
  7. `MyFirstProject/Documentation/SubassemblyTargetConfigForm_Summary.md`
  8. `MyFirstProject/Documentation/TargetConfigForm_Update.md`
  9. `MyFirstProject/Documentation/Target_Configuration_Update_New.md`
- **File JSON/Markdown đáng chú ý có UTF-8 BOM**: `MyFirstProject/Menu form/ToolPalette.json`, `THONG_KE_LENH_COMMAND_METHOD.md`.

---

## 6. Danh mục Nhóm Kiểm thử Offline & Kết quả Baseline (`3f25e34`)

Toàn bộ **15/15** bộ kiểm thử offline (2 script PowerShell + 13 console test projects) và `BuildProject.ps1 -LowMemory` đều **PASS (`exit 0`, `0 Error(s)`)** tại `3f25e34`:

- **Build plugin**: `powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1 -LowMemory` -> Exit `0`, `0 Error(s)`, `2 Warning(s)` (`NU1900` offline NuGet audit feed không truy cập được).

| Nhóm kiểm thử | Lệnh chạy chuẩn | Kết quả Baseline (`3f25e34`) |
|---|---|---|
| `git diff --check` | `git diff --check` | Exit `0` (sạch) |
| `SourceEncodingChecks` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\SourceEncodingChecks\RunChecks.ps1` | Exit `0` (`483` file nguồn PASS) |
| `ClipRecoveryChecks` | `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ClipRecoveryChecks\RunChecks.ps1` | Exit `0` (`30` kiểm tra PASS) |
| `McpBridgeSafetyChecks` | `dotnet run --project tests\McpBridgeSafetyChecks\McpBridgeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`358 PASS, 0 FAIL`) |
| `SampleLineMergeChecks` | `dotnet run --project tests\SampleLineMergeChecks\SampleLineMergeChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`615 PASS`) |
| `SampleLineMoveChecks` | `dotnet run --project tests\SampleLineMoveChecks\SampleLineMoveChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`74 PASS`) |
| `ProfileSamplingChecks` | `dotnet run --project tests\ProfileSamplingChecks\ProfileSamplingChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`13 PASS`) |
| `PropertySetCompareChecks` | `dotnet run --project tests\PropertySetCompareChecks\PropertySetCompareChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`30 PASS`) |
| `CutFillSolidChecks` | `dotnet run --project tests\CutFillSolidChecks\CutFillSolidChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`16 PASS`) |
| `SolidUnionChecks` | `dotnet run --project tests\SolidUnionChecks\SolidUnionChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`26 PASS`) |
| `RuntimeSafetyChecks` | `dotnet run --project tests\RuntimeSafetyChecks\RuntimeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`604,890` assertions PASS) |
| `TextContentChecks` | `dotnet run --project tests\TextContentChecks\TextContentChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`11 PASS`) |
| `PaletteChecks` | `dotnet run --project tests\PaletteChecks\PaletteChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`26 PASS`) |
| `AssistantChecks` | `dotnet run --project tests\AssistantChecks\AssistantChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile` | Exit `0` (`114 PASS`) |
| `AssistantUiChecks` | `dotnet run --project tests\AssistantUiChecks\AssistantUiChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile -- "$env:TEMP\TeamworkTestBuild\ui"` | Exit `0` (PASS, 2x `CS8604` sẵn có tại `AssistantControl.cs:140`) |
| `CatalogChecks` | `dotnet run --project tests\CatalogChecks\CatalogChecks.csproj -c Release "-p:CadBuildRoot=$env:TEMP\TeamworkTestBuild\" --no-launch-profile -- "C:\ProgramData\Autodesk\C3D 2027\enu" "$env:TEMP\TeamworkTestBuild\cat"` | Exit `0` (`101` kiểm tra PASS; cần thư mục `C3D 2027\enu` trên đĩa) |
