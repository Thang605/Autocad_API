# CTA_Thiet_Ke_Tim_Tuyen — Thiết kế tim từ đường đỉnh

Gõ `CTA_Thiet_Ke_Tim_Tuyen` trong DWG thiết kế để tạo **Alignment độc lập** theo bảng đỉnh giao tiếp tuyến (PI). Đường nguồn chỉ được đọc. Lệnh không sửa tim khảo sát, không cập nhật Data Shortcuts và không tạo đường đỏ hoặc Corridor.

## Chọn nguồn

- Làm trên bản sao có quyền ghi. Đơn vị AutoCAD (`INSUNITS`) và Civil **Drawing Units** đều phải là mét.
- Bấm **Chọn nguồn…**. Chọn đa tuyến nhẹ mở, nằm ngang, ít nhất hai điểm, không có cung, bulge hoặc cạnh suy biến; hoặc chọn Alignment chỉ gồm các đoạn thẳng liên tục, không có phương trình cọc. Có thể đọc tim tham chiếu (DREF) hợp lệ, đã đồng bộ.
- Nếu nguồn đã có đường cong, tìm đường đỉnh gốc. Không chia nhỏ cung thành các dây rồi coi mỗi đầu dây là PI. Nếu mục tiêu là dịch PI để tránh một vật cản trên tim đã có cong, xem [Nắn tuyến tránh chướng ngại](CTA_Nan_Tuyen_Tranh_Chuong_Ngai.md).

## Điền bảng PI và tạo tim

1. Kiểm tra tên, định danh nguồn và chiều tiến tuyến. Chọn **Tiêu chuẩn** và **V (km/h)** theo hồ sơ công trình. Đây là ngưỡng sàng lọc, không phải bộ thông số tự thiết kế.
2. Đặt **Tên mới** chưa dùng, chọn **Lớp** cục bộ đang bật, không khóa, không đóng băng, **Kiểu tim** và **Bộ nhãn** có trong DWG hiện tại.
3. Giữ nguyên thứ tự đỉnh. Đầu và cuối được giữ, không bố trí cong tại đó. Với mỗi PI giữa, chọn rõ cách **Giữ điểm** theo bảng dưới. Tọa độ X (Đông), Y (Bắc), dung sai, R và Ls đều theo mét; không nhập dấu nhóm hàng nghìn.
4. Nhập **R** và **Ls/đầu**. R = 0 và Ls = 0 giữ góc gãy; nếu đổi hướng sẽ có cảnh báo. R > 0 và Ls = 0 tạo cong tròn. R > 0 và Ls > 0 tạo hai chuyển tiếp clothoid đối xứng nối với phần tròn; Ls là chiều dài **mỗi đầu**, không phải tổng hai đầu.
5. **Xem trước** chỉ tính toán. Đọc tổng chiều dài, số cong, lỗi và cảnh báo. Trong bảng, Δ dương là rẽ trái, âm là rẽ phải; **Tiếp tuyến** là chiều dài tiếp tuyến chiếm từ PI; **Phần tròn** không gồm hai chuyển tiếp; **Thẳng sau** là chiều dài thẳng còn lại tới cong kế tiếp. Sửa đầu vào thì xem trước lại.
6. Khi không còn lỗi và đã xem xét cảnh báo, bấm **Tạo tim mới**. Kiểm tra lại tên, lớp, DWG và chiều dài trước khi xác nhận. Lệnh đọc lại nguồn và kiểm hình học Civil trước khi chấp nhận giao dịch. Nếu nguồn đổi, chọn lại và tính lại. **Hủy** hoặc Esc trước khi tạo để thoát không ghi.

| Giữ điểm | Tác dụng |
|---|---|
| Tự do | Cho phép tự sửa X, Y của PI trong bảng. Lệnh không tự tìm tọa độ tối ưu. |
| Khóa PI | Giữ tọa độ giao hai tiếp tuyến. Tim sau khi bo cong thường không đi qua giao điểm đó. |
| Phải đi qua | Giữ tọa độ nguồn và kiểm độ lệch của tim cong với **Dung sai** nhập. Vượt dung sai thì không tạo. |

## Ví dụ và xử lý cảnh báo

Trên bản thử đường vào trạm bơm, chọn đa tuyến qua (0; 0), (300; 0), (600; 150) m. Đặt tên `TK_Truc_PA1`; tại PI 2 chọn **Khóa PI**, R = 300 m, Ls/đầu = 30 m. Góc rẽ trái khoảng 26,565°; phần tròn dự kiến khoảng 109,09 m. Chuyển sang **Phải đi qua** với dung sai 0,01 m rồi xem trước lại để thấy sự khác nhau giữa giữ giao điểm và giữ điểm trên tim. Đây là ví dụ hình học; chọn thông số thực theo tiêu chuẩn và vận tốc của dự án.

- **Không tạo được:** kiểm tra R dưới giới hạn, đỉnh trùng, quay ngược, Ls dương khi R bằng 0, phần tròn không dương hoặc hai tiếp tuyến chiếm hết cạnh. Không tự nới dung sai để bỏ qua điểm khống chế.
- **Có cảnh báo:** xem lại R dưới mức thông thường, chiều dài chuyển tiếp, chiều dài cong, đoạn thẳng dài hoặc đoạn chêm ngắn. Không có lỗi tính toán chưa đủ kết luận về tầm nhìn, siêu cao hoặc phạm vi khảo sát.

Lưu bản thử, mở lại, kiểm chiều tuyến, lý trình, kiểu và nhãn. Dùng [Kiểm tra tim tuyến](CTA_Kiem_Tra_Tim_Tuyen.md) với đúng tim khảo sát và TIN. Không dùng mặc nhiên lý trình tim cũ cho tim vừa tạo.

[Trở về quy trình 8 lệnh](Quy_trinh_8_lenh_duong.md)
