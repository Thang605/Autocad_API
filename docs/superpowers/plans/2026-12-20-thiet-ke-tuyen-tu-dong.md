# Thiết kế tuyến tự động – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Một lệnh chạy liên tiếp theo tuyến, giữ mốc đã kiểm tra và không sửa hồ sơ gốc.

**Architecture:** Tách từng bộ tính và phần đọc/ghi Civil; tất cả nhận cấu hình theo tuyến và xuất kết quả vào thư mục riêng của bước. Điều phối xác minh sản phẩm trước khi công bố mốc tiếp tục.

**Tech Stack:** C# net10.0-windows x64, Civil 3D 2027, WinForms, JSON, Excel XLSM.

**Spec:** [Thiết kế đã duyệt](../specs/2026-12-20-thiet-ke-tuyen-tu-dong-design.md).

## Global Constraints

- Lệnh duy nhất `CT_Thiet_Ke_Tuyen_Tu_Dong`, C10; thư mục R = `MyFirstProject/Commands/CT/ThietKeTuyenTuDong`, T = `tests/AutoRoadChecks`, chạy kiểm tra bằng `dotnet run --project tests/AutoRoadChecks` (K). Không dùng mô hình giả để xác nhận kết quả CAD.
- Dùng đơn vị mét, phần trăm dốc có dấu, lý trình thực; không suy thiếu thành 0. Không chỉnh DWG/XML nguồn, không bỏ PVI khóa, không nạp DLL vào CAD thật nếu chưa được phép. Ghi thay đổi vào Git cục bộ cuối yêu cầu sau build, chỉ tệp liên quan.
- Đầu vào JSON version 1, mỗi tuyến có Code, Drawing và các nhóm Axis, Water, Vertical, Banking, Model, Quantities, Pricing. Nguồn thay đổi làm mất hiệu lực từ bước liên quan, tệp đích cũ không bị thay thế.

## Review Focus

1. Lỗi giữa lúc lưu và công bố: chỉ đọc mốc hợp lệ, không chạm tệp người dùng.
2. Cao độ tại đỉnh khác cao độ trên parabol: kiểm tại đúng vị trí giao cắt.
3. Sai phía cong và chồng đoạn vuốt: không đi tiếp với mặt cắt sai.
4. Ranh chung hai tuyến khác lý trình: tính đúng một lần.
5. Thiếu đơn giá, sai đơn vị hoặc mất macro: không xuất bộ đủ giả.

## Các gói có thể kiểm riêng

### 1. Điều phối và giao diện

- [ ] Tạo T/Program.cs và AutoRoadChecks.csproj; thử `CrashBeforePublish: Assert(!resume.Contains(3))`, `PriceChanged: Assert(firstInvalid == 7)` và hủy giữa tuyến. Chạy K, xác nhận chưa có bộ điều phối.
- [ ] Dùng NewCommand.ps1 -Register -Group C10. Trong R/Core/RouteRunner.cs, `Run` xử lý từng tuyến và bước theo thứ tự, giữ khóa ghi, lưu nhật ký và mã băm, đổi tên thư mục tạm khi kiểm xong. Bước lỗi không ghi đè, tuyến độc lập chạy tiếp. R/ThietKeTuyenTuDongForm*.cs nhận cấu hình, chọn tuyến, kiểm tra, chạy/tiếp tục và hủy; nhớ tham số phiên, hiển thị lỗi tiếng Việt. Kiểm K và đăng ký duy nhất trong ToolPaletteDataReader.cs.

### 2. Dữ liệu Civil và tim

- [ ] T/AxisChecks.cs: `WrongDrawing: Assert(sourceHash == afterHash)`, `MissingSurface: Assert(!published)`; K phải báo thiếu triển khai trước khi viết.
- [ ] R/Civil/AxisStage.cs nhận DWG sao chép, đọc Alignment hoặc dựng từ PI theo RoadCurves/RoadAlignmentWriter. Dùng RoadAudit, đối chiếu đơn vị/TIN và tham chiếu. Trả các mẫu (lý trình, Z), tọa độ giao cắt và danh sách cong. Lưu, mở lại trên luồng CAD, trả tab trong finally. Kiểm K và đối chiếu mở lại trên TEST khi được phép.

### 3. Thủy văn, PVI, siêu cao

- [ ] T/DesignChecks.cs: `Q: Assert(abs(Q(.5,72,1)-10)<1e-8)`, `Crest: Assert(Z(100)<zPvi)` với đỉnh lồi, `Fixed: Assert(pvis.SequenceEqual(input))`, `Overlap: Assert(blocked)`; K báo thiếu mã.
- [ ] R/Core/Hydrology.cs tính Q, kiểm Manning và Q/V, chọn phương án chỉ định, đưa ràng buộc cao độ vào R/Core/Vertical.cs. Tìm đường qua lưới hữu hạn có điểm khóa, kiểm dốc, cong đứng và cao độ thực, ưu tiên giảm sai lệch EG rồi ít đỉnh. R/Core/Banking.cs tra một hàng duy nhất theo R, hướng, vận tốc; trả mốc điều khiển hai bên. K phải qua cả kiểm tra lỗi.
- [ ] R/Civil/ProfileStage.cs dựng Profile mới và ProfileView trên bản sao, kiểm Z sau lưu. Không ngoại suy phạm vi.

### 4. Mô hình và trắc ngang

- [ ] T/ModelChecks.cs: `WrongSide: Assert(!valid)` khi độ dốc hoặc bề rộng sai dung sai; kiểm thiếu mã, lỗ hổng hoặc trùng ranh.
- [ ] R/Civil/ModelStage.cs nhận cấu hình Assembly, mốc siêu cao và mở rộng; dùng target Civil, tạo vùng Corridor, Top/Datum, SampleLines, SectionViews; kiểm các mốc sau khi dựng. Không thay bằng polyline minh họa. Đối chiếu bằng K và bài thử thật riêng.

### 5. Khối lượng và hồ sơ

- [ ] T/OutputChecks.cs: `EndAreas: Assert(volume==30)` với 2 và 4 m² cách 10 m; `Shared: Assert(total==30)` khi chỉ một tuyến sở hữu; `NoPrice: Assert(!published)`; `KeepMacro: Assert(vbaBefore.SequenceEqual(vbaAfter))`.
- [ ] R/Core/Quantities.cs lấy các diện tích theo lý trình theo mã từ Civil. Tích phân từng khoảng đủ, tách ranh. R/Reports/ viết bản sao THKL_Hai_ranh.xlsm, dự toán trực tiếp và thuyết minh dự thảo, danh mục có cảnh báo. Chạy K, kiểm lại công thức và Excel thật trước khi cấp hồ sơ.

### 6. Tích hợp

- [ ] Nối bảy bước trong R/ThietKeTuyenTuDongService.cs. Tạo hướng dẫn `MyFirstProject/Documentation/CT_Thiet_Ke_Tuyen_Tu_Dong.md`, mẫu thử không dùng thông số thật. Thử chạy lại, đổi đơn giá, nguồn thay đổi, hủy, thiếu thông số. Chạy K, RoadWorkflowChecks, build theo quy tắc dự án (nếu script đang bị xóa, báo và kiểm tra trực tiếp dự án bằng SDK, không phục hồi thay đổi người dùng). Ghi rõ từng phần chưa được kiểm tra thật.
- [ ] Rà soát diff riêng, chỉ commit nội bộ các tệp của yêu cầu sau kết quả 0 lỗi. Không push.
