# Định vị và kiểm tra tim CAD–NTD

Dùng cho mô hình khảo sát. Xem [hướng dẫn chạy lô](../../../../MyFirstProject/Documentation/CT_Chuyen_NTD_Hang_Loat.md) để chọn trường trên form hoặc lập danh sách JSON.

## Chọn nguồn hình học

- Người dùng chỉ định **điểm đầu và phương đầu**: dùng XY đầu trong WCS và phương đoạn thẳng đầu theo chiều tăng lý trình. Phương vị tính từ Bắc thuận chiều kim đồng hồ. Không so chiều dài đoạn chỉ hướng với cả tuyến. NTD cung cấp lý trình từ 0, cao độ, điểm ngang và góc tiếp theo: góc ngoặt = π − góc POLE (radian); tại đỉnh gãy dùng phân giác.
- Người dùng chọn **toàn tim CAD**: giữ hình học và chiều CAD; NTD cung cấp lý trình, cao độ và độ lệch trái/phải. Với tim gãy, dựng đường đối chứng từ cùng gốc và phương đầu, so từng đỉnh theo thứ tự. Theo bộ kiểm hiện tại, chênh tổng chiều dài phải dưới 1 mm, lệch lý trình từng đỉnh tối đa 1 mm và XY tối đa 2 mm. Đây là sai số đối chiếu dữ liệu, không xác nhận vị trí thực địa.
- Không tự đổi chế độ, đảo chiều, dịch hoặc co giãn lý trình để chạy qua lỗi. Nếu chưa rõ vai trò của CAD, kiểm tra dữ liệu và chỉ hỏi khi còn hai cách hiểu dẫn đến hình học khác nhau.

## Chạy và kiểm tra

1. Dùng đúng thư mục và tuyến được giao. Ghép từng cặp DWG–NTD; xác minh đối tượng Model, điểm đầu, hướng, đơn vị và mốc. Nếu có nhiều ứng viên, cần xác định đúng Handle. Không dùng lại Handle, layer, tọa độ hoặc phương vị của tuyến trước.
2. Mặc định dùng mét. Khi INSUNITS=0 hoặc 1, không tự đổi tỷ lệ. Chỉ xét ngoại lệ “Kiểm mét” cho toàn tim gãy từ ba đỉnh, có bằng chứng tọa độ thực theo mét và mọi đỉnh đạt kiểm tra. Ghi rõ ngoại lệ. Nếu chỉ có đoạn định hướng và đơn vị chưa rõ, dừng để xác minh.
3. Lý trình trùng khác cao độ: mặc định dừng. Chỉ cho phép tách 2 mm khi đã xác minh hai cặp bậc đối ứng, cách nhau trên 4 mm, không có đỉnh hoặc điểm ngang tại bậc. Giữ cao độ, ghi lý trình trước/sau và không sửa NTD gốc.
4. Dùng CT_Chuyen_NTD_Hang_Loat hoặc bộ chạy JSON của dự án với Civil 3D 2027 Core Console và .NET. Tiến trình dựng không phụ thuộc MCP; không tự chuyển sang COM. COM chỉ là phương án dự phòng cho thao tác đã xác định cần giao diện và được phép. Không thay đổi quy trình MCP khi nghiệm thu trực tiếp.
5. Dựng từng tuyến trên bản sao mẫu, lưu ra DWG mới. Mở lại kiểm tra tim, PVI, TIN, mặt cắt, nhãn, bảng và nguồn liên kết. Đối chiếu mã băm nguồn và mẫu trước/sau. Với tim cong, kiểm tra chiều bằng mốc độc lập và kiểm tra TIN phủ tim giữa cọc, nhất là tại tiếp điểm. Nếu chưa kiểm được, không kết luận đạt chỉ vì chiều dài khớp.
6. Báo riêng trạng thái DWG, PDF và phần chưa kiểm chứng. Nếu -PLOT báo `Unknown command "AS"`, đọc lời nhắc ngay trước lỗi, kiểm tra tên bảng nét CTB/STB phù hợp rồi thử lại trên bản sao. Xác minh số trang, khổ giấy và nội dung; in thử từ Model không thay nghiệm thu Layout. Không gọi mô hình địa hình tự nhiên là hồ sơ thiết kế hoàn chỉnh.
