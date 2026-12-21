# Chuyển NTD thành bản vẽ Civil 3D 2027

Lệnh `CT_Chuyen_NTD_Sang_Civil3D` • Tool Palette → Civil → 7. Điểm (CogoPoint) → Chuyển NTD sang Civil 3D. Mỗi lần chạy tạo **một bản vẽ mới**, không nhập vào bản vẽ đang mở.

## Thực hiện

1. Trong Civil 3D 2027, dùng `NETLOAD` nạp DLL plugin mới nếu lệnh chưa có. Mở bình đồ nếu định chọn hai điểm, sau đó gõ `CT_Chuyen_NTD_Sang_Civil3D`.
2. Chọn **NTD**, kiểm tra tên tuyến. Dùng mẫu [C3D-GT-2024 - Toi uu.dwg](../../CAD%20file/C3D-GT-2024%20-%20Toi%20uu.dwg) trong thư mục CAD file. Chọn **Lưu tại…** và đặt tên DWG chưa tồn tại. Lệnh không ghi đè tệp cũ.
3. **Định vị:** ở thẻ Model của bình đồ đơn vị mét, chọn điểm đầu và điểm thứ hai trên đoạn thẳng đầu theo chiều tăng lý trình. Hoặc nhập Đông (X CAD), Bắc (Y CAD) và phương vị tính từ Bắc theo chiều kim đồng hồ, đơn vị độ. Không dùng dấu phân cách hàng nghìn. Nếu chưa có tọa độ, chỉ để xem hình tuyến, chọn **Hệ cục bộ** (0,0; hướng Đông) với mẫu chưa gán hệ tọa độ. Không dùng kết quả cục bộ để bố trí ngoài thực địa.
4. Chọn **Tạo DWG mới**. Kiểm tra lý trình cuối, số PVI, mặt cắt, cảnh báo và tệp đích trước khi xác nhận. Hủy nếu điểm đầu, hướng tuyến hoặc cao độ chưa rõ. Mỗi lần đổi tệp NTD cần kiểm tra lại thông số định vị.
5. Đợi Civil 3D Core Console dựng và mở lại bản sao để kiểm tra. Khi xuất thành công, Civil 3D tự mở và chuyển sang DWG mới trong cùng phiên, không đóng hay sửa bản vẽ ban đầu. Nếu không tự mở được, dùng `OPEN` với đường dẫn trong thông báo. Trong Model, bình đồ ở trên, trắc dọc ở giữa và trắc ngang phía dưới. Kiểm tra trực quan nhãn và bố cục trước khi in.

## Dữ liệu và giới hạn

- Đọc NTD dạng văn bản UTF-8 hoặc ASCII, tiêu đề `TDN` / `Version 3.5`, phân cột bằng tab, `TYPEINPUT` toàn số 0. `POLE` có tên, lý trình từ 0 m, cao độ, hai giá trị 0 và góc tại đỉnh (radian, π khi đi thẳng). `TARGETL` âm, `TARGETR` dương; độ lệch tính từ tim, cao độ tuyệt đối. Cần ít nhất một mặt cắt có đủ hai bên. Không tự thêm bán kính cong, đường đỏ hay corridor.
- Hai dòng trùng lý trình và cao độ có thể dùng chung một PVI khi dữ liệu tương thích. Nếu cùng lý trình nhưng khác cao độ, mặc định dừng. Chỉ bật **Cho phép tách 2 mm** sau khi xác minh có hai cặp bậc đối ứng như TCQL1: giữ cao độ và dịch hai điểm trong theo chiều dọc tuyến. Không dùng tùy chọn này để bỏ qua dữ liệu sai.
- Tim được tính theo góc và chiều dài NTD, không tự khớp tọa độ mọi đỉnh với bình đồ. Tại đỉnh, hướng ngang lấy theo phân giác. Cần đối chiếu các điểm khống chế và mút cọc với tài liệu khảo sát. Riêng TNB tại D10-C12, mút cách tim 25 m có thể lệch khoảng 3,30 m so với cách lấy hướng bằng dây cung ngắn ở bản dựng trước. Chưa xác nhận ngoài thực địa.
- Kết quả gồm Alignment, đường tự nhiên dạng Profile Layout (không tự thay đổi khi sửa TIN), Profile View, TIN có đường gãy tim và mặt cắt, Sample Line Group, Sample Line, Section và Section View. TIN nội suy giữa mặt cắt, không phải số đo phủ kín.
- Lệnh đọc style từ đối tượng minh họa trên bản sao mẫu ở đơn vị mét, một tim, một nhóm cọc, một mặt EG, không Xref. Trắc dọc dùng `TRẮC DỌC DO THI KHAO SAT` (5 hàng), trắc ngang dùng `TRAC NGANG KHAO SAT 1-1000` (2 hàng), đối chiếu các hàng tự nhiên của mẫu, không dùng số đo cho hàng thiết kế. Mẫu khác cấu trúc, mẫu trắng hoặc bản vẽ dự án đang dùng không phải mẫu thay thế tương đương.
- Lệnh không sửa bản vẽ gốc. Mô hình minh họa trong Model chỉ được dọn trên bản sao tạm. Khi kiểm tra lại, sai số cho cao độ TIN, lý trình và PVI là 1 mm; độ lệch ngang 2 mm. Đây là ngưỡng kiểm tra chuyển đổi so với dữ liệu tính từ NTD, không xác nhận độ chính xác tọa độ ngoài thực địa. Nếu kiểm tra thất bại, không xuất bản vẽ. Kiểm tra đường dẫn DLL được tin cậy và cài đặt Civil 3D khi không nạp được Core Console.

## Nhóm trắc ngang (Civil 3D 2027)

Lệnh tạo một `SectionViewGroup` theo chế độ Draft cho mỗi tuyến mới, tương ứng **Create Multiple Views**. Trong Prospector, mở tuyến → nhóm cọc `NTD-<tên tuyến>` → Section View Groups để kiểm tra. Civil 3D đặt tên nhóm; từng khung lấy tên theo tuyến và cọc. Các bản vẽ đã có không tự đổi.

Cả lệnh đơn và hàng loạt dùng **Group Plot Style `A3 SECTION FIT ALL`** theo bản TNN đã hiệu chỉnh. Civil 3D xếp cọc từ trên xuống, rồi sang cột kế tiếp theo kích thước thực của khung. Không dời khung sang lưới cố định sau **Update Group Layout**. Nếu thiếu kiểu này, hãy kiểm tra lại mẫu khảo sát.

Mỗi mặt cắt giữ hai hàng bảng tự nhiên và nhóm `Duong giong (EG)` neo đáy khung, giá trị neo 0, lọc điểm 0,1 m. Không giữ ba nhóm nhãn mặc định Offset, Minor Offset và Segment tự sinh trên khung mới. Khi mở lại, lệnh kiểm tra nhóm khung, kiểu xếp, liên kết cọc, đường gióng, nhãn và phạm vi hình học. Vẫn cần xem bản in để duyệt chữ và khoảng cách.
