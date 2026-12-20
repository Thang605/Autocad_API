# Thiết kế: Chạy thiết kế đường theo tuyến – Civil 3D 2027

20/12/2026 • Đã duyệt chạy liên tiếp, tự tìm PVI khi chưa nhập đủ và giữ mọi đỉnh khóa • Plugin Civil3D_Tools, .NET 10 Windows x64

## Mục tiêu và lựa chọn

Kỹ sư khai báo một lần, chọn các tuyến rồi bấm **Chạy**. Một tuyến đủ dữ liệu chạy đến hết mà không yêu cầu bấm qua từng hộp thoại. Một tuyến thiếu dữ liệu dừng đúng bước, nêu nguyên nhân, lý trình và dữ liệu cần sửa. Tuyến độc lập tiếp tục. Hỗ trợ hủy an toàn giữa các bước. Không tự phát hành thay kỹ sư.

- **Anh đã chọn:** chạy liên tiếp theo tuyến, kiểm tra, khôi phục và chạy tiếp. Chi phí là phải quản lý phiên bản dữ liệu và kiểm tra đầu ra từng bước.
- Không chọn bảy lệnh rời phải duyệt từng bước (dễ kiểm soát nhưng lặp thao tác), cũng không chỉ xuất báo cáo (không tạo được mô hình).
- Đề xuất một lệnh mới `CT_Thiet_Ke_Tuyen_Tu_Dong` ở C10. Gọi dịch vụ trong plugin, không mô phỏng nhấn nút, không xếp chuỗi lệnh tương tác. Giữ nguyên các lệnh độc lập hiện có. Dùng chung cho nhiều dự án; không gắn cứng tên tuyến, tên máy hoặc thông số Đồng Điền.

## Người dùng nhìn thấy gì

```text
Công trình | Cấu hình tuyến | Thư mục kết quả         [Kiểm tra đầu vào]
Chọn  Tuyến   DWG nguồn   Tim/EG    Bước đã lưu    Tình trạng / Cách xử lý
 ☑    TCQL1   …           …         Bình đồ        Thiếu mực nước tại Km0+155,31
 ☑    2A2     …           …         …              …
[Nhập cấu hình] [Xuất mẫu] [Chạy] [Tiếp tục] [Hủy sau bước này] [Mở kết quả]
```

Một form WinForms tiếng Việt, thay đổi kích thước được, lưu lựa chọn hợp lệ theo phiên, không lưu quyền nạp mã. Bảng tuyến và cấu hình JSON có phiên bản, đường dẫn tương đối theo dự án, xem danh sách lỗi trước khi chạy. Giữ đúng tên/chỉ định đối tượng trong DWG nguồn đã lưu, TIN, tim, mẫu, style, bộ tiêu chuẩn, tốc độ, bảng thông số, điểm khống chế và phạm vi. Không nhận ObjectId từ phiên khác. Không tự lấy bản đang mở, không ghi vào bản tổng hợp Data Shortcuts. Mọi ví dụ là dữ liệu thử, không là thông số áp dụng.

## Bảy nhóm, theo thứ tự phụ thuộc

1. **Bình đồ.** Dùng Alignment thiết kế đã chọn hoặc dựng tim độc lập từ đường đỉnh và thông số từng PI. Kiểm đơn vị mét, hệ tọa độ/cao độ, liên tục, bán kính, chuyển tiếp, đoạn chêm, phạm vi TIN và điểm giữ. Báo từng đỉnh, không tự hạ R hoặc bỏ đỉnh. Chốt phiên bản dùng tính tiếp, không ghi đè tim gốc hay tuyên bố nghiệm thu. Không hỗ trợ phương trình cọc ở bản đầu.
2. **Thủy văn, cầu/cống sơ bộ** chạy trước đường đỏ để lấy cao độ khống chế. Xác nhận danh sách giao cắt theo tim mới bằng tọa độ và phạm vi; không dùng nguyên lý trình tim cũ. Chấp nhận Q thiết kế có nguồn, tần suất hoặc tính hợp lý Q = C i A / 3,6 (i mm/h đúng thời đoạn tập trung, A km², Q m³/s) chỉ trong miền áp dụng do kỹ sư xác nhận. So sánh phương án cống theo Manning dòng đều với tiết diện ướt, độ nhám, dốc năng lượng, kiểm tra vận tốc và chiều dày phủ; cầu theo diện tích thoát nước hữu hiệu cần thiết Q/V, mặt cắt sông, mực nước, tĩnh không và chiều cao kết cấu. Xuất bảng phương án và ràng buộc cao độ. Không thay tính nước dềnh, khống chế vào/ra, xói, nền móng, kết cấu chịu lực hoặc bản vẽ thi công. Thiếu dữ liệu khống chế đã xác nhận thì dừng; không suy từ KMZ. Có thể khai báo rõ tuyến không có giao cắt đã khảo sát.
3. **Đường đỏ.** Tạo Profile mới và trắc dọc từ tim, EG, các điểm khống chế cao độ, dốc giới hạn và thông số cong đứng. Dùng PVI bắt buộc, bố trí cong đứng parabol theo thông số kỹ sư cung cấp. Kiểm cao độ thực trên đường cong tại các điểm khống chế, đầu/cuối, khoảng phủ, độ dốc, chồng lấn; xung đột thì báo thay vì dịch điểm giữ. Không lấy đường tự nhiên thay thiết kế.
4. **Siêu cao và mở rộng.** Tra theo tiêu chuẩn, tốc độ, R và hướng cong từ bảng dự án có phiên bản; tính hai bên theo lý trình, đoạn vuốt và trục quay đã chọn. Xuất bảng các điểm đổi dốc/bề rộng, tạo dữ liệu điều khiển Corridor. Không ngoại suy bảng thiếu, không cộng dồn đoạn vuốt chồng nhau. Kiểm lại mặt cắt thực tại các mốc chuyển tiếp.
5. **Assembly, Corridor, trắc ngang.** Chọn Assembly phù hợp hoặc tạo bằng PKT đã đối chiếu, được tin cậy cho lần chạy. Đối chiếu [thư viện mẫu](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/CAD%20file/TRA_CUU_MAT_CAT_NGANG.md). Gán baseline, vùng, target bề rộng/cao độ/EG, dựng lại, kiểm bề mặt Top/Datum, điểm nối, mã vật liệu, nhóm cọc, Section và Section View theo mẫu. Không có target tương ứng hoặc thiếu style thì dừng; không dựng hình 2D thay thế. Loại trừ đoạn cầu và phần đoạn dùng chung do tuyến khác phụ trách theo ranh đã xác nhận.
6. **Khối lượng.** Đọc nguồn mặt cắt và vật liệu Civil 3D, bóc tách đào, đắp và từng lớp áo đường theo lý trình, mã công tác, đơn vị. Dùng diện tích trung bình hai đầu trên từng khoảng liền kề có đủ số liệu và ranh phân đoạn. Không cộng trùng QTO và tích phân, không nối qua khoảng thiếu. Tạo bản sao [THKL_Hai_ranh.xlsm](file:///C:/Dropbox/0.AI%20AGENT/6.C%23/Autocad%202026_API/output/Khoi%20luong/THKL_Hai_ranh.xlsm), giữ macro, sheet THKL và liên kết Data, bỏ ví dụ, không dùng hệ số rãnh cho áo đường, số nhập tay màu đỏ. Kiểm lại công thức và in trên Excel trước bàn giao thực.
7. **Hồ sơ.** Thuyết minh dự thảo theo dữ liệu thực và giới hạn tính toán, dự toán chi phí trực tiếp bằng khối lượng × đơn giá do người dùng cấp theo mã, đơn vị, địa phương và thời điểm. Không tự gán 0 khi thiếu đơn giá. Xuất danh mục phiên bản, cảnh báo, bảng và DWG đã kiểm tra vào thư mục riêng; tổng hợp toàn dự án chỉ khi đủ tuyến, ranh và nguồn chung hợp lệ. Không ký, gửi hoặc ghi đè bộ phát hành.

## Phạm vi bản đầu sau rà soát

- Mỗi tuyến có một DWG đã lưu với địa hình và tim hoặc đường đỉnh. Nhận Data Shortcuts có sẵn khi kiểm tra được nguồn và tình trạng đồng bộ. Không tự lập dự án Data Shortcuts, sửa XML hay chọn ngầm một nguồn ở DWG khác. Tim tham chiếu chỉ đọc; cần Alignment cục bộ để ghi siêu cao.
- Dự án khai báo riêng các điểm khống chế, PVI đã khóa, dải cao độ, bước xét và quy tắc cong đứng. Đề xuất cho phép tự tìm PVI trung gian trên lưới đã khai báo; ưu tiên thỏa mọi ràng buộc, sau đó giảm tổng sai lệch tuyệt đối với EG có trọng số theo chiều dài, ưu tiên ít đỉnh khi bằng nhau. Đây là tiêu chí sơ bộ, không phải tối ưu chi phí. Không tìm được phương án trên lưới thì báo rõ, không tuyên bố không có nghiệm ngoài lưới. Nếu nhập đủ PVI thì giữ nguyên, dựng và kiểm tra.
- Nếu có nhiều phương án cầu/cống, chỉ chuyển sang đường đỏ phương án đã được chỉ định trước theo mã và có kiểm tra đạt trong phạm vi tính sơ bộ. Thiếu hoặc mâu thuẫn thì giữ bảng so sánh, yêu cầu bổ sung, không tự đổi khẩu độ để hợp thức hóa đường đỏ.
- Các khoảng tra R phải ghi rõ biên đóng/mở, mỗi vị trí khớp đúng một dòng. Không nội suy ngầm. Dừng nếu chồng vuốt, thiếu dòng, thiếu dung sai dự án cho tọa độ, bề rộng, cao độ và dốc hoặc sai lệch vượt dung sai.
- Mỗi đoạn chung có một tuyến chịu trách nhiệm duy nhất, khai báo ranh theo lý trình từng tuyến và đối chiếu tọa độ. Chỉ tuyến đó tính khối lượng, tuyến còn lại loại trừ; không chủ hoặc nhiều chủ thì khóa tổng hợp. Khối lượng kết cấu cầu/cống nếu chưa có bảng riêng phải ghi rõ ngoài phạm vi dự toán đường, không coi là bằng 0.

## Kiểm tra và phục hồi

- Một phiên ghi cho mỗi bộ kết quả. Chạy tuần tự, API Civil trên luồng CAD. Kiểm tra đầu vào không ghi DWG. Phân biệt cảnh báo không cản trở với thiếu dữ liệu, sai phiên, lỗi API, sai số vượt giới hạn và xung đột bắt buộc dừng. Hỏng phiên CAD, mất khóa chung hoặc nguồn chung đổi: dừng toàn hàng đợi.
- Mỗi bước làm trên bản sao mới từ bản đã lưu gần nhất, không dùng bản có chỉnh sửa chưa lưu. Kiểm đường dẫn, tham chiếu, khóa và chữ ký nội dung nguồn. Giao dịch có phạm vi; chỉ đóng tài liệu riêng do lệnh mở, trả lại tab ban đầu. Lưu, mở lại, kiểm đúng đối tượng, liên kết và tệp xuất trước khi ghi mốc thành công. Bước chỉ tính bảng không sao DWG vô ích.
- Ghi nhật ký theo tuyến và bước, phiên bản plugin/cấu hình, mã băm nguồn và đầu ra, lý do lỗi. Công bố mốc bằng đổi tên nguyên tử trong cùng ổ sau khi đủ tệp. Lỗi: hủy giao dịch chưa lưu, cô lập bản ghi dở, giữ nguyên mốc tốt, không thử lại lệnh ghi một cách mù quáng. Khởi động lại: xác minh lại mốc liên tiếp từ đầu; nếu thay đơn giá chỉ lập lại dự toán và hồ sơ, nếu đổi tim chạy lại từ đầu. Không tự thay đổi dữ liệu người dùng đã chỉnh.

## Nghiệm thu công cụ

Kiểm thử riêng tính toán và phục hồi: thiếu dữ liệu, trùng tuyến, lệch đơn vị, đổi nguồn, lỗi sau khi lưu nhưng trước khi công bố, khởi động lại, chạy lặp, gián đoạn nhiều tuyến, sai số công thức và chống cộng trùng. Kiểm thử Civil trên bản TEST riêng được phép: tuyến ngắn đủ dữ liệu, tuyến có xung đột, TCQL1 thiếu thủy văn, hai tuyến chung đoạn. Kiểm mốc sau mở lại, không đổi DWG/XML nguồn; đối chiếu Excel và bản in. Tách kết quả kiểm thử tự động với kiểm tra thật. Quyết định kỹ thuật nội bộ về cách chia lớp, cách ghi nhật ký, bố trí chi tiết form và thư viện xử lý thuộc người triển khai, không thay đổi các điều kiện trên.
