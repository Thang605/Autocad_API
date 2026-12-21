# Quy trình 8 lệnh đường trong Civil 3D 2027

Dùng quy trình này để đi từ số liệu khảo sát NTD đến bản tổng hợp tham chiếu, phương án tim và Assembly điển hình. Có thể bắt đầu ở bước phù hợp với dữ liệu đã có. **Nắn tránh vật cản là bước tùy chọn**; kiểm tra lại tim sau mỗi phương án. Bộ lệnh không tự lập đường đỏ, dựng Corridor hay tính khối lượng.

## Chọn lệnh theo công việc

Mở một phiên Civil 3D 2027 chưa nạp phiên bản khác của plugin. Dùng `NETLOAD` chọn **một** DLL Civil3D_Tools đã kiểm tra trong [thư mục bản dựng](../bin/Debug/). Giữ các tệp phụ thuộc cạnh DLL. Không cần bật MCP. Nếu plugin đã được nạp trong phiên cũ, không nạp chồng hai phiên bản.

Gõ tên lệnh, hoặc vào Tool Palette: **C10** hồ sơ và Data Shortcuts, **C7** NTD hàng loạt, **C1** ba lệnh tim tuyến, **C3** hai lệnh Assembly. Bấm tên trong bảng để xem hướng dẫn chi tiết. Hãy thử trước trên một bản sao. Sau khi sửa tim thiết kế ở bản nguồn và lưu, dùng **Synchronize** ở bản tổng hợp; không chuyển DREF thành tim cục bộ.

| Bước | Lệnh | Đầu vào → kết quả cần kiểm tra |
|---|---|---|
| 1 | [CT_Tao_Cong_Trinh](CT_Tao_Cong_Trinh.md) | Thư mục cha, tên công trình, nhóm hồ sơ và tệp cần chép → cây thư mục trên đĩa. Xem trước xung đột. Bước này **không** tạo dự án Data Shortcuts. |
| 2 | [CT_Chuyen_NTD_Hang_Loat](CT_Chuyen_NTD_Hang_Loat.md) | Mỗi hàng một NTD, mã tuyến, mẫu khảo sát, gốc và hướng → một DWG mới cho mỗi hàng hợp lệ. Đọc nhật ký, kiểm tra từng tuyến rồi đóng DWG. |
| 3 | [CT_Tong_Hop_Data_Shortcuts](CT_Tong_Hop_Data_Shortcuts.md) | DWG nguồn đã đóng, dự án DS đích và nền sạch hoặc nền DREF hợp lệ → shortcut trong dự án và DREF trong DWG tổng hợp mới. Kiểm tra cả dự án ban đầu sau khi chạy. |
| 4 | [CTA_Thiet_Ke_Tim_Tuyen](CTA_Thiet_Ke_Tim_Tuyen.md) | Đường đỉnh chỉ có đoạn thẳng, cách giữ PI, R, Ls và ngưỡng thiết kế → Alignment độc lập trong bản vẽ làm việc. Kiểm tra điểm khống chế và chiều tuyến. |
| 5 | [CTA_Nan_Tuyen_Tranh_Chuong_Ngai](CTA_Nan_Tuyen_Tranh_Chuong_Ngai.md) | Tim, ranh một vật cản, PI tự do và phạm vi cần bảo vệ → danh sách phương án thử. Chỉ khi chọn và xác nhận mới tạo tim mới. |
| 6 | [CTA_Kiem_Tra_Tim_Tuyen](CTA_Kiem_Tra_Tim_Tuyen.md) | Tim thiết kế, tim khảo sát, TIN, tiêu chuẩn, tốc độ và bước lấy mẫu → kết quả theo lý trình thiết kế. Xuất CSV nếu cần; **Vẽ dấu lỗi** mới thêm ký hiệu vào DWG. |
| 7 | [CTC_Tao_Mat_Cat_Dien_Hinh](CTC_Tao_Mat_Cat_Dien_Hinh.md) | Ba gói PKT đúng phiên bản và nguồn tin cậy, thông số từng bên, lớp kết cấu, kiểu và điểm đặt → Assembly hai nhóm, mỗi bên mặt đường, lề và taluy. |
| 8 | [CTC_Kiem_Tra_Assembly](CTC_Kiem_Tra_Assembly.md) | Assembly đã lưu và mở lại → kiểm cấu trúc chung hoặc so quy cách hai phía, đọc cả mục chưa đối chiếu. Có thể xuất toàn bộ báo cáo TXT. |

## Phân biệt nguồn, nền và bản thiết kế

1. **Nguồn khảo sát:** giữ NTD gốc và DWG từng tuyến ở vị trí ổn định. Mẫu chuyển NTD cần đối tượng minh họa và kiểu khảo sát. Giữ cao độ tim cả ở cọc không có trắc ngang. Cần ít nhất một mặt cắt đủ hai bên để lập TIN. Không dùng tuyến đặt cục bộ tại (0; 0), hướng Đông để ghép với số liệu đã định vị.
2. **Bản tổng hợp:** Data Shortcuts (DS) lưu liên kết tới nguồn; đối tượng đọc qua liên kết trong DWG là DREF. Dùng mẫu sạch chưa gắn dự án khi tạo dự án mới. Với dự án có sẵn, có thể dùng lại nền chỉ có DREF hợp lệ thuộc đúng dự án. Không dùng DWG mẫu khảo sát chứa mô hình làm nền sạch.
3. **Bản thiết kế:** giữ riêng bản tổng hợp chỉ có DREF. Tạo bản sao được phép chỉnh sửa trước khi thêm tim thiết kế, ranh vật cản, dấu lỗi hoặc Assembly. Kiểm tra liên kết sau khi sao chép. Tim mới độc lập, không tự thay đổi theo tim khảo sát. Lưu từng phương án dưới tên riêng.

**Điều kiện bắt buộc của bước 3:** ngay cả khi định tạo dự án mới, Civil 3D phải có **dự án DS hiện hành khôi phục được**. Ghi lại Working Folder và tên dự án ban đầu; kiểm tra thư mục `_Shortcuts` và khả năng đọc mã dự án trước khi chuyển. Dự án đích được chọn riêng. Nếu báo lỗi phục hồi, kiểm tra và đặt lại dự án ban đầu trước khi tiếp tục. Dừng giữa chừng không xóa shortcut đã phát hành.

Chỉ chọn Alignment, Surface, Profile và Sample Line Group cục bộ trong DWG nguồn. Khi chọn Profile hoặc nhóm cọc, cần đúng tim mẹ trong lựa chọn hoặc trên nền. **Chưa hỗ trợ đối tượng con cục bộ dưới tim DREF.** Nếu danh sách thiếu con, kiểm tra loại tim mẹ và tìm DWG có cả tim mẹ và con cục bộ. Không ghép chỉ theo tên.

## Ví dụ xuyên suốt – đường vào trạm bơm và nhánh vận hành

Các tên và số sau chỉ minh họa. Khi áp dụng công trình khác, thay bằng mốc, quy cách, tiêu chuẩn và vận tốc của công trình đó.

- **Hồ sơ và khảo sát:** lập hồ sơ `Duong_Tram_Bom`, tách nhóm số liệu gốc, DWG khảo sát, tổng hợp và thiết kế. Chuyển hai NTD với mã `KS_Truc`, `KS_Nhanh`. Giả sử trục đi về Đông, nhánh đi về Bắc, nhập phương vị 90° và 0° cùng tọa độ đầu riêng. Đối chiếu vị trí đấu nối, cao độ và biên TIN trước khi tổng hợp.
- **Tham chiếu:** chọn dự án đích `DS_TramBom`, tạo `TH_01.dwg`. Kiểm tra đúng loại đối tượng: `TN-KS_Truc` có thể là tên của cả Surface lẫn Profile. Giữ nguyên `TH_01.dwg` làm nền tham chiếu cho lần bổ sung sau; thiết kế trên bản sao `TK_01.dwg`.
- **Bình đồ:** từ đường đỉnh trục, tạo `TK_Truc_PA1`. Nếu vướng nhà van, chọn ranh ngoài nhà van, giữ các điểm đấu nối, chỉ cho dịch PI được phép và thử tạo `TK_Truc_PA2`. Dùng cùng tiêu chuẩn, vận tốc, tim `KS_Truc`, mặt TIN `TN-KS_Truc` và bước lấy mẫu để so hai phương án. Xuất riêng kết quả từng lần; lý trình của hai tim có thể khác nhau.
- **Mặt cắt:** giả sử mặt trái 3,25 m, phải 3,75 m, lề mỗi bên 0,75 m, tổng nền 8,50 m. Khi nắn tim, nhập riêng phạm vi trái 4,00 m và phải 4,50 m cho phần nền tính từ tim, rồi cộng các thành phần ngoài nền theo kịch bản. Khi tạo Assembly, dốc mặt −2% nhập `-2` ở ô phần trăm; khi kiểm tra Assembly nhập `-0,02` ở ô tỷ số. Kiểm tra riêng các lớp kết cấu và điểm móc ngoài của từng bên.

## Trước khi dùng kết quả

- Xác nhận đơn vị AutoCAD và Civil là mét, hệ tọa độ và mốc thực tế phù hợp. Lưu, mở lại và đối chiếu hình học, nhãn, kiểu, bảng trắc, liên kết và nguồn dữ liệu. Không lấy cao độ khảo sát để điền hàng thiết kế.
- Nếu bị gián đoạn, kiểm tra những gì đã ghi trước khi chạy lại: thư mục đã tạo, hàng NTD đã giao, dự án và shortcut đã phát hành. Không ghi đè kết quả cũ. Lưu nhật ký và báo cáo theo phiên bản DWG.
- Tim nằm trong TIN tại các mẫu không chứng minh đủ địa hình đến chân mái. Phương án tránh một vật cản chỉ xét kịch bản bề rộng đã nhập. Assembly không có địa hình đích không cho biết chân taluy thực. Kiểm tra riêng trắc dọc, tầm nhìn, siêu cao, mặt cắt thực tế và các ràng buộc công trình.
