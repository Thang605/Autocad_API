# CTC_Kiem_Tra_Assembly — Kiểm tra cấu trúc và quy cách mặt cắt

Gõ `CTC_Kiem_Tra_Assembly` trong DWG có Assembly cần kiểm tra. Lệnh **chỉ đọc** hình học và tham số hiện có; không chạy lại cấu kiện, không nạp lại PKT và không sửa DWG. Nếu vừa tạo mặt cắt, lưu rồi mở lại bản thử để kiểm tra đối tượng đã lưu.

## Chọn cách kiểm tra

1. Chọn Assembly theo tên và định danh trong danh sách, hoặc bấm **Chọn trên bản vẽ** rồi chọn đường gốc Assembly, không chọn riêng một cấu kiện. Esc khi chọn trên bản vẽ giữ lựa chọn cũ.
2. Chọn **Cấu trúc chung** để rà nhóm, phía, cấu kiện cha–con, vị trí móc, trạng thái gói SAC, điểm, liên kết (Link) và vùng kín (Shape). Với cấu kiện không nhận diện được, xem những phần chưa đối chiếu trong báo cáo.
3. Chọn **Theo quy cách • mặt đường → lề → taluy** khi cần so với mặt cắt hệ mét có hai nhóm trái/phải, mỗi nhóm ba cấu kiện PKT nhúng theo thứ tự trên. Nhập riêng cả hai phía từ hồ sơ thiết kế. Không sao chép số liệu đang cần kiểm tra từ chính Assembly làm chuẩn.
4. Chọn **Dung sai**: cùng một ngưỡng tuyệt đối cho tọa độ, bề rộng và tỷ số dốc; diện tích dùng bình phương ngưỡng. Kiểm tra đơn vị AutoCAD và Civil trước khi đối chiếu, vì lệnh không tự quy đổi.
5. Bấm **Kiểm tra** để đọc lại dữ liệu. Có thể bấm **Hủy kiểm tra** hoặc Esc khi đang phân tích. Đổi Assembly, chế độ, quy cách hoặc dung sai thì phải kiểm tra lại.

## Ví dụ – mặt cắt đường vào trạm bơm

Giả sử nền rộng 8,50 m, mặt phải rộng hơn mặt trái 0,50 m. Nhập các giá trị sau ở chế độ **Theo quy cách**:

| Phía | B mặt (m) | i mặt | B lề (m) | i lề | i đắp | i đào |
|---|---:|---:|---:|---:|---:|---:|
| Trái | 3,25 | -0,02 | 0,75 | -0,04 | 0,66666667 | 1 |
| Phải | 3,75 | -0,02 | 0,75 | -0,04 | 0,66666667 | 1 |

**Dốc trong bảng kiểm là tỷ số, không phải phần trăm.** Dốc mặt −2% ở lệnh [Tạo mặt cắt điển hình](CTC_Tao_Mat_Cat_Dien_Hinh.md) nhập `-0,02` ở đây, không nhập `-2`. Dốc tính từ tim ra ngoài nên cả hai phía đều âm khi hạ xuống. Taluy nhập độ lớn đứng/ngang dương dạng số thập phân: đắp 1 đứng : 1,5 ngang nhập `0,66666667`, không gõ biểu thức `2/3`.

Đối chiếu độc lập với tim tại (0; 0): cuối lề trái ở (−4,00; −0,095) m, cuối lề phải ở (4,50; −0,105) m. Nếu kết quả khác, kiểm tra phía, bề rộng từng cấu kiện, dấu dốc và điểm móc. Với bộ gói trên, lề móc vào P1 ngoài của mặt, taluy móc vào P1 ngoài của lề. Không chỉ dựa vào mã `P_Ranh` vì cả gốc và mép ngoài lề đều có thể cùng mã.

## Đọc và lưu báo cáo

- **Thông tin:** nhận dạng cấu kiện, phía, gói, gốc và số lượng phần tử hình học. Dùng định danh trong ngoặc vuông để phân biệt các cấu kiện cùng tên.
- **Lỗi:** kiểm tra đúng cấu kiện hoặc nhóm được nêu, kể cả lỗi đọc dữ liệu, sai gói, liên kết, hình học hoặc tham số. Sửa ở bản thiết kế rồi kiểm tra lại; không tăng dung sai chỉ để xóa lỗi.
- **Chưa đối chiếu:** chưa đủ cơ sở kết luận, chẳng hạn nhóm trên đường cơ sở lệch, chưa xác định phía, có vỉa hè hoặc không nhận diện được bộ mã và tham số SAC. Cần kiểm tra riêng dù số lỗi bằng 0.

**Chỉ hiện lỗi và mục chưa đối chiếu** chỉ lọc bảng trên màn hình. **Xuất báo cáo…** ghi toàn bộ kết quả vào tệp `.txt` UTF-8 mới, không ghi đè. Lưu cùng phiên bản DWG tương ứng.

Bảng quy cách không nhập chiều dày từng lớp. Kiểm tra riêng kết cấu áo đường, điều kiện đào/đắp, bề mặt đích và Corridor. Hình taluy đắp đang hiển thị trên Assembly không xác định chân mái thực địa.

[Trở về quy trình 8 lệnh](Quy_trinh_8_lenh_duong.md)

**Quy ước của gói mặt đường:** `Vertical = +∞` là phương đứng trong SAC, không phải chiều dày. Lệnh chỉ chấp nhận giá trị đặc biệt này ở đúng tham số của cấu kiện mặt đường nhận diện được; chiều rộng, dốc mặt, dốc lề và các kích thước vẫn phải hữu hạn.
