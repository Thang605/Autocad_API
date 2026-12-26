---
name: civil3d-corridor-nut-giao
description: Dùng khi anh Thắng yêu cầu dựng, sửa hoặc kiểm tra Corridor tổng hay nút giao Civil 3D, gồm Connected Alignment, Region rẽ, khớp grip, section qua giao tim, target cao độ, mép hè, mặt cắt đào–đắp, lề, taluy hoặc mở rộng tầm nhìn.
---

# Corridor nút giao Civil 3D

## Đọc bản vẽ

Làm trên bản sao của DWG người dùng chỉ định hoặc bản bàn giao mới nhất khi làm tiếp. Xác định đúng bản đang mở. Dùng MCP Civil 3D để kiểm tra khi có kết nối; có thể dùng Civil 3D .NET để đọc, chỉnh và xác minh khi MCP thiếu thao tác. Kiểm tra các Xref đã resolve đúng tệp. Đọc tim, chiều tăng lý trình, trắc dọc, ranh thiết kế, bó vỉa và một nút đã làm đúng. Ghi nhận assembly, phía lắp, phạm vi region, tần suất section và target của nút mẫu. Kiểm tra các PKT được tham chiếu trước khi rebuild để tránh mất hình học đã lưu.

## Corridor tổng và mặt cắt nút giao

Khi được giao Corridor tổng, tổ chức các tuyến chính, nhánh và cung rẽ trong **một Corridor** như cách làm ở Diên Lạc, trừ khi anh Thắng yêu cầu tách. Đọc [Quy trình kiểm tra Corridor tổng](./references/corridor-tong.md) trước khi chia Region, sửa Assembly hoặc xử lý tầm nhìn.

## Dựng hình học

- Mỗi tuyến vào nút cần alignment và profile. Lấy cao độ, dốc theo hồ sơ hoặc chỉ định của anh Thắng. Khi thiếu cao độ và mặt EG ngoài phạm vi khảo sát, xác định dữ kiện còn thiếu trước khi chốt trắc dọc.
- Dựng Connected Alignment theo từng hướng rẽ. Ưu tiên cung bó vỉa trên bình đồ; khi bình đồ thiếu cung, đối chiếu nút mẫu. R = 10 m là giá trị thường gặp ở dự án Diên Lạc. Kiểm tra cung nằm đúng góc nút, đúng phía và đúng offset so với hai tim. Tạo trắc dọc, baseline và region theo assembly rẽ của mô hình.
- Trên mỗi đường vào nút, chiếu các tiếp điểm lên **cùng tim đường**. Chọn mặt cắt qua điểm **xa giao tim nhất** làm giới hạn chung; xác định theo chiều ra khỏi nút vì lý trình có thể tăng hoặc giảm. Kéo region rẽ ngắn hơn theo đoạn tiếp tuyến của connection tới mặt cắt chung, kéo dài profile tương ứng. Region thẳng bắt đầu ngay tại đó. Kiểm tra cả phía đường nhánh lẫn phía đường chính, xử lý region nửa mặt cắt cũ nếu nó chồng lên phần vừa kéo. Hai grip biên phải gặp đúng hai mép tương ứng trên cùng mặt cắt.
- Trên **mỗi cung rẽ**, chiếu tọa độ giao hai tim lên alignment của cung bằng StationOffset. Thêm station cục bộ bằng BaselineRegion.AddStation tại lý trình tìm được nếu chưa có. Sau rebuild, kiểm tra điểm thực tế của mặt đường trên section đó có đi qua giao tim đúng XY và Z. Tăng đều tần suất section chưa bảo đảm có điểm đúng tại giao tim.

## Target và mặt corridor

- Đọc tên tham số thật của PKT. Phân biệt target bề rộng, cao độ phần xe chạy và mép ngoài hè. Đo cả hai phía theo phương mặt cắt, gồm mặt cắt đầu, cuối và vị trí ranh đổi hướng. Nếu chỉ hè vượt ranh, chỉnh target mép hè từng bên. Có thể lấy đoạn tương ứng của polyline ranh làm đường target riêng. So sánh các điểm ngoài cùng của AppliedAssembly sau rebuild với ranh bình đồ.
- Khi đường đồng mức gãy ở chỗ đổi tim, đo Z của điểm mặt đường ngay tại XY nó gặp tim và so với profile của **chính tim đó**. Gán cả hai profile làm target có thể khiến PKT lấy cao độ trên tim còn lại dù target bề rộng đã đúng.
- Cách đã kiểm chứng ở Diên Lạc: với mỗi góc rẽ, dựng một polyline 3D liên tục dọc hai đoạn tim liên quan qua giao điểm. Lấy Z từng đoạn từ profile tương ứng, kiểm tra hai cao độ tại giao tim. Gán polyline cho CaoDoMepDuong, giữ target hình học MepDuong theo hai alignment và OffsetMepLe theo ranh thích hợp. Khi profile nguồn thay đổi, cập nhật lại polyline 3D. Kiểm tra độ dốc ngang, cao độ đầu cuối bó vỉa và mặt Top giữa các section.

## Nghiệm thu và bàn giao

Rebuild, lưu, mở lại DWG. Kiểm tra trạng thái corridor, các cấu kiện thực sinh, grip, section qua giao tim, sai lệch mép so với ranh và Z của mặt Top so với profile. Ghi rõ vị trí, đơn vị và sai số thực đo. Diên Lạc đã kiểm tra tim cách 0,25 m và đối chiếu trong 1 mm; áp dụng dung sai theo yêu cầu từng hồ sơ. Khi bàn giao qua Zalo, đóng DWG chính và các Xref cần thiết trong một ZIP, đặt cùng thư mục với đường dẫn tương đối. Giải nén sang vị trí khác, mở DWG và kiểm tra từng Xref resolve từ thư mục mới.

Ví dụ Diên Lạc có bốn region rẽ tại hai nút N4-2, N5-2 với DN2. Dốc dọc hai nhánh 0% do anh Thắng chỉ định. Mép ngoài đoạn thẳng cách tim 4,00 m mỗi bên ở N4-2 và 6,50 m ở N5-2. Xác định lại các trị số này từ hồ sơ khi làm tuyến khác.
## Mã C# tham khảo cho AI

[Mở dự án Civil 3D 2027](scripts/DienLac/DienLac.csproj). Đây là mã của các lần chỉnh sửa nối tiếp trên hồ sơ Diên Lạc. Chọn lệnh theo trạng thái DWG. Các lệnh tạo mới baseline, region, layer và target cần chạy trên bản sao đúng giai đoạn; chạy lại trên bản đã có các đối tượng đó có thể gây trùng tên.

| Tình huống | Tệp cần đọc | Điều cần đối chiếu |
|---|---|---|
| Đã có tim, cần tạo đường đỏ và thân nhánh | FlatRoads.cs | Cao độ đầu nhánh, độ dốc đã duyệt, ranh giới, assembly. |
| Dựng hai nhánh N4-2, N5-2 và bốn cung rẽ | FourTurns.cs, TurnTargets.cs | Thứ tự hai tim cha, góc phần tư, bán kính, target của từng cấu kiện. |
| Khớp grip ở cả hai đầu region và bàn giao Xref | Portable.cs, GripFix.cs | Hai bước kế tiếp thay thế các region nửa mặt cắt của lần dựng đầu. |
| Sửa mặt Top, section qua giao tim và mép hè | MatchElevation.cs, ThroughNode.cs, StraightEdge.cs | So sánh XYZ điểm thực sinh với đường đỏ và ranh bình đồ. |
| Bổ sung D6 và Tỉnh lộ 2 theo profile mới | NodePlan.cs, NewJunctions.cs, JunctionVerge.cs, ExactKN.cs | Đọc cung bó vỉa trước khi dựng. Kiểm tra giao tim hình học: điểm đầu alignment KN lệch giao điểm thực. |
| Kiểm tra sau khi mở lại | RefreshRoads.cs, VerifyCompletion.cs, JoinsReport.cs, SampleSurface.cs | REFRESHROADS làm thay đổi mô hình. ROADREPORT, CHECKNEWJOINS và CHECKTOP phục vụ đo kiểm. Đọc sai số từng dòng trong log. |

### Áp dụng cho bản vẽ khác

Thay tên đối tượng, handle CAD, profile, bề rộng, bán kính, giới hạn lý trình, tên target PKT, số lượng region dự kiến và ngưỡng kiểm tra theo bản vẽ. Giữ nguyên bản nguồn để so sánh. Chỉ nội suy đoạn ngắn khi đã có hai cao độ khống chế phù hợp. Các mã kiểm tra N4-2 và N5-2 dùng các giá trị riêng của Diên Lạc.

Trên Windows có .NET 10 SDK và Civil 3D 2027, chạy `dotnet build DienLac.csproj` từ thư mục dự án. Có thể truyền `-p:Civil3DRoot="đường dẫn cài AutoCAD 2027"`. Dùng NETLOAD để nạp DLL trong Civil 3D có đủ PKT, rồi chạy lệnh ghi trong thuộc tính CommandMethod của tệp đã chọn. Các lệnh đọc bản vẽ đang hoạt động. Nhiều lệnh ghi log ngay cạnh DLL và bắt ngoại lệ, nên cần đọc log trước khi lưu bản DWG hoặc tiếp tục lệnh sau.
