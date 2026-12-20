# Tám lệnh Civil 3D cho dự án đường — Kế hoạch triển khai

> **Dành cho người thực hiện:** Dùng `superpowers:subagent-driven-development` hoặc `superpowers:executing-plans` theo phương thức được chọn. Chỉ đánh dấu bước đã có bằng chứng kiểm tra.

**Mục tiêu:** Đưa 7 lệnh mới và 1 lệnh nâng cấp vào cùng plugin, dùng lại cho nhiều công trình mà không phụ thuộc thư mục của cuộc trò chuyện, dữ liệu Đồng Điền, Python hay MCP.

**Kiến trúc:** Giữ lệnh, biểu mẫu và dịch vụ theo quy ước của kho. Tách tính toán khỏi giao dịch Civil; dùng lại cùng một bộ hình học cho thiết kế, nắn, kiểm tra và cùng một bộ đọc cấu kiện cho tạo, kiểm tra Assembly. Xử lý DWG hàng loạt trên bản sao bằng Core Console, không tự thay đổi phiên CAD người dùng.

**Nền tảng:** C# `net10.0-windows`, x64, WinForms tiếng Việt, Civil 3D 2027, PowerShell 5.1. Giữ nguyên tham chiếu Autodesk.

**Thiết kế đã duyệt:** [2026-12-20-civil3d-tam-lenh-duong-design.md](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/docs/superpowers/specs/2026-12-20-civil3d-tam-lenh-duong-design.md). Đọc cùng [AGENTS.md](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/AGENTS.md) và [GEMINI.md](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/GEMINI.md).

## Mốc trước triển khai — 20/12/2026

- [x] Khôi phục riêng [NewCommand.ps1](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/NewCommand.ps1) và [BuildProject.ps1](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/BuildProject.ps1) từ `3efb27d` vào thư mục làm việc. So nội dung chuẩn hóa bằng Git, phân tích cú pháp và xác nhận không thay đổi chỉ mục.
- [x] Biên dịch plugin trước tích hợp: `0 Warning(s)`, `0 Error(s)`. Không nạp DLL vào phiên người dùng. Đây không phải DLL của tám chức năng mới.
- [x] Mốc trước thay đổi: `CommandCatalogChecks` 51; `PaletteChecks` 26; `WinFormsUiChecks` 133; `RuntimeSafetyChecks` 604.890 phép kiểm; `NtdChecks` bộ tổng hợp đạt; `CatalogChecks` 101 phép kiểm sau khi truyền đúng hai thư mục. Chưa kiểm thử các chức năng mới.

## Quy tắc áp dụng cho mọi phần

- Thực hiện trên đúng checkout được phân công. Không dùng checkout Codex, không chạy đồng thời hai bản build cùng checkout. Không ghi đè tệp nguồn, DWG mẫu, PKT, hồ sơ đang mở hay thay đổi chưa lưu. Trước từng phần đối chiếu `git status`, nội dung tệp liên quan và nhật ký thay đổi của người dùng. Không reset, clean, tự push hay reload.
- Các tệp `ChuyenNtdService.Build.cs`, `ChuyenNtdService.Review.cs` và tài liệu NTD hiện có thay đổi riêng. Giữ nguyên; nếu yêu cầu mới buộc phải chạm vào thì rà từng đoạn, không gộp thay đổi có sẵn vào phần bàn giao. Không lấy hình học thử làm cấu hình mặc định.
- Một người điều phối thực hiện việc đăng ký, chạy build và thử Civil, tuần tự theo từng phần. Đừng sinh cả 7 khung rồi phát hành. Với mỗi dòng **mới** trong bảng dưới, dùng `powershell -ExecutionPolicy Bypass -NoProfile -File .\NewCommand.ps1 -Name <Tên> -BaseName <Base> -Title "<Tiêu đề>" -Group <Nhóm> -Register` khi đến phần tương ứng. Không `-Force`. Kiểm tra thay đổi cả hai danh mục. Xóa hành vi mẫu đổi layer, không để lệnh mẫu đi vào bản phát hành.
- Mỗi thư mục mới là `MyFirstProject/Commands/<tiền tố>/<Base>/`: `<Tên>.Command.cs`, `<Base>Options.cs`, `<Base>Service.cs`, `<Base>Form.cs`, `<Base>Form.Layout.cs`, `<Base>Form.Settings.cs`. Tách `Service.<Chủ đề>.cs` khi cần. Giữ hạn mức lần lượt 80/150/400/400/300/200 dòng; phương thức hướng tới 60, tối đa 120 dòng. Thuật toán dùng chung ở `MyFirstProject/Shared/`.
- Một `CommandClass`, một `CommandMethod` cho mỗi tên. `CommandGuard.Run` mở `Application.ShowModalDialog` và gọi dịch vụ. Dùng `FormBuilder`, `FieldGroup`, `DrawingComboBoxes`, `PersistentState`, nút ≥40 px, nhãn tiếng Việt, tooltip, thứ tự Tab, Enter/Esc, trạng thái bận/hủy. `SaveCurrentSettings` và `RestoreLastSettings` giữ tham số, bảng chọn, kích thước cửa sổ theo phiên. Kiểm tra `PersistentState.IsAlive(id, db)` trước khôi phục/chạy. Không ghi nhớ chấp thuận ghi tệp hoặc quyền nạp PKT. Dùng `ed.StartUserInteraction(form)` khi chọn trên bản vẽ.
- Chỉ truyền dữ liệu thuần qua `await`; không giữ `Transaction`, `DBObject` hoặc quyền khóa qua thao tác UI. Ghi đúng tài liệu được chọn, `OpenMode.ForWrite` trước sửa, commit sau khi kiểm tra, hủy thì bỏ giao dịch. Mặc định các lệnh kiểm tra chỉ đọc. Không ghi DREF, không mở bản đang khóa lần hai. Dữ liệu thiếu không được coi là đạt.
- Trước mỗi phần: thêm phép thử thất bại vì hành vi còn thiếu, ghi rõ nguyên nhân; không coi lỗi thiếu đối số/cấu hình là phép thử hợp lệ. Sau mỗi lần sửa mã: chạy quy trình build chuẩn bên dưới, kiểm thử phần liên quan rồi rà thay đổi. Giữ kết quả theo từng phần, không đưa tệp tạm, DLL, tệp khóa hay dữ liệu nghề nghiệp vào Git.

| Tên lệnh | Base hoặc nơi sửa | Nhóm | Tiêu đề |
|---|---|---|---|
| `CT_Tao_Cong_Trinh` | `TaoCongTrinh` | C10 | Tạo hồ sơ công trình |
| `CT_Chuyen_NTD_Hang_Loat` | `ChuyenNtdHangLoat` | C7 | Chuyển NTD hàng loạt |
| `CTA_Thiet_Ke_Tim_Tuyen` | `ThietKeTimTuyen` | C1 | Thiết kế tim tuyến |
| `CTA_Kiem_Tra_Tim_Tuyen` | Có sẵn, giữ đăng ký | C1 | Kiểm tra tiêu chuẩn bình đồ tuyến |
| `CTA_Nan_Tuyen_Tranh_Chuong_Ngai` | `NanTuyenTranhChuongNgai` | C1 | Nắn tuyến tránh chướng ngại |
| `CT_Tong_Hop_Data_Shortcuts` | `TongHopDataShortcuts` | C10 | Tổng hợp Data Shortcuts |
| `CTC_Tao_Mat_Cat_Dien_Hinh` | `TaoMatCatDienHinh` | C3 | Tạo mặt cắt điển hình |
| `CTC_Kiem_Tra_Assembly` | `KiemTraAssembly` | C3 | Kiểm tra Assembly |

## Năm rủi ro cần rà soát

| Rủi ro | Kết quả yêu cầu | Phần |
|---|---|---|
| Đích trùng sau chuẩn hóa tên, đường dẫn trỏ ra ngoài, xuất hiện tệp khóa giữa hai bước | Không ghi đè; báo đúng đường dẫn và hàng | 1, 2, 6 |
| Đỉnh chỉ đổi hướng không có mặt cắt và cọc trùng lý trình khác Z | Không phát sinh PVI/TIN giả; không tự dịch cọc | 2 |
| Khóa PI bị hiểu nhầm là bắt buộc tim đi qua; cung thiếu tiếp tuyến hoặc tiếp xúc biên giữa mẫu | Loại phương án không thỏa và nêu nguyên nhân | 3, 4, 5 |
| Cùng tên nhưng khác nguồn DREF, dừng giữa công đoạn phát hành | Không đổi liên kết cũ; báo phần đã phát hành, phục hồi dự án ban đầu | 6 |
| Gói PKT bị đổi hoặc điểm móc cùng mã, liên kết mở rộng bằng 0 | Không nạp sai phiên bản; kiểm theo hình học thực và tham số | 7, 8 |

## Các phần triển khai

### 1. Hồ sơ công trình và bảo vệ đường dẫn

**Tệp:** nhóm `CT/TaoCongTrinh`; tạo `MyFirstProject/Shared/Cad/OutputPaths.cs`, `tests/RoadWorkflowChecks/RoadWorkflowChecks.csproj`, `tests/RoadWorkflowChecks/Program.cs`, `tests/RoadWorkflowChecks/ProjectChecks.cs`. Bộ kiểm thử console liên kết trực tiếp mã thuần, không cần DLL Autodesk.

- [x] Viết `ProjectChecks.Run()` với `Check(Preview(empty).CreateCount == 10)`, `Check(Preview(existing).CreateCount == 0)`, `Throws` cho `..`, `CON`, `NUL.txt`, tên kết thúc dấu chấm, đường dẫn tuyệt đối lồng trong tên và liên kết chuyển hướng ra ngoài. Kiểm cảnh báo cho cùng dữ liệu ở hai nhóm, bỏ qua tệp trùng nội dung trong cùng đích, từ chối cùng tên khác nội dung và `.dwl`/`.dwl2`.
- [x] Chạy `dotnet run --project tests/RoadWorkflowChecks -- project`; xác nhận thiếu hành vi. Tạo lệnh theo bảng. Thêm `OutputPaths.Child(string root, string relative): string` và `OutputPaths.RequireNew(string fullPath): void`. So đường dẫn đầy đủ kèm phân cách thư mục, kiểm tra các thư mục trung gian; phân biệt liên kết đổi đích với tệp đồng bộ thông thường.
- [x] `TaoCongTrinhService.Preview(TaoCongTrinhOptions): ProjectPlan` liệt kê việc làm, bỏ qua, xung đột và dấu vân tay. Mặc định từ `01_Phap_ly`, `02_Tai_lieu_dau_vao`, `03_Khao_sat`, `04_Mo_hinh_Civil3D`, `05_Ban_ve_thiet_ke`, `06_Thuyet_minh`, `07_Khoi_luong`, `08_Du_toan`, `09_Ho_so_ban_giao` đến `10_Luu_tru`, cho đổi trước khi chạy.
- [x] `Apply(ProjectPlan, CancellationToken): ProjectResult` chỉ sao chép tệp đã chọn, kiểm lại trước khi chuyển tệp tạm sang đích bằng chế độ không ghi đè. Không xóa thư mục có sẵn khi hủy. Chạy lại `project` và `CommandCatalogChecks`, yêu cầu mã ra 0.

### 2. NTD hàng loạt

**Tệp:** nhóm `CT/ChuyenNtdHangLoat`, `MyFirstProject/Commands/CT/ChuyenNtd/ChuyenNtdOptions.cs`, `MyFirstProject/Commands/CT/ChuyenNtd/Core/NtdCore.cs`, `tests/NtdChecks/Program.cs`, `tests/RoadWorkflowChecks/BatchChecks.cs`.

- [x] Thử NTD gồm hai mặt cắt đủ phía và một đỉnh chỉ đổi hướng giữa chúng: `Check(m.Axis.Length == 3 && m.Profile.Length == 2 && m.Centers.Length == 2 && m.Sections.Length == 2)`. Thử thiếu một phía, hai Z xung đột, đích phân biệt chỉ bằng hoa/thường, cọc đầu/cuối thiếu cao độ hợp lệ, hủy sau tuyến đầu. Chạy `NtdChecks` và `RoadWorkflowChecks -- batch` để xác nhận chênh lệch hiện tại.
- [x] Tạo lệnh theo bảng, lưới mỗi hàng có thông số `ChuyenNtdOptions` riêng. Bổ sung đường gọi `Prepare(CancellationToken token, bool measuredOnly)` và tham số tương ứng của `NtdCore.Parse`; giữ đường gọi đơn cũ. Trong nhánh hàng loạt tách trục và góc khỏi PVI, tâm đo và điểm TIN **trước khi lập biên**. Nếu đầu/cuối không đủ số liệu cho bộ dựng hiện tại, từ chối hàng và báo cọc, không ngoại suy. Chỉ cho phép tách bậc khi chọn rõ, đúng quy tắc kiểm chứng hiện hành. Không dựa vào thứ tự thư mục để định vị tuyến.
- [x] `ChuyenNtdHangLoatService.RunAsync(IReadOnlyList<ChuyenNtdOptions>, IProgress<string>, CancellationToken): Task<IReadOnlyList<BatchResult>>` kiểm trùng nguồn/đích, khóa, tọa độ và hệ cục bộ. Gọi tuần tự `ChuyenNtdService.ExecuteAsync(options, model, progress, token)`. Trạng thái riêng từng hàng, giao tệp sau khi mở lại thành công. Hủy không xóa DWG đã đạt. Xác minh lệnh đơn cũ còn hoạt động, `NtdChecks` và `batch` đạt.

### 3. Tim thiết kế độc lập

**Tệp:** nhóm `CTA/ThietKeTimTuyen`, `MyFirstProject/Shared/Geometry/RoadCurves.cs`, `MyFirstProject/Shared/Civil/RoadAlignmentWriter.cs`, `tests/RoadWorkflowChecks/CurveChecks.cs`.

- [x] `CurveChecks.Run()`: với góc 90°, R=100 m, không chuyển tiếp, `Near(tangent,100)` và `Near(arc,50*Math.PI)`. Với hai cong có tổng tiếp tuyến lớn hơn cạnh chung phải từ chối. Kiểm tra góc gần 0, quay ngược, đỉnh lặp, phần tròn bằng 0, phía trái/phải, và điểm PI bắt buộc đi qua không trùng đường cong. Chạy `RoadWorkflowChecks -- curves` trước khi viết bộ tính.
- [x] `RoadCurves.Evaluate(IReadOnlyList<RoadVertex> vertices, RoadLimits limits): CurvePlan`. Các kiểu thuần đặt ở `Shared/Geometry/RoadGeometryModels.cs`: `RoadVertex` chứa XY, R, Ls mỗi đầu, loại khóa và dung sai; `RoadLimits` lấy số từ `StandardFactory.GetAllStandards()` và `IDesignStandard.GetParameters(speed)` sau chọn. `CurvePlan` giữ đỉnh, hướng, độ dài đoạn thẳng còn lại, thông số cung, lỗi và cảnh báo. Ls=0 tính cong tròn; hai clothoid đối xứng kiểm chiều dài phần tròn `R*abs(delta)-Ls` với delta tính bằng radian. Tính tọa độ tiếp đầu/cuối có dịch chuyển do clothoid. Không bỏ đỉnh hoặc thay bán kính ngầm.
- [x] Tạo lệnh theo bảng. Cho chọn tim đoạn thẳng hoặc polyline thẳng theo thứ tự, chặn bulge và hình học không hỗ trợ. Xem bảng PI, khóa vị trí, bán kính, chuyển tiếp, cảnh báo. `RoadAlignmentWriter.Create(Database db, Transaction tr, CurvePlan plan, string name, ObjectId layer, ObjectId style, ObjectId labelSet): ObjectId` dùng `AddFixedLine`, `AddFreeCurve`, `AddFreeSCS`, không thay tim nguồn. Đọc lại điểm đầu/cuối, R, Ls, tính liên tục và các ràng buộc trước commit. Kiểm thử `curves` và một bản sao Civil có cả cung tròn và SCS.

### 4. Nâng cấp lệnh kiểm tra tim, không tạo tên mới

**Tệp:** chỉnh tại chỗ `MyFirstProject/Menu form/KiemTraTimTuyenForm.cs`, bổ sung `KiemTraTimTuyenForm.Survey.cs` cùng thư mục, `MyFirstProject/Shared/Geometry/RoadAudit.cs`, `tests/RoadWorkflowChecks/AuditChecks.cs`. Giữ đăng ký ở `MyFirstProject/Civil Tool/33.CTA_KiemTraTimTuyen.cs` và mục C1 cũ.

- [x] `AuditChecks.Run()`: `Check(!Below(249.9999999997,250,1e-6))`, `Check(Below(249.99,250,1e-6))`; thử dải thiếu TIN 10–12 và 20, bước 1, kết quả hai khoảng và bốn mẫu, không phải bốn mét. Kiểm cuối lẻ và bước bằng 0. Chạy `RoadWorkflowChecks -- audit` để thấy lỗi trước khi sửa.
- [x] `RoadAudit.Evaluate(IReadOnlyList<AxisSample> samples, double tolerance): AuditFinding[]`. Ghi riêng lỗi nối, chêm cùng/ngược chiều, độ lệch ngang gần nhất, thiếu TIN và tiêu chí chưa kiểm. Bổ sung nguồn so sánh, TIN, bước, nơi xuất CSV UTF-8 và đơn vị vào biểu mẫu hiện tại; dùng dãy mẫu có chặn theo chỉ số (tối đa 100.000 khoảng), lấy cả hai đầu, điểm nối và cuối lẻ. Xử lý phương trình cọc hoặc từ chối rõ. Phân biệt ra ngoài TIN với lỗi API.
- [x] Giữ kiểm tra siêu cao, line/arc/spiral/SCS, bộ lọc, lựa chọn và nút đánh dấu riêng. Thử `audit` và kiểm tra mã giao dịch chỉ đọc, xuất CSV bằng `CreateNew`. Chưa bấm nút xuất bằng tay.

### 5. Nắn tránh chướng ngại có kiểm soát

**Tệp:** nhóm `CTA/NanTuyenTranhChuongNgai`, `MyFirstProject/Shared/Geometry/RoadClearance.cs`, `tests/RoadWorkflowChecks/ClearanceChecks.cs`. Dùng `CurvePlan` và bộ ghi của phần 3.

- [x] `ClearanceChecks.Run()`: tim cắt qua đa giác giữa hai mẫu; tim nằm trọn bên trong; hai biên đảo chiều chưa duyệt; biên tự cắt; tiếp xúc đầu khép; đỉnh khóa; không có phương án. Ví dụ bề rộng nửa nền 4,5, đắp 2, hệ số ngang 1,5: `Near(halfWidth,7.5)` trước cộng rãnh, mở rộng và hành lang. Chạy `RoadWorkflowChecks -- clearance`.
- [x] Tạo lệnh theo bảng. `RoadClearance.Search(CurvePlan original, AvoidanceOptions options, CancellationToken token): AvoidanceResult` với khoảng lý trình, đa giác, điểm giữ, giới hạn, bước dịch, sai số dây và bề rộng từng phía. Có giới hạn số phương án, báo đạt giới hạn chứ không kết luận vô nghiệm toàn cục. Tạo đường biên từ hai mép chỉ khi xác nhận hướng và cạnh khép. Kiểm nằm trong, giao, khoảng cách đoạn–đoạn và phần cong chia theo sai số có trừ dự phòng. Loại vi phạm, xếp lệch tăng và khoảng hở giảm, kèm lý trình vướng, không coi kịch bản đào đắp là địa hình thật.
- [x] Xem trước rồi xác nhận riêng, kiểm lại tim thực trước commit. Khi không tìm được phương án, hủy hoặc nguồn đổi thì không ghi. Thử `clearance`, `curves`, `audit` và bản sao Civil; so dấu vân tay nguồn, không sửa vật cản.

### 6. Tổng hợp bằng Data Shortcuts

**Tệp:** nhóm `CT/TongHopDataShortcuts`, thêm `TongHopDataShortcutsService.Console.cs`, `TongHopDataShortcutsService.Publish.cs`, `TongHopDataShortcutsService.Verify.cs`; `MyFirstProject/Extensions/Civil3DToolsExtensionApplication.cs` chỉ thêm nhánh tiến trình con phân biệt với NTD nếu cần. `tests/RoadWorkflowChecks/ShortcutChecks.cs`.

- [x] `ShortcutChecks.Run()`: cùng tên nhưng khác đường dẫn/handle không được tái sử dụng; cùng khóa thì giữ; thiếu tim mẹ không cho xuất profile; nguồn khóa hoặc thay đổi, tệp đích có sẵn, hủy giữa chừng, lỗi phục hồi phải được báo. Chạy `RoadWorkflowChecks -- shortcuts`.
- [x] Tạo lệnh theo bảng. `Preview(ShortcutJob job): ShortcutPlan` ánh xạ dự án, đường dẫn thực, loại, tên, handle và phụ thuộc, không giữ `ObjectId` qua DWG. Người dùng chọn rõ tệp nguồn, mẫu sạch hoặc bản nền chỉ chứa tham chiếu, dự án mới/có sẵn, đích mới. Liệt kê thao tác sẽ thay đổi trước khi người dùng đồng ý.
- [x] `RunAsync(ShortcutPlan plan, IProgress<string> progress, CancellationToken token): Task<ShortcutResult>` tuần tự phiên Core Console với công việc ràng buộc đường dẫn và giai đoạn. Mở nguồn đã lưu và không khóa để phát hành đúng đối tượng bằng `AssociateDSProject(...,false)`, `CreateDataShortcutManager`, `SaveDataShortcutManager`; không QSAVE nguồn, không lấy đường dẫn tạm làm đường dẫn shortcut. Dựng đích trên bản sao bằng `CreateReference` theo phụ thuộc. Phục hồi thư mục/dự án ban đầu trong `finally`, không sửa XML, báo riêng danh sách đã phát hành nếu dừng. Không tự dùng dự án đang mở khi chưa xác nhận danh tính.
- [x] Mở lại bản đích, xác minh `IsReferenceObject`, `IsReferenceValid`, `!IsReferenceStale`, nguồn tồn tại và đúng khóa; không mang tim cục bộ, khung trắc, Assembly hay nét minh họa. Chạy `shortcuts` và thử dự án cách ly, so hiện trạng dự án thật trước/sau. Không phát hành khi kiểm tra thất bại.

### 7. Đọc và kiểm tra Assembly

**Tệp:** nhóm `CTC/KiemTraAssembly`, `MyFirstProject/Shared/Civil/AssemblyReader.cs`, `MyFirstProject/Shared/Geometry/AssemblyAudit.cs`, `tests/RoadWorkflowChecks/AssemblyChecks.cs`.

- [x] `AssemblyChecks.Run()`: hai lề trùng mã điểm nhưng chỉ điểm ngoài đúng; một vùng hở hoặc diện tích 0 phải bị báo; link dài 0 chỉ được giải thích nếu đúng mở rộng bằng 0; cấu kiện lạ báo chưa đối chiếu. Kiểm tra mô hình đối xứng và bất đối xứng. Chạy `RoadWorkflowChecks -- assembly`.
- [x] Tạo lệnh theo bảng. `AssemblyReader.Read(Database db, Transaction tr, ObjectId id): AssemblySnapshot` lấy điểm về cùng hệ tọa độ, quan hệ cha, móc, phía, mã, trạng thái, tham số, Links và Shapes. `AssemblyAudit.Check(AssemblySnapshot snapshot, AssemblyRequirements requirements, double tolerance): AssemblyFinding[]` đối chiếu đồ thị điểm/biên, vùng kín, diện tích và quy cách. Hai kiểu báo cáo: cấu trúc chung và theo bộ tham số có ánh xạ.
- [x] Đọc báo cáo theo cấu kiện, chỉ đọc. Chạy `assembly` với móc sai và kiểm tra hai Assembly thật sáu cấu kiện khi mở lại. Móc sai đã thử bằng dữ liệu thuần, chưa tạo DWG lỗi.

### 8. Tạo mặt cắt điển hình từ PKT được phép

**Tệp:** nhóm `CTC/TaoMatCatDienHinh`, `MyFirstProject/Shared/Civil/Catalogs/RoadPackageProfile.cs`, `tests/RoadWorkflowChecks/PackageChecks.cs`. Không sửa chính sách `ValidatedCatalogPackage.Open` của thư viện Autodesk.

- [x] `PackageChecks.Run()`: chặn tên gần giống sai SHA-256, chỉnh gói sau khi xem trước, đường dẫn thành viên bất hợp lệ, gói chứa mã ngoài phạm vi, sai đơn vị, điểm gắn thiếu, không xác nhận tin cậy. Chạy `RoadWorkflowChecks -- packages` và `CatalogChecks`.
- [x] Tạo lệnh theo bảng. `RoadPackageProfile.Open(string path, string role, bool confirmed): RoadPackageProfile` trả gói đã kiểm. `RoadPackageProfile` triển khai `IDisposable`, cung cấp `OriginalPath` và giữ luồng chỉ đọc trong suốt lúc nạp. Ánh xạ đúng ba SHA-256 và tham số ghi trong thiết kế, xác nhận tin cậy riêng từng lần. Không thay tùy chọn bảo mật của Civil, không chạy gói lạ, không sao chép thư viện vào kho mã.
- [x] `TaoMatCatDienHinhService.Create(Database db, Transaction tr, TaoMatCatDienHinhOptions options): ObjectId` kiểm hai cài đặt mét, tên và style, dùng `AssemblyCollection.Add` và `ImportSACSubassembly`. Gắn từng bên theo chuỗi tim → `P_MD` → mép lề ngoài → taluy; kiểm tọa độ sau `Run`, không chọn theo mã đơn lẻ. Cho nhập chiều rộng, dốc, lớp và thông số từng bên theo khả năng gói. Đọc lại bằng phần 7 trước commit. Không dựng Corridor, không tự gán TN hoặc xác nhận đủ điều kiện thi công.
- [x] `packages` và `assembly` phải đạt. Thử trên bản sao: 2 nhóm, 6 cấu kiện, 6 vùng kín; khi chọn mẫu 9 m thì kiểm ±3,50 và ±4,50 m. Đổi bề rộng một bên và kiểm lại vị trí móc để loại trường hợp mã hóa cứng.

## Kiểm tra tích hợp và bàn giao

- [x] `tests/RoadWorkflowChecks` dùng `Main(string[] args): int`, không đối số chạy tất cả; tên nhóm `project`, `batch`, `curves`, `audit`, `clearance`, `shortcuts`, `assembly`, `packages`. Báo mã khác 0 khi sai hoặc không biết tên nhóm. Mỗi `*Checks.Run()` kiểm dữ liệu tạo tạm, không cần kho hồ sơ cá nhân. Các `Check`, `Near`, `Throws` trong ví dụ là hàm xác nhận của chương trình kiểm thử.
- [x] Kiểm tra danh mục ở `MyFirstProject/Menu form/ToolPaletteDataReader.cs` và `MyFirstProject/Menu form/ToolPalette.json`: 8 tên đúng nhóm, mỗi tên 1 lần, tăng đúng 7 lệnh, không `TODO` đổi layer, không trùng tên, không đổi lệnh cũ. Đã khởi tạo cả tám biểu mẫu trong Core Console. Đổi tệp, hủy thao tác chọn trên bản vẽ, khôi phục lựa chọn và DPI cao cần kiểm tra trực tiếp.
- [x] Chạy lần lượt từ thư mục gốc, dừng nếu có lỗi. Đường dẫn `dotnet` ưu tiên bản của người dùng. Không tự nạp lại DLL.

```powershell
$env:DOTNET_ROOT = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet" } else { 'C:\Program Files\dotnet' }
$env:Path = $env:DOTNET_ROOT + ';' + $env:Path
powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1
if ($LASTEXITCODE) { throw 'Build lỗi' }
foreach ($suite in 'RoadWorkflowChecks','CommandCatalogChecks','NtdChecks','PaletteChecks','WinFormsUiChecks','RuntimeSafetyChecks') {
  dotnet run --project "tests\$suite\$suite.csproj" -c Debug --no-launch-profile
  if ($LASTEXITCODE) { throw $suite }
}
$cat = Join-Path $env:TEMP ('Civil8-Catalog-' + [guid]::NewGuid().ToString('N'))
dotnet run --project tests\CatalogChecks\CatalogChecks.csproj -c Debug --no-launch-profile -- 'C:\ProgramData\Autodesk\C3D 2027\enu' $cat
if ($LASTEXITCODE) { throw 'CatalogChecks' }
```

- [x] Ghi nhận `0 Error(s)`, đường dẫn DLL thực, so kết quả với mốc trước tích hợp. Thử Civil 3D trên bộ dữ liệu giả định độc lập trước. Chỉ khi được phép dùng bản sao Đồng Điền: so 364 cọc, 5.034 điểm, 20 + 3 tham chiếu và 40 đường cong với đúng bộ đỉnh đã duyệt. Không suy từ kiểm thử .NET ra kết quả Civil 3D.
- [x] Soạn hướng dẫn tiếng Việt cho từng lệnh trong `MyFirstProject/Documentation/`, ví dụ dự án thứ hai, báo cáo giới hạn, các kiểm tra chưa thực hiện và cách khôi phục sau khi phát hành một phần. Rà `git diff --check`, `git status`, bảo toàn mã NTD có sẵn. Chỉ commit cục bộ khi được phép, giới hạn đúng phạm vi; không push, không đưa tệp nhị phân, hồ sơ hay tệp nạp DLL vào commit.

## Kết quả kiểm tra ngày 20/12/2026

- [Hướng dẫn đủ tám lệnh](../../../MyFirstProject/Documentation/Quy_trinh_8_lenh_duong.md). Nền `3efb27d`. Bản DLL x64 được kiểm có SHA-256 `381008C3BDF7C4D3E49308B422910408781AB7B96E37EFD4A3BB9B4A492B1F14`. Bản kiểm: `Civil3D_Tools_bhsb4wccht4.dll` và `Civil3D_Tools.dll` trùng nội dung tại thời điểm bàn giao.
- Build `-LowMemory`: 0 cảnh báo, 0 lỗi. Tám nhóm RoadWorkflowChecks, NtdChecks và các bộ kiểm tra danh mục lệnh (51), Palette (26), WinForms (133), RuntimeSafety (604.890), Catalog (101) đều đạt. Có dùng ba PKT thật. Thử lại cho thấy hai đoạn gần song song có hộp bao rời không còn bị tính là tự cắt; kiểm tra giao thật vẫn đạt.
- Civil 3D 2027 Core Console: chạy các dịch vụ và bộ đọc thực trên hai tuyến tổng hợp nhân tạo, không chạy lệnh tương tác trên bản vẽ sản xuất. Mỗi tuyến 400 m, 3 đỉnh, 16 PVI, 16 mặt cắt và 48 điểm. Mở lại tim SCS + cong tròn và tim nắn; hai Assembly có 3 hoặc 5 lớp mỗi bên. Tám tham chiếu mới và tám tham chiếu dùng lại ở lượt thứ hai, đối chiếu nguồn sau khi chạy, không ghi lại hai DWG nguồn. Không có lỗi phục hồi dự án được báo.
- Đã xử lý các vấn đề phát hiện khi thử thật: chiếu hữu hạn thay GetClosestPointTo, chêm 0 giữa hai cong độc lập, tham số Vertical riêng của gói mặt đường, danh mục dự án mới trống. Đối soát cả đỉnh cọc và tam giác TIN, chặn rõ con cục bộ dưới tim DREF, kiểm tra khả năng phục hồi ngay khi xem trước.
- Giới hạn: không chạy lại trên hồ sơ Đồng Điền; chưa kiểm trực quan bố cục, DPI, thao tác chọn trên màn hình, đổi tài liệu, hủy và khôi phục thiết lập trên giao diện Civil đầy đủ. Móc sai và một số tình huống lỗi/hủy được kiểm bằng dữ liệu thuần. Không dùng số liệu thử để kết luận đủ tiêu chuẩn thi công.
