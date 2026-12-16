# Civil 3D Tools

Bộ công cụ AutoCAD / Civil 3D bằng C#, chạy trên Windows x64 với .NET 10 (`net10.0-windows`).

[Quy trình MCP với Civil 3D 2027: ghép nối, kiểm thử chỉ đọc, reload và xử lý lỗi](docs/MCP_CIVIL3D_2027.md)

## Các dự án

`MyFirstProject.sln` chứa ba dự án được lưu trong repository:

- `MyFirstProject`: plugin chính, xuất `Civil3D_Tools.dll` (221 `[CommandMethod]`).
- `CAD_Reloader`: tiện ích nạp lại chính (`NETRELOAD`, `RELOAD`, `CADRELOAD`, `NETRELOADFILE`, `RELOADFILE`, `CADRELOADFILE`, `NETRELOADUI`, `RELOADUI`, `CADRELOADUI`).
- `NetReload`: tiện ích nạp lại phụ (`NRL`).

Repository còn có trợ lý độc lập `Assistant`, tiện ích `AT_XREFTOBLOCK_Standalone` và 18 bộ kiểm thử tự động trong `tests/`. Không yêu cầu mã nguồn công cụ ngoài `SnoopCivil3D`.

## Kiến trúc mã nguồn & thư viện dùng chung

- **Thư viện dùng chung (`MyFirstProject/Shared/`)**:
  - `Shared/UI/`: `FormBuilder`, `FieldGroup`, `DrawingComboBoxes`, `PersistentState`, `CadSelectionForm` (chuẩn `Segoe UI`, `ActionButton` `Height >= 40px` + `UseMnemonic = false`, `StartUserInteraction`, `ToolTip`, ghi nhớ thông số).
  - `Shared/Cad/`: `CommandGuard`, `SelectionHelper`, `ZoomHelper`.
  - `Shared/Civil/`: `SurfaceHelpers`, `AlignmentHelpers`, `Catalogs`.
  - `Shared/Mcp/`: `McpBridgeContractCore`, `McpBridgePolicy`, `McpRequestGate`, `McpOperationJournal`, `McpNameResolver`, `McpFilePolicy`, `McpQueryAndFilterCore`, `McpCivilEngineeringCore`, `McpCogoCsvCore`, `McpDimensionTruthCore`.
  - `Shared/Geometry/`: các lõi tính toán hình học thuần .NET.
- **Kiến trúc lệnh mới (`MyFirstProject/Commands/<Prefix>/<BaseName>/`)**: mỗi lệnh tách thành các file nhỏ (`<Name>.Command.cs`, `<Base>Options.cs`, `<Base>Service.cs`, `<Base>Form.cs`, `<Base>Form.Layout.cs`, `<Base>Form.Settings.cs`).
- **Các cụm file lớn đã tách nhỏ theo chủ đề**:
  - MCP Bridge (`Acad Tool/`): `38.AT_KhoiDongMcpBridge.cs` + các file `38.AT_McpBridge_*.cs` + `Shared/Mcp/McpBridgeContractCore.cs`.
  - Acad Tool (`Acad Tool/`): `34.AT_Clip3dSolid*.cs`, `16.AT_TextToSolid*.cs` + `TextToSolidForm.cs`.
  - Civil Tool (`Civil Tool/` & `Commands/`): `07.Sampleline*.cs` + `SampleLineOffsetPolylineForm.cs`, `Commands/CTS/DieuChinhDuongTuNhien/*`, `17.CTSV_XuatKhoiLuongRaExcel*.cs`, `28.CTC_TaoCooridor_DuongDoThi_RePhai*.cs` + `CorridorRePhai_InputForm*.cs`.

## Tạo khung lệnh mới (`NewCommand.ps1`)

Luôn dùng `NewCommand.ps1` ở thư mục gốc để tạo lệnh mới theo chuẩn đặt tên `Prefix_Word_Word` (`AT_`, `CT_`, `CTA_`, `CTC_`, `CTP_`, `CTS_`, `CTT_`):

```powershell
powershell -ExecutionPolicy Bypass -NoProfile -File .\NewCommand.ps1 -Name CTT_Ten_Lenh -Title "Tiêu đề hiển thị" -Description "Mô tả ngắn" -Register
```

- Tham số chính: `-Name`, `-Title`, `-Description`, `-BaseName`, `-Group` (`C1..C10`, `A1..A9`; bắt buộc với `AT_`/`CT_` khi dùng `-Register`), `-Register`, `-Force`.
- Script kiểm tra chuẩn tên, từ chối trùng `[CommandMethod]` trong mã nguồn và trùng trong danh mục Palette, đồng thời cập nhật đồng bộ `MyFirstProject/Menu form/ToolPaletteDataReader.cs` và `MyFirstProject/Menu form/ToolPalette.json` (UTF-8 không BOM, `ConvertTo-Json -Depth 10`).

## Kiểm kê baseline (`scripts/Audit-RepoBaseline.ps1`)

Chạy script chỉ đọc để kiểm kê git, chính sách artifact, `[CommandMethod]`, đối chiếu `ToolPaletteDataReader.cs` vs `ToolPalette.json`, hotspot kích thước file/hàm, kiểm tra encoding UTF-8 và liệt kê toàn bộ test offline:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Audit-RepoBaseline.ps1
```

## Build

Cần .NET 10 SDK (ưu tiên `$env:USERPROFILE\.dotnet`) và các thư viện AutoCAD / Civil 3D 2027 được cài ở đường dẫn khai báo trong các file `.csproj`. Không thay thế hoặc xóa các `<Reference>` / `<HintPath>` Autodesk để vượt qua lỗi thiếu thư viện.

Chạy build chuẩn từ thư mục gốc repository:

```powershell
powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1 -LowMemory
```

Hoặc build trực tiếp bằng `dotnet`:

```powershell
dotnet build MyFirstProject.sln -c Debug
dotnet build MyFirstProject.sln -c Release
```

**Lưu ý build**:
- Theo `Directory.Build.props`, output nằm tại `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\{ProjectName}\bin\{Config}\` (không có thư mục TFM con). Cả ba DLL hướng tới `x64`.
- Tùy chọn `-LowMemory` giảm áp lực RAM MSBuild (`/m:1 /p:BuildInParallel=false /nr:false`).
- `BuildProject.ps1` ghi đường dẫn DLL vào `last_dll.txt` và tạo `last_reload.lsp`; không commit các file này cũng như `bin/`, `obj/`, `CadBuild/`.
- Cảnh báo `NU1900` (`Unable to load the service index for source https://api.nuget.org/v3/index.json`) khi chạy offline nghĩa là NuGet không truy cập được feed kiểm tra lỗ hổng; đây là cảnh báo môi trường không chặn build (`0 Error(s)` vẫn đạt).

## Kiểm thử tự động (Offline — không cần AutoCAD)

Tất cả project test `.NET` nên build ra thư mục tạm `$env:TEMP\TeamworkTestBuild\` bằng `-p:CadBuildRoot="$env:TEMP\TeamworkTestBuild\"` để không tạo artifact rác trong repository:

```powershell
$dotnet = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$outRoot = "$env:TEMP\TeamworkTestBuild\"

# 1. Kiểm tra định dạng, encoding & trích xuất mã nguồn
git diff --check
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\SourceEncodingChecks\RunChecks.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ClipRecoveryChecks\RunChecks.ps1

# 2. Các bộ kiểm thử .NET / WPF / WinForms thuần
& $dotnet run --project tests\CommandCatalogChecks\CommandCatalogChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\McpBridgeSafetyChecks\McpBridgeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\WinFormsUiChecks\WinFormsUiChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\PerformanceBenchmarkChecks\PerformanceBenchmarkChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\PaletteChecks\PaletteChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\AssistantChecks\AssistantChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\AssistantUiChecks\AssistantUiChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile -- "$env:TEMP\TeamworkTestBuild\ui"
& $dotnet run --project tests\SampleLineMergeChecks\SampleLineMergeChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\SampleLineMoveChecks\SampleLineMoveChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\ProfileSamplingChecks\ProfileSamplingChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\PropertySetCompareChecks\PropertySetCompareChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\CutFillSolidChecks\CutFillSolidChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\SolidUnionChecks\SolidUnionChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\RuntimeSafetyChecks\RuntimeSafetyChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile
& $dotnet run --project tests\TextContentChecks\TextContentChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile

# 3. Tùy chọn (yêu cầu thư mục subassembly gốc Civil 3D 2027 trên đĩa)
& $dotnet run --project tests\CatalogChecks\CatalogChecks.csproj -c Release "-p:CadBuildRoot=$outRoot" --no-launch-profile -- "C:\ProgramData\Autodesk\C3D 2027\enu" "$env:TEMP\TeamworkTestBuild\cat"
```

Xem [hướng dẫn kiểm thử Palette](tests/PaletteChecks/README.md) để đo hiệu năng và xuất ảnh giao diện, và xem [TEST_INFRA.md](TEST_INFRA.md) để phân biệt tầng kiểm thử Offline vs Live CAD. Các bài test offline không thay thế kiểm thử transaction, hình học Civil 3D hoặc hot-reload trên AutoCAD/Civil 3D thật; các phần đó chỉ được chạy trong bản vẽ thử mới (`acad.Documents.Add()`) và đóng không lưu (`Close(false)`).
