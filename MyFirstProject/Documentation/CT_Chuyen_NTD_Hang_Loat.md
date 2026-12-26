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

## Định vị bằng tệp DWG tim riêng

Chọn hàng NTD → **DWG tim…** → nhập **Handle** lấy bằng `LIST` trong Model. Để trống Handle chỉ khi Model có đúng một ứng viên. DWG tim và DWG mẫu là hai tệp khác nhau, đã lưu và đóng. Có thể dùng lại cùng bình đồ với các handle khác nhau. Thay nguồn cần chọn lại đối tượng. Muốn nhập tay thì xóa ô DWG tim. Khi đã có DWG, các ô Đông, Bắc, Phương vị và Cục bộ bị khóa. Kiểm tra chiều từ K0 đến KC trước khi chạy; không tự đảo hướng.

- **Không tích Toàn tim CAD**: dùng X, Y và phương của đoạn thẳng đầu. Chiều dài đoạn chỉ hướng không thay chiều dài tuyến. Các góc sau theo NTD (π − góc POLE), mặt cắt tại đỉnh gãy theo phân giác. Cần DWG hệ mét.
- **Tích Toàn tim CAD**: giữ hình học gốc. Nhận LINE, LWPOLYLINE mở các cạnh thẳng, 3D Polyline mở đơn giản (chỉ XY), hoặc Alignment cục bộ không có phương trình cọc theo giới hạn của bộ đọc tim. Không lấy Z từ CAD. Với tim gãy cần đúng thứ tự đỉnh NTD, chênh chiều dài dưới 1 mm, lệch lý trình từng đỉnh tối đa 1 mm và XY tối đa 2 mm khi dựng kiểm tra từ phương đầu. Với tim cong, tính lý trình theo chiều dài cung, không lấy dây cung thay tim. Không có mốc độc lập thì việc khớp chiều dài không xác nhận được vị trí thực địa.
- **Kiểm mét**: ngoại lệ chỉ cho toàn tim gãy có từ ba đỉnh, khi INSUNITS=0 hoặc 1 nhưng số đo thực theo mét. Chỉ bật sau khi kiểm tra mốc và lưới. Vẫn phải đạt đối chiếu tất cả đỉnh trên. Không nhân hoặc chia hệ số, không sửa DWG nguồn, không tự gán hệ tọa độ.
- **Tách bậc** là lựa chọn riêng. Nhật ký hiển thị tọa độ đầu, phương vị và thay đổi tại các bậc. Bản này không tạo đường đỏ hoặc Corridor.

Ví dụ kiểm thử TCQL1 (đúng phiên bản `Tuyen_1` tháng 12/2026): LWPOLYLINE lớp `DO`, Handle `12024`, chọn **Toàn tim CAD**, **Kiểm mét** và **Tách bậc**. Không dùng lại handle này cho bản vẽ khác.

### Chạy lô không mở giao diện

Sau khi build trong thư mục gốc, chạy `dotnet run --project tests/NtdChecks -- --cad-ntd <DLL> <danh-sach.json>`. Dùng đúng DLL dự án đã biên dịch và tin cậy. JSON UTF-8 phiên bản 1, đường dẫn tuyệt đối, tên trường phân biệt hoa thường. Đổi `Output` thành tên **chưa tồn tại** trước khi chạy lại. Không thay đổi hoặc chọn tệp khi đang chạy. Ví dụ cấu trúc:

```json
{
  "Version": 1,
  "Routes": [
    {
      "Route": "T1", "Input": "D:/KS/T1.ntd", "CadSource": "D:/KS/Tim.dwg",
      "CadHandle": "1F0", "FullAxis": false, "VerifyMetres": false,
      "SplitSteps": false, "Template": "D:/KS/C3D-GT-2024 - Toi uu.dwg",
      "Output": "D:/KS/T1_KS_moi.dwg"
    }
  ]
}
```

Bộ chạy gọi chính dịch vụ của form qua .NET, trả mã khác 0 nếu có hàng lỗi. Cần Civil 3D 2027, Core Console và .NET 10. Không dùng COM hay cầu nối MCP. Khi kiểm thử phải phân biệt DWG đã qua kiểm tra dữ liệu và bản in được duyệt.

## Đọc kết quả và chạy lại

Core Console dựng trên bản sao và mở lại để đối chiếu trước khi giao từng DWG. Đọc nhật ký theo **hàng, mã tuyến và đích**: lý trình cuối, số đỉnh, PVI, mặt cắt, điểm TIN và cảnh báo. **Đã giao** chỉ có nghĩa đã tạo tệp. Mở từng DWG, so với mốc khống chế, chiều tuyến, biên TIN, các cọc đầu/cuối, nhãn và bảng trắc. Địa hình giữa các mặt cắt là nội suy; Profile Layout tự nhiên không tự cập nhật khi sửa TIN.

Nếu biểu mẫu báo DWG đang mở, đóng tệp liên quan trước khi chạy. Khi xử lý từng hàng, **Lỗi** không làm mất kết quả hàng khác. **Hủy chuyển** hoặc Esc dừng phần còn lại; các tệp đã giao vẫn còn. Sao chép nhật ký, bỏ các hàng đã giao, chỉ sửa và chạy lại hàng lỗi hoặc đã hủy. Không ghi đè DWG cũ.

**Ví dụ – đường vào trạm bơm:** đặt mã `KS_Truc` và `KS_Nhanh` cho hai NTD. Giả sử trục bắt đầu tại (512000; 1180000) m, hướng Đông; nhánh bắt đầu tại (512240; 1180000) m, hướng Bắc. Nhập phương vị lần lượt 90° và 0°. Với trục, tìm Alignment `KS_Truc`, Surface và Profile cùng tên `TN-KS_Truc` nhưng khác loại, nhóm cọc `NTD-KS_Truc`. Đối chiếu vị trí đấu nối trước khi tổng hợp. Thay các số minh họa bằng tọa độ khảo sát của công trình.

[Trở về quy trình 8 lệnh](Quy_trinh_8_lenh_duong.md)
