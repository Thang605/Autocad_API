# Quy tắc chọn lệnh và đối chiếu mẫu TNCT

## Mẫu chỉ định TĐC Hạt nhân 2

`W:\1.KS-TK\14. Ninh Thuan\1.TDC HAT NHAN 2\3.HS_TKBVTC\T3.HS_TKBVTC\03-USER\T06-TDC HatNhan-thang-TKTC\4.TNCT.dwg`

Dữ liệu kiểm tra cục bộ nếu còn: `output/TNCT_ThamChieu_20261221/` tại gốc dự án. Đối chiếu SHA-256 `AB60FC2F367D1F9CC2ED664569BCE8DFE1AFA0487F6001A00E4D6C0FF49E9A90`. Khi bản mẫu thay đổi, đọc lại; CSV cũ không thay được mẫu DWG. Không dùng số liệu mẫu làm thiết kế mới.

- 29 nhóm, 558 Sample Line (`Road Sample Line`), 419 Section View (`TCVN Road Section 1-1000`); 418 khung nhóm dùng `A3 SECTION FIT ALL`, 1 khung rời. 110 `AECC_SHEET` trong Model, không phải 110 layout. 435 bảng QTO, không tính bảng tổng hợp. Xác nhận từng cọc, không suy số khung từ số bảng.
- Khung thử A3 ngang 420 × 297 mm, Model mét, cửa sổ 84 × 59,4 m, 5 mm/m (1:200). Bước 421 m chỉ đo một dãy. Đo lại bước và gốc từng dãy, đối chiếu `A3-TN-1-200` trong DWT, viewport, Xref khung tên, CTB và máy in. Tên style 1-1000 không xác định tỷ lệ in.
- Bốn hàng theo PDF từ trên: CĐTK, KC-TK lấy Top; CĐTN, KC-TN lấy TN. Kiểm tra Properties → Bands: đúng Section 1/2 tại cọc, Show Labels, lọc điểm và nhãn hiển thị. Không suy tên Band Set từ mã. Nhãn điểm gãy lệnh gọi `Duong giong` và `Duong giong (EG)`.
- Các style Section chính `1.TN Ground`, `2.Top Ground`, `3.Datum Ground`; biến thể `0.TN`, `2.Top Design`, `VHC`, `DC`, `DAT-C4`, `DA-C3`. Đọc lại từng tuyến. Đối chiếu đúng nguồn qua liên kết, không qua chuỗi tên: `EG` và `0.EG` cùng xuất hiện, N14 có `Corridor_D14-hc`, D6 có `Fix-EG-D6DC-DaC3` (không phải TN).

## Bảy tổ hợp trong bảng QTO mẫu

| Nhóm hoặc trường hợp | Thứ tự mục | Số bảng |
|---|---|---:|
| Thông thường có bóc hữu cơ | Bóc nền hữu cơ / Đào đất / Đắp đất | 330 |
| D6 | Đào đất C4 / Đào đá C3 / Đắp đất | 14 |
| D7 | Đào đất C4 / Đào đá C3 / Đắp nền | 26 |
| 702 chính | Đào đất / Đắp đất / Bù vênh CPDD | 23 |
| 702 riêng | Đào đường cũ | 23 |
| ranh dinh D7 | Đào đất / Đắp đất | 16 |
| Tuyến ranh, nhóm D8 (2) | Đào rãnh | 3 |

702 có 39 cọc, 46 bảng = 23 + 23, khác nhóm `702 (1)` có 1 cọc. Không tự ghép hai bảng nếu chưa biết liên kết khung. D7 (2) trống; D7 có 32 cọc, hai G52 hiển thị 181,540 m; N5 có BS5 và 9 cùng 251,335 m. Đối chiếu handle, tọa độ và lý trình đầy đủ trước mọi xử lý. D10 có 7 cọc nhưng tờ thử chỉ thấy 1–4 (2×2); G12, G13, G14 chưa xác nhận in. N14 in cả G63, G62, CONG, G61. Tờ 702 thử có cọc 3, 4, 5 theo cột. Ví dụ kiểm nhãn D10 cọc 2: 34,747 m → Km 0+034.75, MSS 4,20; chữ in hữu cơ 3,90, đào 5,69, đắp 1,53 m². Không phải số tính lại.

## Chọn lệnh theo điều kiện, không chạy nguyên chuỗi

| Khi cần | Cách làm và điều kiện dừng |
|---|---|
| Thiếu mặt Corridor | `CTC_Tao_Corridor_Surface` sau duyệt Link Code, region, boundary và quyền rebuild. Không tự sửa mô hình tham chiếu. |
| Thiếu cọc | `CTS_Phat_Sinh_Coc_Theo_Bang` với AutoCAD Table hoặc `CTS_Phat_Sinh_Coc` theo khoảng duyệt. `CTS_Thay_Doi_Be_Rong_Sample_Line` đổi phạm vi khảo sát, không dùng để fit khung. |
| Duy nhất một nhóm mới, đủ nguồn duy nhất, cần toàn tuyến và không có khung cũ | `CTS_Ve_Trac_Ngang_Thiet_Ke` dùng đầu–cuối tuyến, nhóm [0], có thể đặt IsSampled=false với nguồn không chọn. Kiểm tra mọi thông số nhớ từ lần trước, mẫu, điểm đặt; tắt tạo Material List và Volume Table trong form. Nếu chỉ được duyệt một tờ, không dùng lệnh toàn tuyến. |
| Nhiều nhóm, chỉ in một phần, đã có khung hoặc dễ nhầm nguồn | Civil 3D Create Multiple Section Views đúng nhóm/phạm vi hoặc tạo riêng cọc đã duyệt. `CTS_Bo_Sung_Cat_Ngang` sinh khung rời; kiểm tra và Move to Section View Group khi cần. Giữ khung và chữ sửa tay. |
| Phạm vi và nhãn | `CTS_Fit_Khung_In` làm tròn biên, kiểm tra chân taluy và ranh. `CTS_Thay_Doi_MSS` chỉnh khung cụ thể; `CTS_Hieu_Chinh_Text_Chong` chỉnh nhãn band. Rà nhãn đường gióng và điểm khống chế sau thao tác. |
| QTO | `CTS_Xem_Material_List` trước. `CTS_Them_Material_List` chỉ cho cặp đào/đắp hai mặt. Với hữu cơ, C4/C3, 702… dùng Civil 3D Compute Materials, kiểm tra điều kiện trên/dưới, hệ số, phạm vi và trùng lặp. Thêm Material Volume Table liên kết đúng danh sách trong nhóm khung, xác minh loại `AECC_SECTION_VIEW_QUANTITY_TAKEOFF_TABLE`. `CTS_Them_Bang_KL_Cat_Ngang` cho bảng tĩnh. Tùy chọn vật liệu lệnh vẽ chỉ in hướng dẫn, bảng nhanh lấy 50 khoảng, không dùng nghiệm thu. |
| Xếp tờ và ghi bổ sung | Giữ Production nếu đã có sheet. `CTS_Sap_Xep_Layout` chỉ cho lưới Model riêng: di chuyển khung, xóa polyline Defpoints được chọn, không tạo layout giấy. `CTS_Tong_Chieu_Dai_Cat_Ngang` cộng chiều dài Link 3D, không phải bề rộng chiếu bằng; kiểm đúng Corridor và trạm. `CTS_Them_Vat_Lieu_Tren_Cat_Ngang` tạo chữ tạm 0.00, không phải số đo. |
| Đối chiếu và in | `CTS_Xuat_Khoi_Luong_Ra_Excel` so riêng MaterialSection với QTO + chữ vàng (ColorIndex=2, có thể lẫn khung bên). Không cộng hai phương pháp; tách m, m², m³; khi tổng hợp tuân thủ mẫu THKL của dự án. In thử `-PLOT`, sau duyệt dùng `AT_In_Model_Hang_Loat` từng dãy đồng nhất. |

Kiểm tra chữ hiển thị **và** liên kết nguồn sau mở lại. Với tên lệnh không khớp bản DLL đang dùng, báo chưa hỗ trợ; đối chiếu [lệnh vẽ](../../../../MyFirstProject/Civil%20Tool/23.CTSV_VeTracNgangThietKe.cs) và mã nguồn hiện hành, không tự nạp DLL.
