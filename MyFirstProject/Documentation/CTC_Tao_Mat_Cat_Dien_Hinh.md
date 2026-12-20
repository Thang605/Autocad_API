# CTC_Tao_Mat_Cat_Dien_Hinh — Tạo mặt cắt điển hình

Tạo một Assembly đường hai mái trong bản vẽ hiện hành. Mỗi bên có mặt đường, lề đất và taluy, dùng ba dự án SAC nhúng. Không tạo Corridor, không gán mặt địa hình tự nhiên và không thay đổi cài đặt bảo mật hay đơn vị.

## Thao tác

1. Dùng bản sao DWG. Cả `INSUNITS` và Civil **Drawing Units** phải là mét. Nhập tên mới, chọn điểm đặt tim, **Assembly Style** và **Code Set Style** có trong bản vẽ.
2. Chọn ba PKT theo đúng vai trò trong bảng dưới. Xác nhận nguồn tin cậy cho riêng lần chạy này. Chỉ xác nhận khi biết rõ nguồn tệp. Chọn lại tệp sẽ bỏ xác nhận.
3. Nhập riêng bên trái và phải: bề rộng mặt và lề (m), dốc mặt và lề (%) từ tim ra ngoài, âm là hạ xuống. Dốc taluy đắp/đào dùng tỷ số đứng/ngang dương, chẳng hạn `2/3` hoặc `1`. Nhập 1–5 chiều dày từ trên xuống (m), phân cách bằng `;`. Nhận dấu phẩy hoặc dấu chấm thập phân.
4. **Xem trước và tạo…** hiển thị bề rộng nền, tọa độ móc dự kiến so với tim, dốc, lớp và mã nhận diện gói. Chọn **Không** để sửa; **Hủy** hoặc Esc thoát không ghi. Thông số và kích thước cửa sổ được nhớ trong phiên, quyền nạp thì không.
5. Khi xác nhận, lệnh kiểm lại ba tệp, giữ khóa đọc trong suốt quá trình nạp và kiểm lại hình học trước khi lưu giao dịch. Nếu thiếu tệp, sai phiên bản, trùng tên, sai style, lỗi nạp hoặc chưa kiểm được liên kết và vùng kín, hãy xử lý nguyên nhân rồi chạy lại. Không đổi tên tệp hay hạ bảo mật để thay thế gói khác.

## Bộ gói đối chiếu

Đường dẫn tham khảo tương đối từ thư viện `0. BIM` do người dùng chọn. Lệnh không dò tìm theo ổ đĩa hoặc tự lấy gói gần tên.

| Vai trò | Gói tham khảo | SHA-256 |
|---|---|---|
| Mặt đường | `1.MatDuong/MAT DUONG 6 LOP/1.MatDuong_V15.pkt` | `9f87d1d06f3b17e4332659c24edfbd242e7dec5d361ada23dedcae6d013b4c65` |
| Lề đất | `9.LE ĐAT/LE DAT KHONG TARGET/LeDat_KhongTarget_V2 - CT KH-BMT.pkt` | `2ad6c2403775dda8cf6988dc90372f6005649f5614c6720c90c9d22f1eea42c9` |
| Taluy | `5.Taluy/Taluy_V13-2024.pkt` | `fdacab15b11286f924edc8dfe5bad8c269ae2de91ab343436a52e736736d8422` |

Mặt đường dùng `B_MD`, `DocMatDuong`, `N1` và `H1`…`H5`; không có vỉa hè hoặc mở rộng lớp. Lề dùng `B_Le`, `I_Le`; taluy dùng `DocTaluyDap`, `DocTaluyDao`. Điểm gắn là P1 `P_MD` của mặt đường rồi P1 ngoài `P_Ranh` của lề, kiểm cả chỉ số, mã và tọa độ vì gốc lề cũng mang mã `P_Ranh`.

## Đối chiếu trên bản sao

**Điền mẫu thử 9 m** không phải cấu hình mặc định hay kết cấu được duyệt. Mỗi phía: mặt 3,50 m dốc −2 %, lề 1 m dốc −5 %, đắp 2/3, đào 1, ba lớp `0,05; 0,07; 0,18`. Kỳ vọng 2 nhóm, 6 cấu kiện nhúng, 6 vùng kín; mép mặt (±3,50; −0,07) m, mép lề (±4,50; −0,12) m. Đổi riêng mặt phải thành 4,25 m: hai mép phải phải chuyển đến (4,25; −0,085) và (5,25; −0,135) m, bên trái không đổi.

Lưu và mở lại bản sao, dùng `CTC_Kiem_Tra_Assembly` để đối chiếu. Chưa có địa hình thì chỉ kiểm được hình đắp hiển thị, không suy ra chân taluy thực, phạm vi chiếm đất hay điều kiện thi công.
