# Cốt thép 2D và bảng thống kê trong AutoCAD / Civil 3D

## Dùng thử nhanh

Nạp bản plugin đã biên dịch bằng `NETLOAD` trong phiên Civil 3D 2027 thử nghiệm. Mở **bản sao** của bản vẽ mẫu, làm việc trong Model, mặt phẳng XY. Không thử trực tiếp trên bản gốc. Các lệnh vẽ nằm ở nhóm AutoCAD 4 và bảng ở nhóm AutoCAD 8, hoặc gõ trực tiếp tên lệnh.

Chọn đúng đơn vị thực tế của hình vẽ: ví dụ đoạn dài 6 m đo bằng DIST được 6 thì chọn **mét**, được 6000 thì chọn **milimét**. Các kích thước nhập đều bằng **mm**. Tỷ lệ 1:N điều khiển cỡ chữ và bảng, không phóng hình học. Nếu INSUNITS không phải mm, cm hoặc m thì phải tự chọn đơn vị. Không đổi đơn vị DWG để sửa tỷ lệ in.

### AT_Bo_Tri_Thep_2D — mặt cắt chữ nhật

1. Nhập ký hiệu, số cấu kiện giống nhau, B/H, L, lớp bảo vệ đến mép ngoài đai. Bên trái và bên phải mỗi hàng nhập theo đúng thứ tự ghi trên nhãn.
2. Nhập riêng số thanh và đường kính lớp trên (01), lớp dưới (02); nhập Ø và bước tối đa của đai (03). Nhập phần cộng dài cho **một thanh**, gồm tổng phần neo/nối hoặc cả hai móc đai nếu có.
3. Kiểm tra số đai và khối lượng dự kiến. Chọn góc trái dưới mặt cắt ngang. Bỏ chọn đặt tự động nếu muốn tự chỉ điểm chèn mặt dọc.
4. Hai block có cùng mã bộ. Mặt ngang biểu diễn tiết diện các thanh và đai. Mặt dọc vẽ một đường đại diện cho mỗi lớp thép chủ và một đường cho mỗi đai. Số lượng thật theo nhãn. `L` trên nhãn là chiều dài đã cộng, không phải chiều dài chiếu.

### AT_Rai_Thep_2D — dãy thanh theo mẫu

1. Vẽ sẵn tim **một thanh** đúng kích thước bằng Line hoặc Polyline 2D song song XY; Polyline có thể gồm các đoạn cong. Chọn thanh này, nhập ký hiệu, số hiệu, số cấu kiện, Ø và phần chiều dài chưa thể hiện trên tim.
2. Chọn cách chia theo số thanh hoặc bước tối đa. Chỉ hai **tim biên** trên mặt cắt có cùng cao độ, đã trừ bảo vệ. Kiểm tra số lượng và khối lượng rồi xác nhận.
3. Lệnh tạo một block chứa dãy đường tròn tiết diện và nhãn; không sửa đường mẫu. Chọn block mới để thống kê, không chọn đường mẫu. Không rải lại nhóm đã tính trong lệnh bố trí nếu chỉ muốn minh họa thêm.

### AT_Thong_Ke_Thep — bảng CAD

- Chọn các block cần thống kê. Một mặt ngang **hoặc** mặt dọc đại diện đủ ba số hiệu; quét cả hai không làm tăng số thanh. Kiểm tra số hình, số bộ, số block bỏ qua và tổng kg trước khi chọn góc trên trái bảng.
- Bảng gồm 11 cột: cấu kiện, số hiệu, vị trí, Ø, chiều dài một thanh, số thanh/CK, số CK, tổng số, tổng mét, kg/m, kg. Có thể tắt dòng cộng theo Ø. Tổng cuối chỉ cộng các dòng chi tiết. Dùng `AT_Xuat_Bang_Cad_Ra_Excel` có sẵn nếu cần chuyển bảng sang Excel.
- Mỗi lần vẽ tạo mã mới. `COPY` không tạo thêm khối lượng vì vẫn giữ mã cũ. Để tăng số lượng, nhập số CK ngay từ đầu hoặc tạo bộ mới. Các bộ độc lập giống nhau về tên, số hiệu, vị trí, Ø, chiều dài và số thanh/CK được cộng số CK.
- Chỉ đọc dữ liệu do hai lệnh này ghi trên block trực tiếp trong không gian hiện hành. Không nhận hình rời, block lồng, Xref, đối tượng sau EXPLODE hoặc đường thép từ lệnh khác. Không đổi tỷ lệ block. Nếu sửa thiết kế, thay bộ cũ bằng bộ mới và lập lại bảng; sửa hình, chữ hoặc đường mẫu không tự cập nhật số liệu. Bảng đã chèn là ảnh chụp số liệu tại thời điểm lập, không liên kết động.

- Nếu chèn lại định nghĩa bằng `INSERT` mà thiếu thông số, hoặc bản ghi sai số hiệu, vị trí, tên hay số cấu kiện, lệnh dừng và báo handle của block. Chọn lại block gốc hoặc vẽ lại nhóm bị lỗi, không tự loại bỏ nhóm đó khỏi khối lượng. Việc phát hiện mất toàn bộ bản ghi dựa trên tên block nguyên gốc, nên không đổi tên định nghĩa.
- Khi dùng UCS đã dịch hoặc xoay, điểm chọn được đổi sang WCS. Hình cắt và bảng vẫn theo trục XY thế giới. Khi nghiệm thu trên bản sao, thử bắt điểm đã biết ở UCS dịch và xoay, kiểm tra vị trí chèn, hai đầu dãy và trường hợp chọn lẫn block chèn lại bị thiếu dữ liệu.

## Kiểm tra số liệu

- Đặt `t = c + Øđai/2`. Phạm vi tim đai `S = L − 2t`. Số đai `ceil(S/a_max) + 1`, chia đều cả hai đầu. Đai tính theo chu vi tim chữ nhật góc vuông `2[(B − 2t) + (H − 2t)]` cộng phần nhập thêm. Thanh chủ thẳng dài `L − 2c` cộng phần nhập thêm. Tim thanh chủ cách biên `c + Øđai + Øchủ/2`.
- Đơn trọng lý thuyết `π × Ø² × 7850 / 4.000.000` kg/m với Ø bằng mm. Tính tổng trước khi làm tròn hiển thị. Không tự cộng hao hụt, neo, nối, bán kính uốn hoặc móc. Không thay thế kiểm toán chịu lực hay kiểm tra cấu tạo theo tiêu chuẩn.
- Ví dụ đối chiếu (không phải chỉ định thiết kế): D1 × 2, B/H/L = 300/500/6000, c = 25, trên 2Ø16 cộng 0, dưới 3Ø20 cộng 200, đai Ø8 bước tối đa 150 cộng 160. Một cấu kiện có **41 đai**, bước 148,55 mm; các chiều dài lần lượt là 5950, 6150, 1528 mm. Hai cấu kiện: **92 thanh, 185,996 m, 178,01 kg**.
- Trên bản thử: lưu và mở lại; chọn riêng một mặt rồi chọn cả hai, đối chiếu cùng kết quả. Thử thêm một dãy từ thanh mẫu dài 2750 mm, rải 5 thanh trong đoạn tim 800 mm: phải được bước 200 mm và 13,750 m cho một CK. Kiểm tra chữ, layer và bố cục khi in trước khi phát hành.
