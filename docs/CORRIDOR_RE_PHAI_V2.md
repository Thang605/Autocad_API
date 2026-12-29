# Tạo Corridor đường đô thị rẽ phải V2

Lệnh `CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai_V2` nằm trong nhóm **Civil → 3. Hành lang (Corridor)**, độc lập với lệnh cũ. Tính năng cần kiểm chứng trên bản sao DWG trước khi áp dụng vào hồ sơ.

## Dữ liệu và thao tác

1. Dùng bản vẽ theo mét (`INSUNITS=6`), có Corridor đích, Assembly rẽ phải đúng phía và đủ PKT, hai tuyến Centerline có giao điểm thực và đường đỏ thiết kế FG phủ từ tiếp điểm tới giao tim. Không dùng Profile địa hình EG thay đường đỏ.
2. Chọn Corridor, Assembly và Surface nếu có target mặt đất. Kiểm tra giới hạn tìm tim (20 m), bề rộng hè tối đa (10 m) và dốc ngang có dấu từ tim ra bó vỉa (−2% là hạ 2 cm mỗi mét). Đây là giá trị khởi đầu, không phải chỉ tiêu thiết kế. Mỗi lượt dùng chung Assembly và dốc cho các góc được tích.
3. Chọn một nhóm bó vỉa gồm ARC hoặc LWPOLYLINE có các đoạn cung tròn nằm ngang nhỏ hơn 180°. Có thể chọn nhiều góc ở nhiều nút. Chọn riêng nhóm LWPOLYLINE mép ngoài hè. V2 tìm hai tim theo tiếp tuyến và hướng rẽ, rồi ghép từng cung với một ranh ngoài phù hợp trong nhóm. Nếu một tim có nhiều đường đỏ, tích đường đỏ ưu tiên. Có nhiều ranh phù hợp thì thu hẹp nhóm đã chọn.
4. Đối chiếu tên tham số thực tế của Assembly. Mỗi tên phải ứng với một target đúng kiểu. `MepDuong` (Offset) nhận hai tim, `CaoDoMepDuong` (Elevation) nhận đường 3D liên tục qua giao tim, `OffsetMepLe` (Offset) nhận ranh hè. Chỉ để trống tên cuối nếu không dùng target hè. Các target Surface dùng cùng một bề mặt. Kiểm tra riêng các tham số khác của PKT.
5. Bấm **Xem trước**, kiểm tra từng dòng (hai tim, đường đỏ, bán kính, lý trình trên hai tim, cao độ nút và mã ranh), tích những góc hợp lệ rồi bấm **Thực hiện**. Xem kết quả từng góc trên dòng lệnh. Bản xem trước chưa dựng Corridor; lỗi API, PKT hoặc target có thể chỉ phát hiện khi thực hiện.

## Tạo mới và cập nhật

- Mỗi cung được xử lý độc lập. V2 kiểm tra cung Connected Alignment với hai tiếp điểm, tâm và bán kính trong 1 cm. Region đi từ đầu tới cuối cung, không gồm đoạn nối thẳng. Profile rẽ nối tuyến tính hai cao độ bó vỉa tính từ đường đỏ và dốc ngang. Không tự cắt hay kéo dài Region đường thẳng.
- Hai cao độ đường đỏ tại giao tim phải khớp trong 1 mm. V2 lấy mẫu đường dẫn cao độ dọc hai tim với bước tối đa 0,25 m, dùng một đỉnh chung tại nút và lưu trên lớp `CTC-RP-V2-CAODO`. Mặt cắt bổ sung tại giao tim phải có điểm thực sinh khớp XY và Z trong 1 mm. Góc không đạt sẽ bị hủy riêng, không hủy các góc đã ghi thành công.
- Khi đường đỏ thay đổi, bật **Cho phép cập nhật góc rẽ đã có**, chọn lại chính đối tượng bó vỉa và xem trước. V2 không chạy nền. Lệnh chỉ cập nhật cao độ và target của góc còn đúng dấu sở hữu, hai tim cha, hình học, cấu trúc Profile/Region và Assembly. Không dùng để sửa góc tạo bằng lệnh cũ hoặc thay hình học. Không tự đổi bản vẽ gốc hay lưu DWG.

## Kiểm tra trên bản sao DWG sau khi nạp bản thử

- Chọn một góc, đối chiếu hướng chạy, tiếp điểm, mặt cắt ở hai đầu và qua giao tim, độ dốc và cao độ; kiểm tra mép hè và mặt Top nếu có. Rà cả các Region đường thẳng để phát hiện hở hoặc chồng tại ranh.
- Thử Hủy trước khi ghi. Thử một góc đúng và một góc sai tên target; kiểm tra không còn đối tượng dở dang ở góc lỗi. Chạy lại cùng nhóm khi tắt và bật cập nhật, số Baseline không tăng. Kiểm tra lại sau lưu và mở lại bản sao.
- Kiểm tra độc lập phần tính toán bằng `dotnet run --project tests/CorridorTurnChecks`. Bộ này không thay thế thử nghiệm trên Civil 3D.
