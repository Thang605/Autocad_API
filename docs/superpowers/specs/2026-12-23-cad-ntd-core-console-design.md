# Thiết kế pipeline thiết kế đường từ CAD tim tuyến và NTD

**Ngày:** 2026-12-23  
**Trạng thái:** Chọn A, cập nhật ngày 24/12/2026 theo mô tả điểm đầu và phương tuyến đầu tiên  
**Phạm vi:** Core Console + Civil 3D Managed .NET API; COM/ActiveX chỉ fallback; MCP không nằm trong worker tự động.

## 0. Quyết định triển khai ngày 24/12/2026 (ưu tiên hơn các mục dự kiến bên dưới)

Mở rộng lệnh CT_Chuyen_NTD_Hang_Loat, không tạo lệnh trùng. DWG độc lập, đọc Model trên bản sao trong Core Console 2027, không dùng bản đang mở. Nguồn CAD quyết định điểm đầu WCS và phương vị từ Bắc thuận chiều kim đồng hồ. Cặp tệp chỉ ghép theo từng hàng người dùng chọn, không suy theo tên. Hai phạm vi tách biệt, không tự đổi khi có lỗi:

- **Gốc và hướng đầu** (mặc định theo yêu cầu): lấy XY đầu và phương đoạn thẳng đầu theo chiều đối tượng. Dùng LINE, đa tuyến mở hoặc Alignment cục bộ bắt đầu bằng đoạn thẳng. Không so chiều dài đoạn chỉ hướng với chiều dài tuyến. Từ đó NTD quyết định bước lý trình và góc (π − góc POLE); tại đỉnh dùng phân giác. Không suy cung, không khẳng định khớp vị trí còn lại của DWG.
- **Toàn tim CAD** (A với tim đầy đủ): chọn rõ ràng. Dùng đường thẳng/đa tuyến đoạn thẳng hoặc Alignment theo khả năng RoadAlignmentReader (kể cả cung và SCS đối xứng). Tim mới độc lập giữ nguyên các phần tử hình học. Lý trình 0 tại đầu, kiểm tra chiều dài và miền, cấm co giãn, ngoặt theo CAD; NTD chỉ cung cấp lý trình, cao độ, offset trái/phải. Kiểm tra XY tại cọc bằng PointLocation sau mở lại. Không lấy góc NTD thay hình học CAD. Không tự nhận diện chiều ngược nếu không có mốc độc lập.

Trong cả hai trường hợp, từ chối nhiều ứng viên khi thiếu handle, điểm trùng, sai đơn vị, nguồn đổi, tệp khóa. Đọc một lần trong Core Console riêng trước khi dựng; worker không cần UI/MCP/COM. Giữ nguyên khả năng nhập tay, cục bộ và chọn hai điểm không dùng DWG rời. Không thay đổi giao dịch của lệnh đơn. Đầu ra là **mô hình khảo sát**, chưa phải đường đỏ hay Corridor.

## 1. Ý định

Tự động hóa việc chuyển một cặp **file CAD tim tuyến + file `.ntd`** thành một DWG Civil 3D riêng, có mô hình khảo sát và các đối tượng liên kết cần cho bước thiết kế tiếp theo. Quy trình phải chạy được theo lô, không sửa file nguồn/mẫu, không ghi đè kết quả đã tồn tại và có hậu kiểm mở lại DWG trước khi phát hành.

CAD là nguồn hình học tim tuyến. NTD là nguồn POLE, station, cao độ và mặt cắt. Không được âm thầm thay tim CAD bằng tim suy ra từ NTD.

## 2. Mục tiêu

- Nhận một hoặc nhiều hàng đầu vào: CAD tim, NTD, mã tuyến, mẫu DWG, đích DWG và cấu hình định vị.
- Đọc và xác minh hình học tim CAD bằng `RoadAlignmentReader`.
- Parse NTD bằng `NtdCore`, giữ các POLE hợp lệ và xử lý station trùng theo chính sách đã có.
- Thêm bước `InputBinding/RouteMatch` read-only: kiểm tra station range, chiều dài, endpoint, hướng, `PointLocation`, đơn vị mét và sai số ghép CAD–NTD.
- Dựng DWG trên bản sao bằng Civil 3D Core Console child, sử dụng đúng `Civil3DToolsExtensionApplication` và `NtdDrawing.RunChild()`.
- Tạo Alignment từ CAD, Profile tự nhiên, TIN/breakline/boundary, SampleLineGroup, Section, ProfileView và SectionView theo style thật của mẫu.
- Mở lại DWG kết quả, hậu kiểm hình học và style; chỉ chuyển sang thư mục kết quả khi đạt.
- Xuất nhật ký trạng thái từng hàng và dọn job tạm chưa publish.
- Cho phép pha Data Shortcuts riêng sau này; pha đó chỉ phát hành Alignment, Surface, Profile và SampleLineGroup.

## 3. Không thuộc phạm vi bản đầu

- Không tự tạo đường đỏ thiết kế, bán kính cong mới, siêu cao, PKT/Assembly, Corridor, cầu/cống, mô phỏng thủy lực/xói/địa chất/chịu lực hay khối lượng hoàn thiện.
- Không dùng cao độ khảo sát để điền hàng thiết kế.
- Không sửa DWG nguồn, NTD nguồn, mẫu gốc hoặc Data Shortcuts project đang dùng.
- Không dùng MCP để tạo/sửa mô hình trong worker. MCP chỉ có thể được dùng ở tương lai cho inspect/preview có người duyệt.
- Không dùng COM thay Core Console khi thao tác tương ứng được hỗ trợ bởi .NET/Core Console.

## 4. Các phương án và quyết định

### Phương án A — Core Console + .NET API (được chọn)

Bộ điều phối tạo job tạm, gọi Civil 3D Core Console với DLL đúng assembly, child startup chạy `NtdDrawing.RunChild()`, dựng trên bản copy, mở lại audit rồi publish. Đây là đường chính vì tương thích với `ChuyenNtdService`, chạy batch và không phụ thuộc UI.

### Phương án B — COM/ActiveX desktop (fallback)

Chỉ dùng khi một thao tác không thể hoàn tất ổn định trong Core Console, chẳng hạn bước cần document/UI đầy đủ hoặc một API legacy. COM phải chạy STA, gắn vào phiên Civil 3D đã được người dùng mở, có timeout, kiểm soát dialog và khôi phục trạng thái. Không chạy song song nhiều phiên cùng một host.

### Phương án C — MCP worker (không chọn)

Không dùng cho worker tạo mô hình vì thêm lớp phụ thuộc bridge/quyền và không cần thiết khi Core Console/.NET đã có trong project.

## 5. Quy trình xử lý

### 5.1. Preflight

Mỗi hàng được kiểm tra độc lập:

- CAD, NTD, template tồn tại và có thể đọc; source không đang bị khóa.
- Đích chưa tồn tại và không có DWL/DWL2 liên quan.
- Mã tuyến, source và destination không trùng trong cùng batch.
- Template là bản đóng, hệ mét, không Xref và có đúng các đối tượng/style khảo sát cần thiết.
- Ghi hash/thời điểm đầu vào để phát hiện source thay đổi trước publish.

### 5.2. InputBinding/RouteMatch

1. Mở CAD ở chế độ read-only.
2. Đọc Polyline/3D Polyline/Alignment thành `CurvePlan`; kiểm line/arc/SCS, chiều dài, tangent, PI, điểm đầu/cuối và đơn vị.
3. Parse NTD bằng `NtdCore`.
4. Xác định mapping station-to-XY trên CAD Alignment, không tái dựng tim từ NTD.
5. So sánh station đầu/cuối, chiều dài, hướng đầu và các điểm kiểm tra. Nếu cấu hình cho phép định vị, kiểm endpoint/azimuth và tolerance XY.
6. Với station trùng khác cao độ: mặc định reject; chỉ bật split 0,002 m khi đạt điều kiện parser hiện có.
7. Nếu mismatch, đánh dấu hàng lỗi và không tạo DWG.

### 5.3. Dựng Core Console

- Tạo thư mục job `CivilNTD-<id>` riêng.
- Copy template vào job; assert bản copy sạch trước khi dựng.
- Khởi chạy Core Console child với DLL đúng assembly và working directory job.
- Extension startup nhận diện child NTD, gọi `NtdDrawing.RunChild()` và không khởi động UI/MCP parent.
- Dựng tuần tự: standards/style → Alignment từ CAD → Profile/EG → TIN/breakline/boundary → SampleLineGroup/Section → ProfileView/SectionView.
- Biên TIN dùng logic `NtdBoundary` hiện có, gồm margin ngoài điểm đo và kiểm tự cắt.

### 5.4. Review và publish

- Đóng/lưu child, mở lại DWG bằng Core Console hoặc cơ chế review hiện có.
- Kiểm Alignment, station đầu/cuối, Profile/PVI, cao độ, TIN point/boundary, SampleLineGroup, Section/SectionView, style/band/guide và layout.
- Sai số kiểm chuyển đổi: cao độ/lý trình/PVI 1 mm, ngang 2 mm, theo hợp đồng NTD hiện có.
- Chỉ Move/copy DWG và nhật ký sang thư mục kết quả sau khi review pass.
- Nếu hàng lỗi hoặc bị hủy: giữ các hàng đã publish, dọn temp hàng chưa giao, không ghi đè đích cũ.

## 6. Hợp đồng dữ liệu và cấu hình

Mỗi hàng có dạng logic:

```text
RouteId
CadSource
NtdSource
TemplateSource
DestinationDwg
OutputFolder
CoordinateMode: Explicit | Local
StartEasting
StartNorthing
StartAzimuthDeg
AllowStepSplit: false mặc định
XYTolerance
StationTolerance
UseComFallback: false mặc định
```

Tên route không được suy đoán để thay thế mapping. NTD canonical của hồ sơ DongDien lấy dưới `output/DongDien/02_Tai_lieu_dau_vao`; bản trong `DongDien_codex`/`TEST` là bản sao byte-identical và không chạy trùng.

## 7. Cấu trúc mã dự kiến

- `MyFirstProject/Commands/CT/ChuyenNtd/Core/` — giữ parser và hình học NTD.
- `MyFirstProject/Shared/Civil/RoadAlignmentReader.cs` — đọc và kiểm tim CAD.
- Module mới `MyFirstProject/Commands/CT/RouteNtdBinding/`:
  - `CT_Bind_CAD_NTD.Command.cs`
  - `RouteNtdBindingOptions.cs`
  - `RouteNtdBindingService.cs`
  - `RouteNtdInputBinding.cs`
  - `RouteNtdMatchReport.cs`
  - `RouteNtdBindingForm.cs` và partial Layout/Settings.
- Tái sử dụng `ChuyenNtdService`/`ChuyenNtdHangLoatService` qua service boundary, không copy lại parser.
- Bộ điều phối Core Console và COM fallback phải nằm ngoài logic hình học, có journal, timeout, retry có giới hạn và cleanup.

## 8. An toàn và thất bại

- Không sửa mẫu/nguồn; chỉ làm việc trên working copy.
- Không overwrite destination; file tồn tại, khóa, DWL/DWL2 hoặc source đổi giữa chừng đều chặn publish.
- Không khởi động MCP trong child.
- Core Console failure không được chuyển im lặng sang COM nếu chưa ghi rõ lý do; COM fallback phải được bật trong options và có log.
- Không claim thành công nếu chưa mở lại và hậu kiểm DWG.
- COM nếu được dùng phải khôi phục document/work part/view state trong `finally`.

## 9. Kiểm thử và nghiệm thu

### Core/static tests

- Parser NTD thật và split-step theo `tests/NtdChecks`.
- RouteMatch: station range, endpoint/azimuth, XY tolerance, chiều dài và reject mismatch.
- Batch: chặn duplicate/overwrite/lock/source mutation; hàng lỗi không làm mất hàng thành công; cancel cleanup.
- Regression Profile/SampleLine/DS theo các test hiện có.

### Civil runtime tests

- Chạy trên bản sao mẫu bằng Core Console, tạo và reopen DWG.
- Kiểm tra một tuyến mẫu trước, sau đó batch TCQL1/TNN/TNB khi được xác nhận canonical.
- Chỉ thử COM fallback với lỗi đã tái hiện được trong Core Console.
- Báo tách biệt kết quả static, Core Console thật và COM thật; không suy diễn từ static test sang CAD runtime.

## 10. Tiêu chí hoàn thành

- Có command/form và persistent settings đúng quy tắc project.
- Có InputBinding/RouteMatch read-only và report rõ pass/fail.
- Core Console tạo được DWG riêng từ CAD + NTD trên working copy.
- Reopen audit pass trước publish; không overwrite và không sửa source/template.
- Build project đạt `0 Error(s)` và test liên quan pass.
- Nếu có COM fallback, phải có test runtime riêng, log và khôi phục trạng thái.

## 11. Quyết định còn để builder

Builder được quyền chọn tên class/helper chi tiết, serializer/journal format và cách gọi Core Console/COM cụ thể, miễn giữ nguyên các hợp đồng, giới hạn an toàn, pha xử lý và tiêu chí nghiệm thu ở trên.

## 12. Xử lý các câu hỏi của builder

Để không chặn triển khai vì các lựa chọn vận hành nhỏ, bản thiết kế chốt các mặc định sau:

- **Thu thập đầu vào:** Form WinForms là đường chính để chọn từng cặp CAD–NTD và đích; hỗ trợ thêm manifest JSON có version để chạy batch/re-run. Không hard-code mapping TCQL1/TNN/TNB vào production. `CadSource` phase 1 là một file DWG riêng, không phải entity đã có trong template; worker mở DWG nguồn bằng Database read-only, liệt kê candidate và lưu `EntityHandle`/tên Alignment đã chọn vào manifest. DXF và việc ghép nhiều file/entity để sau phase 1.
- **CoordinateMode:** `Explicit` bắt buộc khi publish. `Local` chỉ cho phép dựng preview/QA hình dạng và không được publish hồ sơ dùng ngoài thực địa.
- **Nguồn CAD:** mỗi hàng chỉ nhận đúng một entity Polyline/3D Polyline hoặc Alignment trong DWG nguồn. Nếu có nhiều candidate, entity nằm trong Block/Xref, hoặc phải ghép nhiều entity thì reject và yêu cầu chọn lại; không tự đoán. Với Polyline/3D Polyline, station CAD là cumulative length từ đầu entity theo hướng vertex. Với Alignment, phase 1 dùng local chainage chuẩn hóa từ `StartingStation`; station equation hoặc hướng không xác định thì reject.
- **Station authoritative:** station NTD là chainage chuẩn từ 0 đến station cuối. CAD được truy vấn bằng `PointLocation` sau khi chuẩn hóa local chainage; không co giãn hoặc dịch ngầm NTD. Mặc định route-match dùng tolerance ngang 0,002 m và station/elevation 0,001 m; tất cả tolerance ghi trong report và cho phép chỉnh trong Options.
- **NTD invalid:** giữ nguyên quy tắc `NtdCore`: thiếu trường/NaN, station không bắt đầu 0 hoặc không tăng, TARGET sai dấu, POLE không hợp lệ và mặt cắt thiếu trái/phải đều reject. POLE trùng cùng station/cao độ được gộp; station trùng khác cao độ chỉ split 0,002 m khi đúng điều kiện parser, nếu không reject.
- **Template baseline:** dùng `CAD file/C3D-GT-2024 - Toi uu.dwg` phiên bản đóng, hệ mét, không Xref. Thiếu bất kỳ object/style/band bắt buộc nào thì preflight fail; không tự thay mẫu trắng hay tự tạo style. Hash template được ghi vào journal.
- **Object contract:** giữ tên/hợp đồng hiện có: Alignment `<RouteId>`, profile/TIN `TN-<RouteId>`, SampleLineGroup `NTD-<RouteId>`, ProfileView `TD-<RouteId>`, band dọc 5 hàng, bảng ngang 2 hàng, guide `Duong giong (EG)`, layout theo `A3 SECTION FIT ALL`.
- **Nguồn profile/TIN:** profile tự nhiên dùng POLE tim; TIN dùng toàn bộ điểm ngang hợp lệ, breakline mặt cắt và breakline tim; boundary dùng `NtdBoundary` với margin 0,05 m và các kiểm tra tự cắt hiện có. Đây là địa hình khảo sát/nội suy, không phải hàng thiết kế.
- **Cancel/retry:** hủy dừng hàng đang chạy, giữ các hàng đã publish; crash không resume giữa transaction, chỉ retry lại hàng chưa publish sau khi preflight lại hash nguồn/mẫu. Journal per-row là nguồn trạng thái.
- **COM:** phase 1 chỉ triển khai Core Console. Cờ `UseComFallback` và interface fallback được giữ trong contract nhưng chưa tự gọi COM; chỉ bổ sung COM sau khi có lỗi Core Console tái hiện được và test riêng.
- **Runtime:** phase 1 khóa mục tiêu Civil 3D 2027/Core Console theo cấu hình project hiện tại; thiếu executable, DLL hoặc license là lỗi rõ ràng, không tự đổi sang phiên bản khác. Source DWG được mở bằng Autodesk DatabaseServices read-only trong bộ điều phối hoặc child; chỉ `CurvePlan`/định danh entity được chuyển sang job dựng, không copy source entity âm thầm vào template.
- **Data Shortcuts:** không triển khai trong phase 1; chỉ giữ naming/ownership tương thích để phase sau phát hành đúng bốn loại Alignment, Surface, Profile và SampleLineGroup.

