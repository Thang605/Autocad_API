---
name: dongdien-dongbo-coc
description: >-
  Use when synchronizing Civil 3D SampleLine or stake data between DongDien
  alignments such as TCQL1 and T1/T2/T3, especially when target stakes must be
  created by projecting source XY coordinates onto the target alignment and
  retain the source names.
---

# DongDien: đồng bộ cọc theo tọa độ

## Điều kiện bắt buộc trước khi ghi

Skill này chỉ hỗ trợ trực tiếp **SampleLine**. Nếu người dùng gọi “cọc” nhưng dữ liệu
là `COGO Point`, phải dừng và chuyển sang workflow COGO riêng; không chốt mapping
trong skill này, không tự đổi COGO Point sang SampleLine.

Trước khi commit phải có đủ các giá trị sau trong preview:

- `source_alignment`, `source_group`, `target_alignment`, `target_group` và ObjectId/handle;
- `stake_kind: SampleLine` (giá trị duy nhất được phép); mọi `COGO Point` bị từ chối
  trong skill này và phải chuyển sang workflow riêng có schema/mapping riêng;
- `sampleline_left_width` và `sampleline_right_width` của Group đích, là số hữu hạn,
  không âm, cùng đơn vị với DWG và phù hợp với bề rộng được duyệt;
- `station_tolerance`, `xy_tolerance`, `duplicate_tolerance` và `large_offset_threshold`,
  đều là số hữu hạn dương, cùng đơn vị bản vẽ; không chấp nhận NaN, vô cực, 0 hoặc
  giá trị vượt giới hạn dự án;
- `large_offset_threshold` là số hữu hạn dương; cọc có `abs(target_offset) > large_offset_threshold`
  nhận trạng thái `LARGE_OFFSET` và **bị hard-block, không được commit** cho đến khi có
  phê duyệt riêng hoặc một run mới với ngưỡng đã duyệt;
- `large_offset_action` bắt buộc là `block` trong skill này; không hỗ trợ commit một phần;
- `z_policy` cho SampleLine: `not_applicable_xy_only` là mặc định duy nhất được phép
  cho SampleLine; không dùng `preserve_target`, `profile_target` hay `source_z` để
  bịa cao độ cho đối tượng chỉ có hình học XY;
- `name_conflict_policy` chỉ được là `stop`; không hỗ trợ `skip` hoặc `update_existing`
  trong skill này nếu chưa có workflow provenance riêng;
- `provenance_schema_version`, `run_id`, `algorithm_version`, `timestamp`, `source_dwg_path`,
  `target_dwg_path`, `source_document_revision`, `target_document_revision`, đơn vị,
  CRS/WCS và nơi lưu audit bền vững;

Nếu bất kỳ mục nào chưa được chốt, chỉ chạy preview và báo các giá trị còn thiếu;
**không tạo, không commit và không Save As kết quả thi công**. Không tự lấy `±10 m`,
`0.01 m`, Z nguồn hoặc chính sách suffix làm mặc định ghi dữ liệu. Có thể đề xuất
các giá trị đó để người dùng duyệt, nhưng phải ghi rõ đây là đề xuất.

Provenance/audit là bắt buộc tuyệt đối. Mỗi dòng tối thiểu có:
`provenance_schema_version`, `run_id`, `algorithm_version`, `timestamp`, `source_dwg_path`,
`target_dwg_path`, `source_document_revision`, `target_document_revision`, `source_object_kind`,
`target_object_kind`, `source_alignment_handle`, `source_group_handle`, `target_alignment_handle`,
`target_group_handle`, `source_handle`, `source_name`, `source_station`, `source_x`, `source_y`,
`target_handle`, `target_station`, `target_offset`, `target_x`, `target_y`, `units`, `crs_wcs`,
`status`, `reason`. Audit phải được ghi thành công trong cùng transaction/commit boundary;
nếu không ghi được audit thì rollback toàn bộ nhóm tạo cọc.

## Nguyên tắc cốt lõi

Đồng bộ cọc giữa hai tuyến **không có nghĩa là chép cùng giá trị lý trình**.
Với yêu cầu chuẩn của DongDien, lấy tọa độ XY của từng cọc trên Alignment nguồn
(`TCQL1`), chiếu tọa độ đó lên hình học plan của Alignment đích (`T1`, `T2` hoặc
tuyến người dùng chỉ định), tạo cọc tại lý trình chiếu trên tim đích và giữ đúng
tên cọc nguồn.

Nếu người dùng muốn giữ nguyên XY nguồn thay vì đặt cọc trên tim đích, đó là
một chế độ khác và phải hỏi lại; không trộn hai quy tắc.

## Quy trình bắt buộc

### 1. Chốt phạm vi và đối tượng

1. Xác nhận đúng DWG nguồn, DWG đích, phiên Civil 3D/AutoCAD Core và quyền đọc/ghi.
2. Xác nhận đúng hai Alignment theo tên và ObjectId: một nguồn, một đích.
3. **Skill này chỉ xử lý `SampleLine`.** Nếu dữ liệu là `COGO Point`, dừng và chuyển
   sang quy trình riêng; không coi “mapping đã duyệt” là đủ để tự chạy nhánh COGO.
4. Xác định SampleLineGroup nguồn và đích. Nếu có nhiều Alignment/Group cùng tên,
   dừng để người dùng chọn; không tự lấy đối tượng hiện hành.
5. Chốt tiêu chí cọc đặc biệt T1/T2/T3, trường “tên cọc”, chính sách Z và ngưỡng
   offset. Nếu chưa có các tiêu chí này, chỉ preview.

### 2. Copy-first và fail-closed

1. Kiểm tra file đích chưa tồn tại hoặc có chính sách overwrite được người dùng duyệt;
   không ghi đè bản RESULT cũ âm thầm.
2. Sau Save As, đọc lại active document path/full path và xác nhận đúng bản RESULT,
   khác DWG nguồn; kiểm tra kích thước/hash cơ bản và lock trước khi ghi.
3. Nếu timeout hoặc task bị hủy: coi RESULT là không hợp lệ, không tiếp tục dùng; kiểm
   tra task không còn ghi, file/lock, cleanup bản copy dở theo cơ chế an toàn và chỉ
   tạo lại từ DWG nguồn nếu cần. Không tự báo thành công dựa trên file còn tồn tại.

### 3. Lập bảng dữ liệu nguồn

Với mỗi SampleLine nguồn đủ điều kiện, ghi ít nhất:

- tên nguyên văn;
- ObjectId/handle và group;
- station nguồn;
- điểm giữa trên tim nguồn: `sourceAlignment.PointLocation(station, 0, ref x, ref y)`;
- X/Y nguồn và Z nếu API cung cấp;
- description/style/metadata liên quan nếu cần audit.

Không dùng station nguồn để tạo station đích. Không làm tròn station để che sai
khác; chỉ dùng tolerance đã chốt cho việc phát hiện trùng.

Trước khi nhận kết quả geometry, kiểm tra CRS/WCS và đơn vị của source/target giống
nhau hoặc có phép chuyển đổi đã được duyệt. Kiểm tra mọi giá trị trả về là finite,
width không âm, left/right đúng dấu, hai đầu SampleLine nằm trong khả năng tạo của
Alignment và không vượt phạm vi. API lỗi hoặc dữ liệu không hợp lệ là hard-block,
không chuyển thành cảnh báo mềm.

Với từng cọc nguồn, gọi đúng API native:
`targetAlignment.StationOffset(sourceX, sourceY, ref targetStation, ref targetOffset)`.
Không thay lệnh này bằng phép nội suy station, khoảng cách Euclid hoặc station nguồn.
Sau đó kiểm tra `targetStation` trong `StartingStation..EndingStation`, residual trong
`xy_tolerance`, và trạng thái nghiệm duy nhất trước khi lập candidate.

1. Chỉ tạo cọc khi `targetStation` nằm trong phạm vi và các tolerance/width đã qua
   kiểm tra số hữu hạn, đơn vị, CRS/WCS và giới hạn dự án.
5. Nếu nhiều nghiệm, tự cắt, sai CRS/WCS, residual vượt `xy_tolerance`, điểm ngoài
   phạm vi, `LARGE_OFFSET`, `DUPLICATE` hoặc `NAME_CONFLICT`, hard-block commit toàn
   bộ; không được ghi các cọc hợp lệ cùng một run. Các trạng thái này phải xuất hiện
   trong audit với lý do cụ thể.

### 5. Giữ và tạo cọc đặc biệt

1. Snapshot toàn bộ cọc đặc biệt của Alignment đích trước khi ghi.
2. Không xóa, đổi tên, di chuyển, đổi cao độ hoặc đổi style cọc đặc biệt.
3. Có thể tạo các cọc đặc biệt hình học của tuyến đích (`DT`, `D`, `TD`, `P`,
   `TC`, `ND`, `NC`, `CT`) theo quy ước dự án nếu chúng chưa tồn tại.
4. Nếu cọc chiếu trùng station với cọc đặc biệt, ưu tiên cọc đặc biệt và ghi lý do
   bỏ qua cọc chiếu trong audit.
5. Không suy đoán cọc đặc biệt chỉ từ chữ trên màn hình; phải có tiêu chí kiểm chứng
   từ Alignment/SampleLine hoặc danh sách người dùng.

### 6. Tạo cọc với cùng tên nguồn

1. Tạo `SampleLine` mới trên Group đích tại `targetStation`, với hai đầu điểm lấy
   từ `targetAlignment.PointLocation(targetStation, -width)` và `+width`.
2. Đặt tên cọc mới **giống hệt tên cọc nguồn**; giữ nguyên spelling nguồn.
3. Không tự thêm hậu tố, không tự đổi tên cọc đặc biệt và không xóa cọc cũ để né
   xung đột.
4. Nếu cùng tên đã tồn tại:
   - cùng provenance và cùng vị trí: xử lý theo chính sách cập nhật đã duyệt;
   - là cọc đặc biệt hoặc không rõ provenance: báo `NAME_CONFLICT` và dừng;
   - tên trùng trong nguồn: báo và dừng, không tự suffix.
5. Z không được tự sao chép nếu người dùng chưa chốt. Giữ Z hiện có hoặc lấy theo
   profile T1/T2 chỉ khi có quy tắc rõ ràng.
4. Ghi provenance bắt buộc theo schema ở trên: `SourceAlignment`, source handle/name,
   source XY, target station/offset và toàn bộ trường run/audit; không có chế độ bỏ qua
   provenance.

### 7. Preflight, transaction và rollback

Trước khi commit phải kiểm tra:

- mỗi cọc nguồn đủ điều kiện có tối đa một cọc đích;
- tên không xung đột chưa được duyệt;
- station đích hợp lệ;
- cọc đặc biệt không bị tác động;
- offset đã được phân loại theo ngưỡng người dùng hoặc đưa vào danh sách review;
- không có lỗi tạo SampleLine.

8. Nếu có lỗi preflight/tạo cọc nào thì rollback toàn bộ nhóm ghi và không lưu kết quả dở dang.
9. Nếu thiếu `z_policy`, `width`, tolerance, conflict policy hoặc provenance schema,
   dừng ở preview-only; không dùng giá trị ngầm định để ghi.

### 8. Lưu, mở lại và nghiệm thu

1. Save As bản kết quả riêng; không ghi đè nguồn.
2. Đóng/mở lại bản kết quả trong Civil 3D/AutoCAD Core trước khi báo hoàn tất.
3. Đọc lại Alignment, SampleLineGroup và SampleLine từ tệp đã lưu.
4. Đối chiếu từng cọc nguồn: đúng tên, đúng một cọc đích, X/Y đích là chân chiếu
   trong tolerance, station/offset đúng và không tạo bản trùng.
5. So sánh snapshot cọc đặc biệt trước/sau: tên, station, X/Y, Z, description/style.
6. Báo riêng cọc bị loại do `OUTSIDE_RANGE`, `DUPLICATE`, `NAME_CONFLICT`,
   `AMBIGUOUS`, `LARGE_OFFSET` hoặc lỗi API.
7. Chỉ báo hoàn tất khi có tệp kết quả thực tế và audit sau reopen.

## Quy tắc offset lớn

Không tự đặt ngưỡng offset. Nếu người dùng chưa chốt offset threshold/action, chỉ
lập preview, thống kê min/max/average và danh sách cọc lệch lớn; **không commit bất kỳ
cọc nào**. Offset cực lớn thường là dấu hiệu sai Alignment, sai hệ tọa độ hoặc cọc
không thuộc tuyến cần đồng bộ.

## Sai lầm cần tránh

- Chép `station` TCQL1 trực tiếp sang T1/T2.
- Kết luận hai cọc trùng chỉ vì cùng tên hoặc cùng lý trình số.
- Dùng chữ/nhãn CAD thay cho đối tượng Civil 3D native.
- Tự suffix tên khi người dùng yêu cầu hai tuyến cùng tên.
- Xóa cọc T1/T2 để né trùng tên.
- Bỏ qua offset lớn mà không báo.
- Ghi DWG gốc hoặc báo hoàn tất khi chưa mở lại và đọc kiểm tra bản RESULT.
