# Tạo Corridor mạng lưới – phương án C

Lệnh `CTC_Tao_Corridor_Mang_Luoi`, **Civil → 3. Hành lang (Corridor) → Tạo Corridor mạng lưới**. Đây là bản thử tạo mới, không cập nhật Corridor hiện hữu. Cần kiểm chứng trên bản sao DWG trước khi dùng cho hồ sơ.

## Cách dùng

1. Dùng bản sao theo mét, có đủ PKT, tim Centerline và Profile FG phủ toàn bộ từng tim. Kiểm tra các tham chiếu trước khi làm. Chỉ chọn các tim giao **cùng mức**, không chọn cầu vượt hoặc đường hầm. Tim nhánh chữ T phải chạm tim xuyên qua, không chỉ chạm mép đường.
2. Đánh dấu các tuyến. Nếu có đúng một FG, lệnh gợi ý FG đó khi nhập mới. Kiểm tra lại đường đỏ, Assembly toàn phần, bề rộng từ tim đến mép phần xe chạy trái/phải (m) và dốc ngang từ tim ra mép (% có dấu, ví dụ −2). Hai bên cùng dốc, bề rộng từng bên có thể khác. Đây là thông số tính góc rẽ, không sửa thông số Assembly. Có thể sao chép thông số dòng nguồn cho các tuyến đã tích mà vẫn giữ FG riêng.
3. Trên tuyến đi xuyên qua ngã ba, khai báo Assembly nửa mặt cắt **đối diện nhánh** (trái/phải theo chiều tăng lý trình). Nếu có ngã ba cả hai phía, chọn cả hai. Chọn Assembly rẽ phải dùng chung, gắn đúng phía, và Surface nếu có target mặt đất. Các đoạn trên tim dùng kích thước sẵn của Assembly; chỉ tự gán target Surface ở các đoạn này.
4. Nhập R dự phòng. Chọn một phần hoặc toàn bộ bó vỉa bằng ARC hoặc đoạn cung LWPOLYLINE ngang nhỏ hơn 180°. Chỉ chọn cung thuộc mạng. Lệnh dùng bán kính và tiếp điểm cung khớp; không có cung thì tính cung tiếp xúc hai mép theo R dự phòng. Nếu có cung không khớp bề rộng đã nhập, trùng hoặc không dùng được, thu hẹp lựa chọn hoặc sửa dữ liệu, không tự thay thế cung đó.
5. Tùy chọn: chọn riêng LWPOLYLINE mép ngoài hè ở các góc. Nếu không có ranh phù hợp cho một góc và **Hè dự phòng** lớn hơn 0, lệnh tạo đường dẫn đồng tâm phía trong bán kính bó vỉa trên lớp `CTC-ML-HE`. Nhập 0 để không gán ranh cho các góc còn thiếu. Hè dự phòng phải nhỏ hơn R. Không tự hiệu chỉnh vỉa hè trên toàn tuyến.
6. Kiểm tra tên target thực tế trên PKT rẽ. `MepDuong` (Offset) nhận hai tim, `CaoDoMepDuong` (Elevation) nhận đường 3D qua giao tim theo hai FG, `OffsetMepLe` (Offset) nhận ranh hè nếu có. Chỉ bỏ trống tên cuối khi không dùng ranh. Không dùng Assembly cần thêm target bắt buộc mà lệnh chưa hỗ trợ.
7. **Xem trước** → kiểm tra từng nút, nguồn cung, R, XY/Z, tiếp điểm, lý trình biên chung và các Region → **Tạo Corridor** rồi xác nhận. Nếu đổi thông số phải xem trước lại. Chưa có thay đổi DWG khi chỉ xem báo cáo. Lệnh không tự lưu DWG.

## Phạm vi và giới hạn

- Một Corridor, mỗi tim một Baseline, mỗi góc một Connected Alignment và Profile rẽ. Hai tim đi xuyên tạo bốn góc; một tim kết thúc tạo hai góc. Hai bên cùng nhánh dùng mặt cắt xa giao tim nhất. Vùng nút chồng nhau, FG lệch quá 1 mm hoặc thiếu đoạn nối sẽ bị chặn. Không tự sửa tim hoặc đường đỏ. Không tạo lại nếu tim đã là Baseline trực tiếp của Corridor khác.
- Chỉ xử lý tim thẳng trong vùng nút, bề rộng cố định, không có phương trình lý trình. Giao xiên cần đủ khoảng tiếp xúc. Không tự giải nút nhiều tim, nút khác mức, nhánh chưa chạm tim, dải phân cách hay mở rộng biến thiên. Các đoạn thẳng trong polyline bó vỉa không phải target bề rộng dọc tuyến.
- Profile cung nội suy giữa hai cao độ mép và bổ sung đoạn nối tới mặt cắt chung nếu cần. Đây không phải thiết kế hoàn chỉnh về độ dốc, cong đứng, tầm nhìn, thoát nước, khép taluy hay khối lượng. Chưa tự tạo Surface Top/Datum. Nếu FG thay đổi, đường dẫn cao độ không tự cập nhật.
- Mỗi lượt tạo mạng nằm trong một transaction ngoài. Khi kiểm tra hình học, target hoặc điểm thực sinh phát hiện lỗi, lệnh không commit. Cần thử hoàn tác và kiểm tra trực tiếp trên Civil 3D trước khi tin dùng. Không tự xóa các đối tượng khác để chạy lại.

## Ca thử đề xuất trên bản sao riêng

A dài 250 m, nửa rộng 7 m, B dài 180 m, C dài 90 m, nửa rộng B và C 3,5 m. B cắt vuông góc tại A 0+120 / B 0+080, C bắt đầu ở A 0+180 đi sang trái. Cả ba có FG khớp tại nút. Dùng R thử 10 m. Mong đợi 2 nút, 6 góc, 9 Baseline, 13 Region (A: 4, B: 2, C: 1, rẽ: 6). A từ 0+133,500 đến 0+166,500 là đoạn toàn phần, từ 0+166,500 đến 0+193,500 là nửa phải.

- Thử lần lượt không chọn cung, chọn một cung R12 phía tăng A và tăng B tại ngã tư, rồi chọn tất cả cung. Đối chiếu giới hạn 0+135,500 trên A và 0+099 trên B khi R12. Kiểm tra cả hai phía đoạn nối thêm 2 m, ranh hè, mép xe chạy, điểm qua giao tim, dốc ngang và mặt thực sinh giữa các section.
- Thử FG lệch 2 cm, hai nút quá gần, tên target sai, Hủy và chạy lại cùng mạng. Xác nhận không còn đối tượng tạo dở, không trùng Baseline. Lưu bản thử, mở lại và kiểm tra liên kết, hình học cùng các lớp kết cấu.
- Kiểm thử độc lập: `dotnet run --project tests/CorridorNetworkChecks` và `dotnet run --project tests/CorridorTurnChecks`. Các kiểm tra toán học không thay thế việc build plugin và chạy trên Civil 3D.
