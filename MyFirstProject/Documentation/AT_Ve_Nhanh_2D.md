# Vẽ nhanh 2D — AutoCAD / Civil 3D 2027

## Bắt đầu

1. Chạy thử trên bản sao DWG **đơn vị mét**. Dùng `NETLOAD` nạp bản DLL vừa build trong phiên Civil 3D 2027 chưa nạp bản cũ. Bản `-SideBySide` không đổi đích `RELOAD` mặc định.
2. Gõ `AT_Show_Palette`, tìm `ve nhanh 2d` hoặc mở **AutoCAD — 10. Vẽ nhanh 2D**. Nếu dùng danh mục riêng cũ, dùng `AT_Palette_Config` để chọn danh mục mới hoặc gõ trực tiếp tên đầy đủ bên dưới.
3. Tùy chọn: dùng `APPLOAD` nạp `MyFirstProject/My Lisp/CAD/VeNhanh2D.lsp` sau DLL trong bản vẽ thử. Xem dòng lệnh (F2) để biết phím đã nhận. Nếu gặp tên có trong PGP, lệnh CAD hoặc Lisp đã nạp, chương trình thử thêm `V` phía trước, ví dụ `VML` thay cho `ML`. Khi không có phím trống hoặc không đọc được PGP, dùng tên đầy đủ. Không ghi thay đổi vào PGP.
4. Chọn layer, kiểu và thông số, bấm **Chọn và vẽ**. Có thể bấm **Chọn trên bản vẽ** trước để trở về hộp thoại kiểm tra. Khi mở lại trong cùng DWG, **Chọn lại** thay dữ liệu cũ; **Vẽ theo lựa chọn** dùng lại dữ liệu đã nhớ và có thể tạo đối tượng chồng nhau. Esc khi chọn giữ dữ liệu trước, Hủy đóng hộp thoại mà không tạo hình.

## Danh sách lệnh

| Phím đề xuất | Tên lệnh đầy đủ | Cách chọn |
|---|---|---|
| `D1` | `AT_Dim_Lien_Tuc` | Chọn lần lượt các điểm đo, Enter rồi đặt đường kích thước. |
| `D2` | `AT_Dim_Polyline` | Đo các cạnh thẳng và chiều dài cung của Polyline 2D. |
| `D3` | `AT_Dim_Theo_Duong_Quet` | Đặt đoạn quét qua các đối tượng đã chọn, đo các giao điểm theo thứ tự. |
| `OO` | `AT_Offset_Lien_Tiep` | Chọn đường gốc và một điểm phía cần offset. Các bước được cộng dồn. |
| `XX` | `AT_Ve_Tim_Giua_Hai_Duong` | Chọn hai Line hoặc Polyline mở. Nối trung điểm theo chiều dài tương đối. |
| `HT` | `AT_Hatch_Vat_Lieu` | Tô riêng các biên kín theo mẫu bê tông, đất hoặc đá. |
| `VC` | `AT_Ve_Cot_Thep` | Chọn góc trái dưới tiết diện chữ nhật. Bố trí hai hàng thép và đai kín. |
| `RC` | `AT_Ve_Mat_Cat_Chu_Nhat` | Chọn góc trái dưới để vẽ tiết diện và ghi kích thước rộng, cao. |
| `DD` | `AT_Ve_Duong_Doc` | Chọn điểm đầu, nhập chiều dài chiếu ngang và độ dốc theo hướng đi. |
| `CD` | `AT_Ghi_Cao_Do` | Chọn mốc rồi chọn các điểm ghi cao độ theo chênh lệch Y trên bản vẽ. |
| `TL` | `AT_Ve_Ky_Hieu_Taluy` | Chọn đường đỉnh mái và một điểm phía chân để rải vạch dài, ngắn. |
| `NG` | `AT_Ve_Ngat_Doan` | Chọn hai đầu đường ngắt để tạo nét gãy giữa đoạn, giữ nguyên cấu kiện. |
| `ML` | `AT_Ghi_Chu_Vat_Lieu` | Chọn mẫu, chỉnh nội dung và chọn đầu mũi tên cùng vị trí ghi chú. |
| `CT` | `AT_Phong_To_Chi_Tiet` | Sao chép chi tiết từ điểm gốc đến vị trí mới, hiệu chỉnh chữ và Dim. |

## Đơn vị và phạm vi

- Hình học theo mặt phẳng XY của WCS, các đường đo cùng cao độ Z. `CD` tính cao độ biểu diễn từ **Y**, không truy vấn Z hoặc Surface. Hệ số ΔY mặc định là 1; nếu trắc dọc phóng đứng 10 lần thì dùng 0,1.
- Tỷ lệ `1:N` cho hệ số trình bày `N/1000`. Ưu tiên layer T27 nếu có, nếu thiếu dùng layer hiện hành. Kiểm tra layer và kiểu hiển thị trước khi chạy. Không tự chuẩn hóa hoặc thay đổi tỷ lệ toàn DWG.
- `RC`, `VC`: nhập kích thước thực bằng **mm**, đổi sang m khi vẽ. Vẽ `RC` trước rồi bắt lại cùng góc trái dưới với `VC`. Đai biểu diễn bằng đường tim khép kín, lớp bảo vệ tính tới mép ngoài đai. Đây là sơ đồ, không tính khả năng chịu lực, neo, móc hay kiểm tra tiêu chuẩn bố trí thép. `HT` mặc định dùng BTCT: chọn đúng hai biên kín gồm bao ngoài và đai để chừa trống lõi. Chế độ bê tông không thép, đất, đá chỉ dùng cho các biên độc lập không có lỗ.
- `OO`: các bước dương, ngăn bằng dấu chấm phẩy. Ví dụ `0,2;0,3;0,5` tạo các đường cách gốc 0,2 m, 0,5 m và 1 m. `XX` nội suy ở cùng phần trăm chiều dài dọc mỗi biên, không phải đường phân giác chính xác cho hai đường cong bất kỳ. `TL` dùng điểm chọn để xác định phía, không cắt theo đường chân mái.
- `CT` tạo bản sao cùng mặt phẳng XY với điểm gốc, không thay hình gốc. Đặt tỷ lệ nguồn và tỷ lệ trình bày đích bằng nhau nếu muốn giữ chiều cao chữ và mật độ hatch. Khi khác tỷ lệ, các thông số này nhân N đích / N nguồn. Chọn các đối tượng CAD 2D thường (không Annotative), không chọn Block/Xref, đối tượng Civil, Dim góc hay Dim tọa độ. Hệ số đo Dim của bản phóng bằng hệ số nguồn chia hệ số phóng. Kiểm tra riêng chữ ghi đè, trường dữ liệu và liên kết trước khi in.

## Bài thử trên bản sao

- `DD`: nhập 10 m, −2%, sang phải. Từ (0,0) kiểm tra điểm cuối (10,−0,2); `CD` tại điểm cuối với mốc +5,000 cho +4,800.
- `RC`: nhập 300 × 500, kiểm tra kích thước mô hình 0,30 × 0,50. `VC`: cùng tiết diện, bảo vệ 25, đai 8, thép 16, ba thanh mỗi hàng; tâm thanh góc cách mép 41 mm. Thử `D2` trên một biên riêng có cung và `D3` qua ba đường để kiểm tra hai khoảng.
- `CT`: phóng hai lần đoạn có Dim thật 5 m. Hình mới dài 10 m, số đo vẫn là 5 m. Kiểm tra bằng Properties, lưu và mở lại bản sao để kiểm tra liên kết. Thử Hủy, Undo, layer khóa, đổi DWG rồi mở lại lệnh.
