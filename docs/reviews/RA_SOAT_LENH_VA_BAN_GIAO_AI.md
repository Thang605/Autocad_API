# Rà soát các lệnh và bàn giao AI

**Trạng thái: đã hoàn thành vòng rà soát tĩnh, build và kiểm tra hiện có; ghi nhận 5 phát hiện. R01–R02 có bản sửa xuất hiện ở nguồn, đã kiểm tra độc lập mã/build/test, còn chờ kiểm thử CAD. R03–R05 đã bàn giao, chưa có kết quả sửa.**

Ngày: 19/11/2026 (Asia/Bangkok). Codex chỉ rà soát và viết tài liệu; Antigravity sửa mã tại checkout chính. Không push, deploy hoặc nạp lại CAD trong lượt rà soát.

## Phạm vi và phiên bản

- Checkout nguồn: `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API`, nhánh `master`.
- Checkout rà soát: `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API_Codex`, nhánh `codex/work`.
- Baseline: `2f9a0c8bff5cbe98be9c512f14e0d5be8c4d5191` — mốc thiết lập phối hợp Codex/Antigravity; phạm vi gồm 14 commit tiếp theo đến `aa3c47968e99c08df2c7af9fe8d242527968f4e5` và 13 file chưa commit được chụp riêng.
- [SOURCE_SNAPSHOT.json](SOURCE_SNAPSHOT.json) ghi trạng thái nguồn và SHA-256 của các file chưa commit. Những file mã khác biệt trong checkout Codex là bản chụp thay đổi sẵn có của người dùng, không phải bản sửa do Codex thực hiện.
- Khôi phục thư mục worktree bị mất từ index sạch còn lưu; đã sao lưu metadata trước khi khôi phục. Không reset/clean/prune, không đổi branch hay sửa source ở checkout chính.
- Đối chiếu lại nguồn trước bàn giao: [FINAL_SOURCE_CHECK.json](FINAL_SOURCE_CHECK.json). Trong 353 file của snapshot đầu, 134 khác byte do encoding/xuống dòng nhưng nội dung chuẩn hóa giống nhau; một file text thay đổi thật trong lúc rà soát. Không coi khác CRLF/LF là sửa logic. Bản sửa text và helper/test mới được chụp riêng trong [TEXT_FIX_SNAPSHOT.json](TEXT_FIX_SNAPSHOT.json).

## Kiểm chứng đã thực hiện

| Hạng mục | Kết quả | Phạm vi thực sự |
|---|---|---|
| Parse C# bằng Roslyn | 353 file; không có lỗi cú pháp | Ba project production, loại bin/obj |
| Kiểm kê CommandMethod | 223 đăng ký, 223 tên duy nhất | Bao gồm alias legacy và lệnh reload |
| BuildProject.ps1 ở checkout Codex | Đạt; 0 lỗi, 0 cảnh báo được trình biên dịch báo cáo | Plugin và 13 file đang sửa; giữ nguyên cấu hình cảnh báo/tham chiếu Autodesk |
| Build CAD_Reloader và NetReload riêng, tuần tự | Cả hai đạt; mỗi project 0 lỗi, 0 cảnh báo | Chỉ biên dịch vào output riêng của worktree, không nạp vào CAD |
| PaletteChecks | 26 đạt | WPF thật, không chạy AutoCAD |
| TextNumberingChecks | 23 đạt | Thuật toán và kiểm tra mã nguồn |
| TotalsChecks | 86 đạt | Preset/chuỗi field; không chứng minh field chạy đúng trong CAD |
| CorridorSurfaceChecks | 31 đạt | Preset/kiểm tra mã nguồn |
| SampleLineMoveChecks | 74 đạt | Thuật toán/kiểm tra mã nguồn, không chạy Civil 3D |

Tổng 240 kiểm tra hiện có đạt. Chưa thực hiện kiểm thử trực tiếp trong bản vẽ. Danh mục đầy đủ: [COMMAND_INVENTORY.csv](COMMAND_INVENTORY.csv), [COMMAND_INVENTORY.json](COMMAND_INVENTORY.json). Dữ liệu cú pháp, kích thước file và hash: [STATIC_AUDIT.json](STATIC_AUDIT.json).

Hai kiểm chứng bổ sung có chủ đích đã tái hiện lỗi: cấu hình BIM bị ghi đè (R03) và tọa độ KML sai khi dùng dấu phẩy thập phân (R04). Không cộng các ca này vào con số 240 kiểm tra đạt. Các kiểm chứng chỉ dùng fixture tạm; không truy cập file cấu hình thật của người dùng.

### Kiểm tra tiếp bản sửa text xuất hiện ở checkout chính

Sau snapshot đầu, Codex phát hiện file text đã đổi ở checkout chính, đồng thời có helper `TextContentTargets.cs` và test mới. Không suy đoán tác giả từ việc file thay đổi: mailbox vẫn chưa có claim/result. Codex chụp 4 file với SHA-256 trước/sau bằng nhau, đọc diff, rồi build và chạy test trong checkout Codex:

- Đã lọc nguồn/ID trùng trước transaction ghi; trường hợp chỉ chọn nguồn thoát trước ghi; có chặn tự tham chiếu trong helper field.
- Cả hai lần đọc nguồn đã dùng `ForRead`; không còn mở nguồn `ForWrite`.
- Build plugin đạt, 0 lỗi/0 cảnh báo, DLL `Civil3D_Tools_yfdue4jdskk.dll` trong output riêng của Codex. TextNumberingChecks đạt **34** (thêm 11 kiểm tra so với 23 ban đầu). Không chạy lại các suite không liên quan và không cộng các lần chạy thành tổng số ca độc lập.
- Mã nguồn plugin hiện có thêm một helper (354 file C# nếu tính bản cập nhật), số đăng ký lệnh vẫn 223. Inventory/STATIC_AUDIT giữ nguyên snapshot ban đầu để truy vết; TEXT_FIX_SNAPSHOT ghi 4 file follow-up.
- **Trạng thái R01–R02: bản sửa vượt qua kiểm tra tĩnh/build/test thuần, chưa nghiệm thu host CAD**. Còn ca nguồn/đích layer khóa, DBText↔MText, REGEN, undo/cancel/rollback. Codex không commit mã nguồn mirror này như thay đổi do mình viết.

## Mức bao phủ và giới hạn

Toàn bộ 223 đăng ký lệnh (213 plugin chính, 9 CAD_Reloader, 1 NetReload) đã được kiểm kê bằng AST, đối chiếu tên trùng/quy ước/entry point, kiểm tra cú pháp và biên dịch project chứa lệnh. Đây không phải 223 ca kiểm thử hành vi CAD. Các cờ `DirectModal`, `EntryCatch`, `CommandGuard` trong inventory chỉ mô tả trực tiếp thân entry point; `false` không tự động là lỗi vì hàm có thể ủy quyền sang helper.

| Nhóm thay đổi đã đối chiếu | Nội dung rà soát | Kết luận / việc cần host CAD |
|---|---|---|
| Copy/link text và đánh số | Modal/cancel, transaction, nguồn/đích, bộ đếm, helper dùng chung | R01–R02; kiểm tra undo, layer khóa và giới hạn bộ đếm trên CAD |
| Tổng đại lượng và alias cũ | Preset, tạo chuỗi field, chọn nguồn/đích, trạng thái riêng từng mode, database identity | 86 kiểm tra đạt; Q01 về UPDATEFIELD chưa được xác nhận trên CAD |
| Corridor Surface nhanh/cấu hình | Khôi phục từng mode, lựa chọn/style/link code, tạo mặt, rebuild, section sources | 31 kiểm tra đạt; cần bản vẽ nhiều baseline, code thiếu và rebuild lỗi |
| Corridor theo cấu kiện | Snapshot baseline/profile, danh sách gỡ/thêm, target chung, frequency, transaction | UI thể hiện baseline sẽ gỡ; bắt lỗi từng mục rồi commit cần kiểm tra trường hợp thất bại một phần |
| Xuất solid Corridor | Temporary DB, clone, metadata/property set, đường dẫn DWG, kiểm tra file đang mở, dispose | Build đạt; chưa kiểm thử ExportSolids/SaveAs trong Civil 3D |
| BIM/property set | Thay đổi schema/default, tùy chọn chỉ điền thiếu, parsing, vật liệu/màu, lưu preset, import/export | R03 đã tái hiện; nhóm cấu kiện bị cố định có chủ đích trong mã, chưa quy kết là lỗi |
| KML/hatch/text/block | Hệ tọa độ, dispose, vòng polygon/hole, block transform, thuộc tính, màu/transparency, serialize số | R04 đã tái hiện; R05 xác nhận đường thiếu transform, cần bản vẽ host để kiểm tra hình học cuối |
| Sample Line mới chưa commit | Tính station, giới hạn, trùng ID, preview và revalidation, giao diện, nhớ mode, transaction | 74 kiểm tra đạt; cần station equation/UCS và rollback thật trong Civil 3D |
| Palette/menu/scaffold | Diff đăng ký, giữ alias, singleton palette/idle, cấu hình build | 26 PaletteChecks đạt; chưa thử reload nhiều lần trong host |
| Các lệnh còn lại | Kiểm kê/cú pháp/biên dịch; không đổi mã | Chưa kiểm thử từng nhánh nghiệp vụ trên bản vẽ |

40 đăng ký nằm trong file entry point có thay đổi; không phải cả 40 thân lệnh đều sửa. Ví dụ `01.CAD.cs` có 14 lệnh nhưng diff chỉ tác động `AT_Danh_So_Thu_Tu_Legacy`. [CHANGED_METHODS.json](CHANGED_METHODS.json) hỗ trợ tìm phần cần đọc bằng so token thân hàm/constructor với baseline. Việc đổi namespace/chữ ký/tách class có thể hiện thành thêm/xóa; dữ liệu này không chứng minh tương đương ngữ nghĩa và không phải số lỗi.

## Phát hiện đã đối chiếu mã

### R01 — P2 — LINK có thể biến nguồn thành field tự tham chiếu

- Lệnh: `AT_Copy_Noi_Dung_Text`.
- File: `MyFirstProject/Acad Tool/26.AT_CN_CopyNoiDungText.cs`, dòng 153–177; helper `ApplyFieldLink`, dòng 222–258.
- Bằng chứng: tập đích lấy từ `GetSelection` không loại `sourceId`. Vòng lặp đưa mọi ID vào `ApplyFieldLink`; helper tạo field tham chiếu `sourceId` rồi thay nội dung của đối tượng đích. Nếu đích chính là nguồn, field trỏ lại chính đối tượng đang bị ghi đè.
- Tình huống: chọn text nguồn A, chọn chế độ LINK; quét cửa sổ đích chứa cả A và B. Đường ghi đè nguồn A được thực hiện trực tiếp theo mã, không có điều kiện bảo vệ.
- Ảnh hưởng: nội dung gốc của A bị thay bằng field tự tham chiếu, các đích khác liên kết đến nguồn đã bị thay đổi. Kết quả hiển thị cụ thể cần xác nhận trên CAD.
- Nguồn gốc: tồn tại trong luồng legacy được đưa vào menu/form vừa chỉnh; không quy kết là hồi quy do thay giao diện.
- Hướng sửa: loại nguồn khỏi tập đích trước khi mở ForWrite; xử lý rõ trường hợp chỉ chọn lại nguồn; số đích thành công/bỏ qua phải đúng. Giữ nguyên nguồn và nội dung, kể cả lúc thao tác hủy.
- Acceptance: LINK A → {A,B} giữ nguyên A, chỉ B nhận field; LINK A → {A} không ghi DB; kiểm tra đủ DBText/MText, undo và hủy. Antigravity kiểm thử live CAD; bổ sung kiểm tra logic lọc source ID khi phù hợp.

### R02 — P2 — Mở nguồn chỉ đọc bằng ForWrite trong lệnh copy/link

- Lệnh/file: như R01, dòng 111 và 225.
- Bằng chứng: cả hai lần mở nguồn dùng `OpenMode.ForWrite`, nhưng chỉ đọc `TextString`, `Text`/`Contents` hoặc loại đối tượng. Không có thao tác sửa nguồn hợp lệ tại hai điểm này.
- Ảnh hưởng: lệnh yêu cầu quyền ghi nguồn không cần thiết; nguồn nằm trên layer khóa có thể làm thao tác thất bại dù các text đích vẫn chỉnh sửa được. Chưa thử trực tiếp thông báo lỗi của CAD.
- Nguồn gốc: nợ kỹ thuật legacy còn tồn tại, được phát hiện khi rà luồng mới gom giao diện.
- Hướng sửa: mở nguồn `ForRead`; chỉ mở đích thật sự cần sửa `ForWrite`. Không dùng chế độ cưỡng bức ghi layer khóa để né lỗi.
- Acceptance: copy và link từ nguồn trên layer khóa sang đích trên layer mở; nguồn không bị chỉnh sửa, các đích được cập nhật; đích khóa được xử lý rõ và transaction không để lại kết quả sai.

### R03 — P1 — Nạp preset BIM tự ghi đè cấu hình hợp lệ đã lưu

- File: `MyFirstProject/Acad Tool/BimPresetManager.cs`, dòng 52–72; UI cho phép xóa/lưu mẫu tại `CapNhatMauVaPropertySetForm.Excel.cs`, dòng 178–209.
- Bằng chứng: `LoadPresets()` chỉ giữ JSON nếu có đủ ba tên mẫu cố định và không có nhóm bắt đầu `1-Hệ thống`. Các trường hợp còn lại đi xuống `SavePresets(defaultPresets)` ngay trong thao tác đọc. Không có migration bảo toàn hay bản sao lưu.
- Tình huống: người dùng lưu bộ mẫu tùy chỉnh, đổi tên/xóa một mẫu chuẩn, hoặc nâng cấp từ bộ cũ. Mở lại form làm mất cấu hình tùy chỉnh trong `%APPDATA%/Civil3D_Tools/BimStandardPresets.json`.
- Kiểm chứng: chạy nguyên thân `LoadPresets`/`SavePresets` được trích bằng Roslyn, thay duy nhất thư mục lưu và provider bộ mặc định bằng fixture riêng. Cùng fixture có mẫu “Tường chắn tùy chỉnh” và “Đất đắp K90”: baseline giữ nguyên file; phiên bản đang rà soát ghi đè bằng `DEFAULT_SENTINEL`. Bằng chứng: [BIM_PRESET_REPRO.json](BIM_PRESET_REPRO.json). Không đụng APPDATA thật.
- Nguồn gốc: cơ chế tự reset đã có từ trước; điều kiện mới gây hồi quy cụ thể với dữ liệu được baseline chấp nhận.
- Hướng sửa: đọc cấu hình hợp lệ mà không ghi; tách schema/version/migration khỏi tên nội dung người dùng; migration chỉ thêm phần thiếu có chính sách bảo toàn, backup trước thay đổi; chỉ reset khi người dùng thực sự chọn reset. File lỗi đọc/JSON hỏng không được bị ghi đè âm thầm.
- Acceptance: đóng/mở sau khi đổi tên, xóa một mẫu mặc định, nhập bộ tùy chỉnh, nâng cấp bộ cũ đều giữ dữ liệu; JSON hỏng còn nguyên để phục hồi; reset rõ ràng vẫn hoạt động. Dùng thư mục test độc lập.

### R04 — P2 — KML dùng định dạng số theo Windows, sai tọa độ ở vi-VN/de-DE

- File: `MyFirstProject/Civil Tool 2/13.AT_ExportKmlCustom_Helpers.cs`, dòng 840–855 (`BuildWgsCoordString`), đặc biệt dòng 851; các đường Point riêng ở dòng 187, 269, 693 và `13.AT_ExportKmlCustom.cs` cũng cần cùng quy tắc. `width.ToString("F1")` ở Helpers/Hatch chịu cùng vấn đề.
- Bằng chứng: nội suy `F8/F3` không chỉ định culture, nhưng dấu phẩy đồng thời là dấu phân cách các thành phần KML. [KML Reference của Google](https://developers.google.com/kml/documentation/kmlreference#linestring) quy định bộ tọa độ longitude,latitude,altitude.
- Kiểm chứng: thực thi nguyên `BuildWgsCoordString` với stub trả sẵn tọa độ WGS84 `(105.5,21.25,10.125)`. en-US cho `105.50000000,21.25000000,10.125`; vi-VN/de-DE cho `105,50000000,21,25000000,10,125` (6 thành phần khi tách bằng dấu phẩy). Bằng chứng: [KML_LOCALE_REPRO.json](KML_LOCALE_REPRO.json). Kiểm chứng này không mô phỏng Map 3D projection.
- Nguồn gốc: định dạng phụ thuộc culture có trong legacy; helper mới vẫn mang lỗi vào các nhánh xuất mới.
- Hướng sửa: dùng `CultureInfo.InvariantCulture` hoặc serializer số XML nhất quán cho toàn bộ số được ghi vào KML, không thay global culture của AutoCAD. Tập trung helper để Point/LineString/Polygon và line width cùng tuân thủ.
- Acceptance: en-US/vi-VN/de-DE xuất cùng tọa độ/width; parse được point, line, hatch ngoài/trong và KMZ; mở trên trình đọc KML kiểm tra vị trí thực tế.

### R05 — P2 — AttributeReference trong block lồng không nhận transform của block cha

- File: `MyFirstProject/Civil Tool 2/13.AT_ExportKmlCustom_Helpers.cs`, dòng 580–589 trong `CollectBlockTextsRecursive`.
- Bằng chứng: khi đệ quy, `parentCtx` được truyền và `childCtx.Transform` được tính bằng transform cha × transform block hiện tại. Nhánh DBText/MText trong definition áp transform; nhánh AttributeReference lại gọi `BuildVectorTextOutlines(attRef, tr, null)` và dùng thẳng `attRef.Position` làm fallback ở mọi độ sâu.
- Tình huống: block ngoài được dịch/xoay/scale, chứa block con có attribute. Attribute của block con nằm trong không gian chứa block con, còn transform của các block tổ tiên bị bỏ qua. Hai instance block ngoài ở hai vị trí khác nhau có thể xuất attribute chồng cùng vị trí.
- Căn cứ hệ tọa độ: [Autodesk BlockTransform](https://help.autodesk.com/cloudhelp/2026/ENU/OARX-ManagedRefGuide/files/OARX-ManagedRefGuide-Autodesk_AutoCAD_DatabaseServices_BlockReference_BlockTransform.html). Kết luận là suy luận từ luồng transform và API; chưa đo kết quả trên bản vẽ thật.
- Hướng sửa: áp `parentCtx?.Transform` cho outline và fallback của AttributeReference; không áp lại transform của chính block hiện tại vì attribute đã ở không gian chứa reference. Giữ top-level như cũ. Kiểm tra riêng MText attribute nếu có.
- Acceptance: block đơn, block lồng 2/3 tầng, hai instance, dịch/xoay/nonuniform scale; attribute phải đi cùng geometry, top-level không bị transform hai lần. So sánh KML với điểm WCS đọc trong CAD.

## Điểm cần kiểm tra host, chưa tính là lỗi xác nhận

- **Q01**: `TongDaiLuongService.cs:48` gọi `Editor.Command("_UPDATEFIELD", options.TargetId)` không truyền chuỗi rỗng kết thúc chọn. Helper `UtilitiesCAD.CCreateText2` đã có `""`, còn `CCreateText` dùng biến DBText. Cần thực thi tất cả preset thay thế/tạo mới và kiểm tra command còn active, field cập nhật, rollback/cancel. Chưa có bằng chứng host để khẳng định lỗi runtime; không nhập Q01 vào 5 finding.
- **Q02**: các luồng Corridor bắt lỗi theo mục/rebuild rồi commit có thể cho kết quả một phần. Phải kiểm tra ít nhất một baseline/code không hợp lệ và thông báo tổng kết; không đồng nhất “đã Commit” với “mọi mục thành công”.
- **Q03**: xác minh Sample Line khi có station equation, UCS xoay và lựa chọn bị thay đổi sau preview. Kiểm tra hiện có không thay thế các ca này.

## Nợ kiến trúc, không trộn vào gói sửa hành vi

- 53 file trên 800 dòng và 247 phương thức trên 120 dòng trong toàn bộ production source; phần lớn là legacy. Trong file có thay đổi, 4 file còn vượt 800: `01.CAD.cs` (874), `31.AT_CapNhatMauVaPropertySet.cs` (1178), `CapNhatMauLayerForm.cs` (1245), `13.AT_ExportKmlCustom_Helpers.cs` (1016). Chi tiết vị trí trong STATIC_AUDIT.
- Có 14 tên ngoài mẫu prefix chuẩn: 10 tên/alias reloader và 4 tên palette legacy. Không đổi tên phá tương thích trong gói sửa lỗi. Giữ một CommandMethod trên mỗi phương thức mới.
- Inventory không chứng minh toàn bộ form legacy đã nhớ mọi option hay đúng DPI. Các nhóm mới có state riêng đã được đọc; kiểm thử UI host cần kiểm tra đóng bằng X/cancel, đổi drawing, ID bị xóa, tab order, DPI 125–200% và tương tác canvas.

## Bàn giao và tránh sửa chồng

- Codex sở hữu thư mục `docs/reviews` trong checkout Codex; Antigravity không sửa các file này.
- Gói đầu R01 + R02 đã gửi qua MCP project `autocad-api`, request key `autocad-review-20261119-r01-r02`; giới hạn file `MyFirstProject/Acad Tool/26.AT_CN_CopyNoiDungText.cs` và kiểm tra liên quan trong `tests/TextNumberingChecks/Program.cs` nếu cần. Lần kiểm tra gần nhất: pending, chưa read/claim, chưa có result.
- Gói R03 đã gửi, request key `autocad-review-20261119-r03-presets`, ưu tiên vì làm mất cấu hình. Gói R04–R05 đã gửi riêng, request key `autocad-review-20261119-r04-r05-kml`. Cả hai pending, chưa có kết quả; không mở rộng gói text sang các file này.
- Trạng thái mailbox được lưu tại [HANDOFF_STATUS.json](HANDOFF_STATUS.json). Chưa có workflow result nên không gọi accept; việc có bản sửa ngoài mailbox không thay thế bằng chứng kiểm thử host.
- Antigravity phải đối chiếu hash/phiên bản mới nhất trước sửa vì checkout chính đang có cả staged và unstaged changes của người dùng. Không ghi đè bằng bản snapshot của Codex.
- Chỉ báo gói hoàn tất khi có diff và kết quả kiểm chứng; tin đã gửi vào mailbox không đồng nghĩa Antigravity đã nhận hoặc sửa xong.

## Cách chạy lại và điều kiện nghiệm thu

1. Đối chiếu HEAD và hash trong SOURCE_SNAPSHOT/STATIC_AUDIT trước sửa. Báo cáo áp dụng cho snapshot được ghi, không tự áp kết luận sang phiên bản khác.
2. Tại checkout của mình: `powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1`. Script chỉ build plugin chính; build thêm `CAD_Reloader/CAD_Reloader.csproj` và `NetReload/NetReload.csproj` bằng `dotnet build -c Debug` nếu kiểm tra toàn solution. Output phải ở nhánh `worktrees/Autocad 2026_API_Codex` đối với Codex.
3. Chạy `dotnet run --project tests/<Suite>/<Suite>.csproj -c Release` cho PaletteChecks, TextNumberingChecks, TotalsChecks, CorridorSurfaceChecks, SampleLineMoveChecks. Một checkout chỉ có một build tại một thời điểm.
4. Script AST và harness tái hiện nằm tại `C:\Users\ltt01\AppData\Local\Temp\codex-autocad-review-cb45bbd5780a47a3a968c70d1b4bed32\Analyzer`; log build và 5 suite cùng thư mục cha. Bản lưu kèm: [audit-tool/README.md](audit-tool/README.md), [Program.cs](audit-tool/Program.cs), [Analyzer.csproj](audit-tool/Analyzer.csproj). Không dùng APPDATA thật.
5. Antigravity chạy trên bản vẽ thử đã sao lưu: các acceptance R01–R05, Q01–Q03, kiểm tra UI/cancel/undo/đổi drawing. Không chạy thao tác phá dữ liệu trên bản vẽ sản xuất để kiểm thử.
6. Trả diff giới hạn, base/current commit hoặc diff chưa commit, build/tests, kết quả host và phần chưa xác minh. Codex đối chiếu artifact thực tế trước khi chấp nhận. Không push/deploy/reload bởi Codex.

**Chặn nghiệm thu cuối:** MCP là mailbox và không tự khởi chạy AI bên kia. Hiện chưa có claim/result cho ba gói. Bản sửa R01–R02 đã được Codex kiểm tra độc lập ở mức mã/build/test; R03–R05 và toàn bộ ca CAD vẫn chưa có bằng chứng hoàn tất. Không tuyên bố đã triển khai hoặc toàn bộ 223 lệnh chạy đúng trong host.
