# CT_Tong_Hop_Data_Shortcuts — Tổng hợp các DWG bằng tham chiếu Civil 3D

Gõ `CT_Tong_Hop_Data_Shortcuts` để phát hành các đối tượng còn thiếu vào dự án Data Shortcuts (DS) và tạo **DWG mới chứa tham chiếu dữ liệu (DREF)**. Lệnh không lưu đè DWG nguồn hoặc nền. Shortcut là liên kết trong dự án; DREF là đối tượng tham chiếu trong DWG đích. Phải giữ nguồn ở vị trí ổn định, kể cả khi đã có bản tổng hợp.

## Điều kiện trước khi chạy

**Phải có dự án DS hiện hành khôi phục được, kể cả khi chọn Tạo dự án mới.** Trong Civil 3D, kiểm tra và ghi lại Working Folder và tên dự án đang chọn ở Prospector. Thư mục làm việc, thư mục con của dự án và `_Shortcuts` phải truy cập được; Civil phải đọc được mã dự án. Nếu chưa có dự án hiện hành hợp lệ, hãy thiết lập một dự án khả dụng trong Civil 3D trước. Chỉ tạo cây thư mục hồ sơ trên đĩa là chưa đủ.

Dự án **ban đầu** dùng để khôi phục sau khi lệnh tạm chuyển dự án; dự án **đích** phải được chọn rõ trong biểu mẫu. Không đổi dự án, sửa tệp hay phát hành đồng thời trong lúc chạy. Cần Civil 3D 2027 Core Console nạp được plugin và quyền ghi tại đích.

| Đầu vào | Yêu cầu |
|---|---|
| DWG nguồn | Lưu và đóng, không bị khóa, không lặp đường dẫn. Đóng cả nguồn của DREF có sẵn trên nền. Đơn vị AutoCAD và Civil là mét; mã hệ tọa độ nguồn và nền phải khớp. Kiểm tra cả mốc thực tế: mã giống nhau không tự làm các tuyến trùng hệ quy chiếu. |
| Dùng dự án có sẵn | Chọn dự án DS hợp lệ. Dùng nền sạch chưa gắn dự án hoặc nền thuộc đúng dự án, chỉ chứa DREF hợp lệ, đầy đủ và đã đồng bộ. |
| Tạo dự án mới | Working Folder phải có sẵn, tên thư mục con chưa tồn tại. Dùng DWT/DWG sạch, chưa gắn dự án và không có DREF. |
| Mẫu hoặc nền | Khác DWG nguồn. Không dùng bản khảo sát có mô hình cục bộ, bản đã thêm tim thiết kế, Corridor, Xref, khung tên hoặc hình vẽ khác trong Model/Layout. Có thể chuẩn bị sẵn các kiểu hiển thị. |
| DWG mới | Tên chưa tồn tại, đuôi `.dwg`, thư mục đích đã có. Không dùng tên bản nền để cập nhật tại chỗ. |

## Chọn nguồn, xem trước và phát hành

1. Điền **Working Folder** (thư mục cha), **Thao tác**, **Tên dự án** (một tên thư mục con, không phải đường dẫn), **Mẫu hoặc nền** và **DWG mới**.
2. **Thêm DWG…** → **Đọc nguồn**. Lệnh chỉ liệt kê đối tượng cục bộ thuộc bốn loại: Alignment (tim), Surface (mặt), Profile (trắc dọc) và SampleLineGroup (nhóm cọc). Không chuyển cả bản vẽ, khung trắc, bảng nhãn hoặc Corridor. Nhóm cọc không được rỗng.
3. Đánh dấu từng mục theo **loại, tên, handle và đường dẫn nguồn**. Chọn cả tim mẹ của Profile và nhóm cọc, trừ khi nền đã có đúng DREF tim mẹ. **Chưa hỗ trợ đối tượng con cục bộ dưới tim DREF**: khi đọc nguồn, lệnh bỏ qua tim tham chiếu và các con của nó. Chọn DWG gốc có tim và con cục bộ; không thay bằng một tim khác chỉ vì trùng tên.
4. **Xem trước** không phát hành. Đọc đường dẫn dự án, đích, số DREF nền, số tham chiếu dự kiến và từng thao tác dưới đây. Nếu Civil yêu cầu thêm phụ thuộc, kiểm tra lại cả tim, mặt, profile và nhóm cọc. Khi đổi tệp nguồn, **Đọc nguồn** lại; khi đổi lựa chọn, xem trước lại.
5. Bấm **Tạo tổng hợp**, kiểm tra dự án, số mục sẽ phát hành và DWG mới rồi xác nhận. Lệnh dựng DREF trên bản sao, mở lại để kiểm tra trước khi giao DWG. Chờ kết quả; **Dừng** hoặc Esc yêu cầu dừng ở bước an toàn, không đóng Civil giữa chừng.

| Dòng trong bản xem trước | Cách hiểu |
|---|---|
| Phát hành và tham chiếu | Chưa có shortcut tương ứng. Lệnh sẽ ghi vào dự án rồi tạo DREF. |
| Tham chiếu | Đã có đúng shortcut, còn thiếu DREF trên nền. |
| Giữ | Nền đã có đúng DREF và dự án có đúng shortcut. Không tạo bản trùng. |

## Ví dụ – bổ sung nhánh đường vào trạm bơm

Lần đầu, với dự án đích `DS_TramBom` và nền sạch, chọn Alignment `KS_Truc`, Surface `TN-KS_Truc`, Profile `TN-KS_Truc` và nhóm `NTD-KS_Truc` từ DWG khảo sát trục. Surface và Profile trùng tên nhưng khác **loại**. Đặt đích `TH_01.dwg`. Đối chiếu các phụ thuộc và số lượng trong bản xem trước.

Lần sau, nếu `TH_01.dwg` vẫn chỉ chứa DREF hợp lệ, đóng tệp, chọn **Dùng dự án có sẵn**, dùng nó làm nền và bổ sung các mục của `KS_Nhanh` vào `TH_02.dwg`. Nếu đã vẽ tim thiết kế lên một bản sao, không dùng bản sao đó làm nền. Giữ riêng bản tổng hợp chỉ có tham chiếu.

## Khi có lỗi hoặc phải chạy lại

- **Trùng tên cùng loại nhưng khác nguồn/handle, thiếu shortcut hoặc DREF lỗi:** xác định nguồn đúng trong Prospector, kiểm tra đường dẫn, đồng bộ và đọc lại. Không tự coi đối tượng trùng tên là cùng một tham chiếu.
- **Đã dừng hoặc chưa có DWG đích:** dự án mới và shortcut đã phát hành có thể vẫn còn. Sao chép nhật ký, kiểm tra cả **Đã phát hành** và **Cần kiểm tra phát hành** trong dự án đích. Nếu đã có shortcut, chọn dùng dự án có sẵn và xem trước lại. Nếu đã tạo dự án nhưng chưa có shortcut nào, Civil có thể không đọc được danh mục trống; khi đó chọn tên dự án mới chưa tồn tại; không xóa thủ công `_Shortcuts`.
- **Lỗi phục hồi dự án, quá thời gian hoặc không xác nhận phục hồi:** dừng các thao tác DS khác. Đối chiếu và chọn lại Working Folder cùng dự án ban đầu trong Civil 3D, xác minh lại trước khi tiếp tục. Phục hồi lựa chọn dự án không hoàn tác những shortcut đã ghi.
- **Có DWG đích:** mở lại, kiểm tra dự án liên kết, trạng thái DREF, tim mẹ, loại, tên, vị trí và cao độ. Lệnh so sánh các mẫu trên tim và profile, lý trình và các đỉnh của từng cọc, thống kê mặt và tập tam giác hiển thị đối với TIN (tọa độ làm tròn trên lưới 0,00001 m, có thể lệch ô sát mốc làm tròn); đây không phải phép so khớp toàn bộ hình học hay kiểm tra bố cục in.

[Trở về quy trình 8 lệnh](Quy_trinh_8_lenh_duong.md)
