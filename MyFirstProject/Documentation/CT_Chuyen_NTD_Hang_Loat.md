# CT_Chuyen_NTD_Hang_Loat — Chuyển nhiều tuyến khảo sát sang Civil 3D

Gõ `CT_Chuyen_NTD_Hang_Loat` trong Civil 3D 2027 để tạo **một DWG mới cho mỗi hàng hợp lệ**. Lệnh không ghép các tuyến vào bản vẽ đang mở. Muốn xem nhiều tuyến trong một bản vẽ, dùng [Tổng hợp Data Shortcuts](CT_Tong_Hop_Data_Shortcuts.md) sau khi kiểm tra và đóng các DWG khảo sát.

## Chuẩn bị số liệu

- Dùng NTD văn bản UTF-8, tiêu đề `TDN`, `Version 3.5`, phân cột bằng tab, `TYPEINPUT` toàn số 0. Kiểm tra lý trình bắt đầu từ 0 m và chiều tiến tuyến. Độ lệch trái `TARGETL` âm, phải `TARGETR` dương; cao độ là cao độ tuyệt đối.
- **Giữ lý trình và cao độ tim của tất cả cọc `POLE` hợp lệ**, kể cả cọc lẻ, đỉnh, cọc đầu và cuối không có điểm ngang. Giống lệnh chuyển từng tuyến, các cọc này tham gia trắc dọc và TIN nhưng không sinh mặt cắt hoặc nhãn cọc ngang giả. Mỗi tuyến cần ít nhất một mặt cắt đủ hai phía để lập TIN. Mặt cắt chỉ có một phía vẫn báo lỗi.
- Chuẩn bị DWG mẫu khảo sát hệ mét đã đóng, không Xref, có đối tượng mẫu để đọc kiểu tim, nhóm cọc, mặt tự nhiên, nhãn và bảng trắc. Không thay bằng mẫu trắng dùng cho tổng hợp. Xem [cấu trúc mẫu khảo sát và định dạng NTD](CT_Chuyen_NTD_Sang_Civil3D.md). Cần Civil 3D Core Console nạp được plugin từ nguồn tin cậy.

## Lập và chạy bảng

1. **Duyệt mẫu…** rồi **Thêm NTD…**. Có thể chọn nhiều tệp. Đổi **Mẫu cho hàng mới** không thay mẫu các hàng cũ; dùng **Áp mẫu cho hàng** hoặc **Áp mẫu cho tất cả** nếu cần.
2. Kiểm tra **Mã tuyến**, **NTD nguồn**, **DWG mẫu** và **DWG đích mới** ở từng hàng; cuộn ngang để thấy hết. Mã tuyến có 1–64 ký tự gồm chữ, số, dấu cách, `_` hoặc `-`. Không lặp mã, nguồn hoặc đích trong lô. Có thể dùng chung mẫu. Chọn **Đích của hàng…** để đặt tên chưa có trong thư mục đã tồn tại. **Bỏ hàng** chỉ gỡ khỏi bảng.
3. Định vị **riêng từng tuyến** theo bảng dưới. Khi thay NTD, kiểm tra lại mã, đích, tọa độ, hướng và tùy chọn tách bậc. Không suy vị trí từ tên hay thứ tự tệp.
4. Để trống dấu chọn **Tách bậc** nếu chưa xác minh số liệu. Với lý trình trùng nhưng khác cao độ, chỉ cho phép tách dọc tuyến 0,002 m khi đúng hai cặp bậc đối ứng, không có đỉnh hoặc mặt cắt tại bậc. Kiểm tra các lý trình điều chỉnh trong cảnh báo.
5. Bấm **Chuyển các tuyến**, kiểm tra số hàng, số tuyến cục bộ, số hàng cho tách bậc và đích rồi xác nhận. Hộp xác nhận chỉ liệt kê tối đa sáu hàng đầu; phải rà cả bảng trước khi chạy. Không sửa nguồn hoặc mẫu trong lúc xử lý.

| Cách định vị | Thao tác và ý nghĩa |
|---|---|
| Nhập tay | Đông = X, Bắc = Y theo mét, không dùng dấu nhóm nghìn. Phương vị tính từ Bắc theo chiều kim đồng hồ, từ 0° đến dưới 360°. |
| Chọn hai điểm… | Trên thẻ Model của bình đồ hệ mét, chọn đầu tuyến rồi một điểm khác trên hướng đoạn đầu theo chiều tăng lý trình. |
| Cục bộ | Gốc (0; 0), hướng Đông (90°), bỏ qua ba ô định vị. Dùng mẫu chưa gán hệ tọa độ. Chỉ xem hình dạng; không ghép với tuyến đã định vị hoặc dùng để bố trí thực địa. |

## Đọc kết quả và chạy lại

Core Console dựng trên bản sao và mở lại để đối chiếu trước khi giao từng DWG. Đọc nhật ký theo **hàng, mã tuyến và đích**: lý trình cuối, số đỉnh, PVI, mặt cắt, điểm TIN và cảnh báo. **Đã giao** chỉ có nghĩa đã tạo tệp. Mở từng DWG, so với mốc khống chế, chiều tuyến, biên TIN, các cọc đầu/cuối, nhãn và bảng trắc. Địa hình giữa các mặt cắt là nội suy; Profile Layout tự nhiên không tự cập nhật khi sửa TIN.

Nếu biểu mẫu báo DWG đang mở, đóng tệp liên quan trước khi chạy. Khi xử lý từng hàng, **Lỗi** không làm mất kết quả hàng khác. **Hủy chuyển** hoặc Esc dừng phần còn lại; các tệp đã giao vẫn còn. Sao chép nhật ký, bỏ các hàng đã giao, chỉ sửa và chạy lại hàng lỗi hoặc đã hủy. Không ghi đè DWG cũ.

**Ví dụ – đường vào trạm bơm:** đặt mã `KS_Truc` và `KS_Nhanh` cho hai NTD. Giả sử trục bắt đầu tại (512000; 1180000) m, hướng Đông; nhánh bắt đầu tại (512240; 1180000) m, hướng Bắc. Nhập phương vị lần lượt 90° và 0°. Với trục, tìm Alignment `KS_Truc`, Surface và Profile cùng tên `TN-KS_Truc` nhưng khác loại, nhóm cọc `NTD-KS_Truc`. Đối chiếu vị trí đấu nối trước khi tổng hợp. Thay các số minh họa bằng tọa độ khảo sát của công trình.

[Trở về quy trình 8 lệnh](Quy_trinh_8_lenh_duong.md)
