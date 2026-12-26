# Thư viện mẫu mặt cắt ngang đường điển hình

[Mở thư viện 0. BIM](./0.%20BIM/) · Civil 3D · Kiểm kê 20/12/2026 · **36 thư mục, 489 tệp PKT, 471 nội dung khác nhau**

Chọn hạng mục để xem các mẫu. Dùng **Ctrl+F** với mã nhóm, tên tệp hoặc tên công trình. Bấm tên thư mục để xem cả tài liệu đi kèm.

| Hạng mục | Nhóm cấu kiện | Ngoài bk | Trong bk | Tổng PKT |
|:---|:---|---:|---:|---:|
| [A. Mặt đường và lề](#a-mặt-đường-và-lề) | Mặt đường, phân cách, bó vỉa, hè, bó lề, lề đất | 62 | 0 | 62 |
| [B. Thoát nước và đường tràn](#b-thoát-nước-và-đường-tràn) | Rãnh, mương, kênh, cống, hộp bê tông, đường tràn | 50 | 13 | 63 |
| [C. Nền đường và taluy](#c-nền-đường-và-taluy) | Vét hữu cơ, địa chất, taluy, đắp phản áp | 182 | 21 | 203 |
| [D. Tường chắn và gia cố](#d-tường-chắn-và-gia-cố) | Tường, chân khay, mái, đá, Neoweb, cừ, đê, Busaco | 76 | 1 | 77 |
| [E. An toàn giao thông](#e-an-toàn-giao-thông) | Cọc tiêu, tường bảo vệ, gờ chắn, lan can | 8 | 0 | 8 |
| [F. Ranh giới và khối lượng](#f-ranh-giới-và-khối-lượng) | Lộ giới, phân lô, chiếm dụng, tính khối lượng | 20 | 0 | 20 |
| [G. Cấu kiện cơ bản và tổ hợp](#g-cấu-kiện-cơ-bản-và-tổ-hợp) | Hình học, mã T27, tổ hợp, Ngọc Hồi | 56 | 0 | 56 |
| **Tổng** | **7 hạng mục** | **454** | **35** | **489** |

## Chọn mẫu theo mặt cắt

- **Đường đô thị:** A01 mặt đường → A02 dải phân cách → A03 bó vỉa → A04 vỉa hè. Xem thêm B01 cho rãnh, E03 cho gờ lan can.
- **Đường đào, đắp:** A06 lề đất → C02 lớp địa chất → C03 taluy → B01 rãnh. Với mái cần gia cố, xem D01–D05.
- **Thoát nước:** ngoài nhóm B, xem G04 cho cống hộp Ngọc Hồi và D05 cho Neoweb kênh. Hộp chân khay ở B05, chân khay ở D02 và D09.

## Cách đọc nhãn

- **T01–T15**: cùng mã T là các tệp giống hệt nhau theo SHA-256 của toàn gói (33 đường dẫn). Không chọn bản chuẩn chỉ dựa vào tên hay số phiên bản.
- **N01–N06**: trùng tên nhưng có nội dung khác nhau (13 đường dẫn, không phân biệt chữ hoa và thường). So thư mục con và 12 ký tự đầu của SHA-256 sau mã N. Một tệp có thể mang cả hai nhãn.
- **BK**: tệp nằm trong nhánh sao lưu, xếp cuối từng nhóm. 34/35 tệp không có bản giống hệt ngoài nhánh sao lưu. Dấu — ở cột nhãn không có nghĩa là đã được duyệt.

## Lưu ý trước khi dùng

- **Sơ đồ chính trống:** kiểm tra lại `1.DiaChatTracNgang-HoDieuHo` (C02), `1.PhanLo_V1` (F02) và `ElevationToVertical_V1` (G01) trong Subassembly Composer trước khi chọn.
- **Rãnh đỉnh cao tốc (B01):** tài liệu nhúng của `RanhDinhCaoToc_V1` rỗng. [Tài liệu cùng thư mục](./0.%20BIM/4.RANH/RANH%20DINH%20CAO%20TOC%20NT-BMT/help.docx) không được xác nhận riêng cho V1. Không suy ra gói bị hỏng.
- **Rãnh V (B01):** trong nhánh `ranh U V Hthang/bk` có [ghi chú rỗng](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/tat%20ca%20bi%20loi%20ranh%20V.txt) với tên cảnh báo lỗi. Cần thử lại, không áp dụng kết luận cho toàn bộ nhóm rãnh.
- Đã kiểm tra cấu trúc gói, chưa chạy hình học trong SAC/Civil 3D. Đây là thư viện tham khảo, không phải danh mục cài sẵn của Autodesk. Mỗi PKT có thể chỉ là một cấu kiện. Làm trên bản sao và kiểm tra bề rộng, độ dốc, kết cấu, điểm nối, hướng và mục tiêu theo hồ sơ tuyến.

## A. Mặt đường và lề

### A01. Mặt đường

[1.MatDuong](./0.%20BIM/1.MatDuong/) · 20 PKT · [Hướng dẫn mặt đường 6 lớp](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/HELP.docx)

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [MatDuongMoHinh3D_nutDD.pkt](./0.%20BIM/1.MatDuong/1.Mo%20hinh%203D/MatDuongMoHinh3D_nutDD.pkt) | 1.Mo hinh 3D | — |
| [MatDuongMoHinh3D_QL26B.pkt](./0.%20BIM/1.MatDuong/1.Mo%20hinh%203D/MatDuongMoHinh3D_QL26B.pkt) | 1.Mo hinh 3D | — |
| [MatDuongCu_V1.pkt](./0.%20BIM/1.MatDuong/Duong%20cu/MatDuongCu_V1.pkt) | Duong cu | — |
| [1.MatDuong_V3.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V3.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V4.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V4.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V5.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V5.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V6.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V6.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V7.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V7.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V8.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V8.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V9.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V9.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V10.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V10.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V11.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V11.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V12.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V12.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V13.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V13.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V14 - PP.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V14%20-%20PP.pkt) | MAT DUONG 6 LOP | T05 |
| [1.MatDuong_V14.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V14.pkt) | MAT DUONG 6 LOP | T05 |
| [1.MatDuong_V15 - DuongCu.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V15%20-%20DuongCu.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_V15.pkt](./0.%20BIM/1.MatDuong/MAT%20DUONG%206%20LOP/1.MatDuong_V15.pkt) | MAT DUONG 6 LOP | — |
| [1.MatDuong_Cai_tao_V1.pkt](./0.%20BIM/1.MatDuong/Mat%20duong%20cai%20tao/1.MatDuong_Cai_tao_V1.pkt) | Mat duong cai tao | — |
| [1.MatDuong_Cai_tao_V2_TDC hat nhan.pkt](./0.%20BIM/1.MatDuong/Mat%20duong%20cai%20tao/1.MatDuong_Cai_tao_V2_TDC%20hat%20nhan.pkt) | Mat duong cai tao | — |

### A02. Dải phân cách giữa

[16. GiaiPhanCachGiua](./0.%20BIM/16.%20GiaiPhanCachGiua/) · 8 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DaiPCGiua 1-2 phai.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/DaiPCGiua%201-2%20phai.pkt) | — | — |
| [DaiPCGiua.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/DaiPCGiua.pkt) | — | — |
| [DaiPCGiuaV1 - hat nhan.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/DaiPCGiuaV1%20-%20hat%20nhan.pkt) | — | — |
| [DaiPCGiuaV1.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/DaiPCGiuaV1.pkt) | — | — |
| [GoPhanCach.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/GoPhanCach.pkt) | — | — |
| [GoPhanCach_GiaNghia.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/GoPhanCach_GiaNghia.pkt) | — | — |
| [GoPhanCach_nutDD.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/GoPhanCach_nutDD.pkt) | — | — |
| [GoPhanCach_Vanh dai 3.pkt](./0.%20BIM/16.%20GiaiPhanCachGiua/GoPhanCach_Vanh%20dai%203.pkt) | — | — |

### A03. Bó vỉa

[2.BOVIA](./0.%20BIM/2.BOVIA/) · 13 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [2. BOVIA_35x25_V1.pkt](./0.%20BIM/2.BOVIA/35X25/2.%20BOVIA_35x25_V1.pkt) | 35X25 | — |
| [2. BOVIA_RePhai_V6(35x25).pkt](./0.%20BIM/2.BOVIA/35X25/2.%20BOVIA_RePhai_V6%2835x25%29.pkt) | 35X25 | — |
| [2. BOVIA_35x35_V11.PKT](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_35x35_V11.PKT) | 35X35 | — |
| [2. BOVIA_35x35_V12 - DUONG VEN BIEN.PKT](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_35x35_V12%20-%20DUONG%20VEN%20BIEN.PKT) | 35X35 | — |
| [2. BOVIA_35x35_V12.PKT](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_35x35_V12.PKT) | 35X35 | — |
| [2. BOVIA_RePhai.PKT](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_RePhai.PKT) | 35X35 | — |
| [2. BOVIA_RePhai_V5.PKT](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_RePhai_V5.PKT) | 35X35 | — |
| [2. BOVIA_RePhai_V6.pkt](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_RePhai_V6.pkt) | 35X35 | — |
| [2. BOVIA_RePhai_V7.pkt](./0.%20BIM/2.BOVIA/35X35/2.%20BOVIA_RePhai_V7.pkt) | 35X35 | N01 · `D0A7D3268F65` |
| [Bo via 230x560.pkt](./0.%20BIM/2.BOVIA/Binh%20Dinh/Bo%20via%20230x560.pkt) | Binh Dinh | — |
| [2. BOVIA_35x35_V12-hat nhan 2.PKT](./0.%20BIM/2.BOVIA/Ninh%20Thuan/2.%20BOVIA_35x35_V12-hat%20nhan%202.PKT) | Ninh Thuan | — |
| [2. BOVIA_RePhai_V7.pkt](./0.%20BIM/2.BOVIA/Ninh%20Thuan/2.%20BOVIA_RePhai_V7.pkt) | Ninh Thuan | N01 · `91B0D23F44DC` |
| [2. BOVIA_RePhai_V7-hat nhan 2.pkt](./0.%20BIM/2.BOVIA/Ninh%20Thuan/2.%20BOVIA_RePhai_V7-hat%20nhan%202.pkt) | Ninh Thuan | — |

### A04. Vỉa hè

[3.ViaHe](./0.%20BIM/3.ViaHe/) · 5 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [3. ViaHe_V1.pkt](./0.%20BIM/3.ViaHe/3.%20ViaHe_V1.pkt) | — | — |
| [3. ViaHe_V2.pkt](./0.%20BIM/3.ViaHe/3.%20ViaHe_V2.pkt) | — | — |
| [3. ViaHe_V3 - Gia nghia.pkt](./0.%20BIM/3.ViaHe/3.%20ViaHe_V3%20-%20Gia%20nghia.pkt) | — | T08 |
| [3. ViaHe_V3.pkt](./0.%20BIM/3.ViaHe/3.%20ViaHe_V3.pkt) | — | T08 |
| [1.ViaHe_nut DD.pkt](./0.%20BIM/3.ViaHe/BinhDinh/1.ViaHe_nut%20DD.pkt) | BinhDinh | — |

### A05. Bó lề

[8.Bo le](./0.%20BIM/8.Bo%20le/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [Bo_Le_VanDinh.pkt](./0.%20BIM/8.Bo%20le/Bo_Le_VanDinh.pkt) | — | — |
| [Bo_Le_VD3.pkt](./0.%20BIM/8.Bo%20le/Bo_Le_VD3.pkt) | — | — |

### A06. Lề đất

[9.LE ĐAT](./0.%20BIM/9.LE%20%C4%90AT/) · 14 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [3. LeDat_V1.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V1.pkt) | LE DAT co TARGET | — |
| [3. LeDat_V2.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V2.pkt) | LE DAT co TARGET | — |
| [3. LeDat_V3.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V3.pkt) | LE DAT co TARGET | — |
| [3. LeDat_V4 - Van Dinh.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V4%20-%20Van%20Dinh.pkt) | LE DAT co TARGET | — |
| [3. LeDat_V4.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V4.pkt) | LE DAT co TARGET | T13 · N02 · `51FD3D7B2698` |
| [3. LeDat_V4_QL26B.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeDat_V4_QL26B.pkt) | LE DAT co TARGET | T14 |
| [3. LeGiaCo_V4_QL26B.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/3.%20LeGiaCo_V4_QL26B.pkt) | LE DAT co TARGET | — |
| [3. LeDat_V4.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/duong%20cong%20vu/3.%20LeDat_V4.pkt) | LE DAT co TARGET / duong cong vu | T13 · N02 · `51FD3D7B2698` |
| [3. LeDat_V5.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/duong%20cong%20vu/3.%20LeDat_V5.pkt) | LE DAT co TARGET / duong cong vu | — |
| [3. LeDat_V4.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20co%20TARGET/Hat%20nhan%202/3.%20LeDat_V4.pkt) | LE DAT co TARGET / Hat nhan 2 | T14 · N02 · `73982A8EFEE1` |
| [LeDat_KhongTarget_V1 - QL26b.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20KHONG%20TARGET/LeDat_KhongTarget_V1%20-%20QL26b.pkt) | LE DAT KHONG TARGET | T15 |
| [LeDat_KhongTarget_V1 - Van dinh.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20KHONG%20TARGET/LeDat_KhongTarget_V1%20-%20Van%20dinh.pkt) | LE DAT KHONG TARGET | T15 |
| [LeDat_KhongTarget_V1.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20KHONG%20TARGET/LeDat_KhongTarget_V1.pkt) | LE DAT KHONG TARGET | T15 |
| [LeDat_KhongTarget_V2 - CT KH-BMT.pkt](./0.%20BIM/9.LE%20%C4%90AT/LE%20DAT%20KHONG%20TARGET/LeDat_KhongTarget_V2%20-%20CT%20KH-BMT.pkt) | LE DAT KHONG TARGET | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## B. Thoát nước và đường tràn

### B01. Rãnh dọc, rãnh đỉnh và rãnh chân taluy

[4.RANH](./0.%20BIM/4.RANH/) · 47 PKT (gồm 9 BK)

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [RanhDocCHanTaluy_V1.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V1.pkt) | chan taluy | — |
| [RanhDocCHanTaluy_V2.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V2.pkt) | chan taluy | — |
| [RanhDocCHanTaluy_V3.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V3.pkt) | chan taluy | — |
| [RanhDocCHanTaluy_V4.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V4.pkt) | chan taluy | — |
| [RanhDocCHanTaluy_V5.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V5.pkt) | chan taluy | — |
| [RanhDocCHanTaluy_V6.pkt](./0.%20BIM/4.RANH/chan%20taluy/RanhDocCHanTaluy_V6.pkt) | chan taluy | — |
| [Ranh dat_V1.pkt](./0.%20BIM/4.RANH/Gia%20nghia/Ranh%20dat_V1.pkt) | Gia nghia | — |
| [RanhCaoToc_GiaiDoan_HT_V1.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V1.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V2.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V2.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V3.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V3.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V4.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V4.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V5.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V5.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V6.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V6.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V7.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V7.pkt) | ranh cao toc | — |
| [RanhCaoToc_GiaiDoan_HT_V8.pkt](./0.%20BIM/4.RANH/ranh%20cao%20toc/RanhCaoToc_GiaiDoan_HT_V8.pkt) | ranh cao toc | — |
| [RanhDinh_V1.pkt](./0.%20BIM/4.RANH/ranh%20dinh/RanhDinh_V1.pkt) | ranh dinh | — |
| [RanhDinh_V2.pkt](./0.%20BIM/4.RANH/ranh%20dinh/RanhDinh_V2.pkt) | ranh dinh | — |
| [RanhDinh_V3.pkt](./0.%20BIM/4.RANH/ranh%20dinh/RanhDinh_V3.pkt) | ranh dinh | — |
| [RanhDinh_V4.pkt](./0.%20BIM/4.RANH/ranh%20dinh/RanhDinh_V4.pkt) | ranh dinh | — |
| [RanhDinh_V6.pkt](./0.%20BIM/4.RANH/ranh%20dinh/RanhDinh_V6.pkt) | ranh dinh | — |
| [Go_ranh_dinh.pkt](./0.%20BIM/4.RANH/Ranh%20dinh%20-%20go/Go_ranh_dinh.pkt) | Ranh dinh - go | — |
| [RanhDinhCaoToc_V1.pkt](./0.%20BIM/4.RANH/RANH%20DINH%20CAO%20TOC%20NT-BMT/RanhDinhCaoToc_V1.pkt) | RANH DINH CAO TOC NT-BMT | **Trợ giúp nhúng rỗng** |
| [RanhDinhCaoToc_V2.pkt](./0.%20BIM/4.RANH/RANH%20DINH%20CAO%20TOC%20NT-BMT/RanhDinhCaoToc_V2.pkt) | RANH DINH CAO TOC NT-BMT | — |
| [RanhDinhCaoToc_V3.pkt](./0.%20BIM/4.RANH/RANH%20DINH%20CAO%20TOC%20NT-BMT/RanhDinhCaoToc_V3.pkt) | RANH DINH CAO TOC NT-BMT | — |
| [RanhThoatNuocV7.pkt](./0.%20BIM/4.RANH/Ranh%20Duong%20Sat/RanhThoatNuocV7.pkt) | Ranh Duong Sat | T09 |
| [Ranh_U_PhuPhong.pkt](./0.%20BIM/4.RANH/Ranh%20U/Ranh_U_PhuPhong.pkt) | Ranh U | — |
| [RanhThoatNuoc_V1-duong ven bien.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/RanhThoatNuoc_V1-duong%20ven%20bien.pkt) | ranh U V Hthang | — |
| [RanhThoatNuocV4.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/RanhThoatNuocV4.pkt) | ranh U V Hthang | T10 |
| [RanhThoatNuocV5.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/RanhThoatNuocV5.pkt) | ranh U V Hthang | — |
| [RanhThoatNuocV6.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/RanhThoatNuocV6.pkt) | ranh U V Hthang | — |
| [RanhThoatNuocV7.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/RanhThoatNuocV7.pkt) | ranh U V Hthang | T09 |
| [RanhDat_V1.pkt](./0.%20BIM/4.RANH/RanhDat/RanhDat_V1.pkt) | RanhDat | — |
| [RanhUMaiDe_V2.pkt](./0.%20BIM/4.RANH/RanhDe/RanhUMaiDe_V2.pkt) | RanhDe | — |
| [RanhUMaiDe_V2-QL26B.pkt](./0.%20BIM/4.RANH/RanhDe/RanhUMaiDe_V2-QL26B.pkt) | RanhDe | — |
| [RanhDuongGom_V1.pkt](./0.%20BIM/4.RANH/RanhDuongGom/RanhDuongGom_V1.pkt) | RanhDuongGom | — |
| [RanhDuongGom_V2.pkt](./0.%20BIM/4.RANH/RanhDuongGom/RanhDuongGom_V2.pkt) | RanhDuongGom | — |
| [RanhDuongGom_V3.pkt](./0.%20BIM/4.RANH/RanhDuongGom/RanhDuongGom_V3.pkt) | RanhDuongGom | — |
| [RanhDuongGom_V4.pkt](./0.%20BIM/4.RANH/RanhDuongGom/RanhDuongGom_V4.pkt) | RanhDuongGom | — |
| [MuongThoatLuV1.pkt](./0.%20BIM/4.RANH/bk/MuongThoatLu/MuongThoatLuV1.pkt) | bk / MuongThoatLu | BK |
| [MuongThoatLuV2.pkt](./0.%20BIM/4.RANH/bk/MuongThoatLu/MuongThoatLuV2.pkt) | bk / MuongThoatLu | BK |
| [RanhThoatNuocV2.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/RanhThoatNuocV2.pkt) | ranh U V Hthang / bk | BK · Kiểm tra rãnh V |
| [RanhThoatNuocV3(CotDayTheoTD).pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/RanhThoatNuocV3%28CotDayTheoTD%29.pkt) | ranh U V Hthang / bk | BK · Kiểm tra rãnh V |
| [RanhThoatNuocV3.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/RanhThoatNuocV3.pkt) | ranh U V Hthang / bk | BK · Kiểm tra rãnh V |
| [RanhThoatNuocV4.pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/RanhThoatNuocV4.pkt) | ranh U V Hthang / bk | BK · T10 · Kiểm tra rãnh V |
| [RanhTN(CDTheoTD).pkt](./0.%20BIM/4.RANH/ranh%20U%20V%20Hthang/bk/RanhTN%28CDTheoTD%29.pkt) | ranh U V Hthang / bk | BK · Kiểm tra rãnh V |
| [RanhU(DayRanhTheoTD).pkt](./0.%20BIM/4.RANH/RanhDe/bk/RanhU%28DayRanhTheoTD%29.pkt) | RanhDe / bk | BK |
| [RanhU(NapDan).pkt](./0.%20BIM/4.RANH/RanhDe/bk/RanhU%28NapDan%29.pkt) | RanhDe / bk | BK |

### B02. Mương bê tông

[15.MuongBT](./0.%20BIM/15.MuongBT/) · 9 PKT (gồm 4 BK)

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [2.MuongThoatLu_GiangHuong_V2.pkt](./0.%20BIM/15.MuongBT/2.MuongThoatLu_GiangHuong_V2.pkt) | — | — |
| [2.MuongThoatLu_GiangHuong_V3.pkt](./0.%20BIM/15.MuongBT/2.MuongThoatLu_GiangHuong_V3.pkt) | — | — |
| [2.MuongThoatLu_GiangHuong_V4.pkt](./0.%20BIM/15.MuongBT/2.MuongThoatLu_GiangHuong_V4.pkt) | — | — |
| [2.MuongThoatLu_GiangHuong_V5.pkt](./0.%20BIM/15.MuongBT/2.MuongThoatLu_GiangHuong_V5.pkt) | — | — |
| [2.MuongThoatLu_GiangHuong_V6.pkt](./0.%20BIM/15.MuongBT/2.MuongThoatLu_GiangHuong_V6.pkt) | — | — |
| [1.MuongThoatLu_V1.pkt](./0.%20BIM/15.MuongBT/bk/1.MuongThoatLu_V1.pkt) | bk | BK |
| [2.MuongThoatLu_Loai2_GiangHuong_V1.pkt](./0.%20BIM/15.MuongBT/bk/2.MuongThoatLu_Loai2_GiangHuong_V1.pkt) | bk | BK |
| [2.MuongThoatLu_Loai2_GiangHuong_V2.pkt](./0.%20BIM/15.MuongBT/bk/2.MuongThoatLu_Loai2_GiangHuong_V2.pkt) | bk | BK |
| [2.MuongThoatLu_Loai2_GiangHuong_V3.pkt](./0.%20BIM/15.MuongBT/bk/2.MuongThoatLu_Loai2_GiangHuong_V3.pkt) | bk | BK |

### B03. Kênh mương

[27.Kenh muong](./0.%20BIM/27.Kenh%20muong/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [KenhBTCT_HoDieuHoa_V1.pkt](./0.%20BIM/27.Kenh%20muong/KenhBTCT_HoDieuHoa_V1.pkt) | — | — |
| [KenhBTCT_HoDieuHoa_V2.pkt](./0.%20BIM/27.Kenh%20muong/KenhBTCT_HoDieuHoa_V2.pkt) | — | — |

### B04. Cống ngang

[33. cong ngang](./0.%20BIM/33.%20cong%20ngang/) · 1 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [Cong Ngang.pkt](./0.%20BIM/33.%20cong%20ngang/Cong%20Ngang.pkt) | — | — |

### B05. Hộp bê tông và hộp chân khay

[20.HopBeTong](./0.%20BIM/20.HopBeTong/) · 3 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [HopBeTongV1.pkt](./0.%20BIM/20.HopBeTong/HopBeTongV1.pkt) | — | — |
| [HopBeTongV2.pkt](./0.%20BIM/20.HopBeTong/HopBeTongV2.pkt) | — | — |
| [HopChanKhayV2.pkt](./0.%20BIM/20.HopBeTong/HopChanKhayV2.pkt) | — | — |

### B06. Đường tràn

[34.DUONG TRAN](./0.%20BIM/34.DUONG%20TRAN/) · 1 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [Duongtran-NAM.pkt](./0.%20BIM/34.DUONG%20TRAN/Duongtran-NAM.pkt) | — | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## C. Nền đường và taluy

### C01. Vét hữu cơ và đắp trên nền tự nhiên

[26.VetHuuCo](./0.%20BIM/26.VetHuuCo/) · 9 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DapTrenNenTuNHien_V1.pkt](./0.%20BIM/26.VetHuuCo/DapTrenNenTuNHien_V1.pkt) | — | — |
| [DapTrenNenTuNHien_V2.pkt](./0.%20BIM/26.VetHuuCo/DapTrenNenTuNHien_V2.pkt) | — | — |
| [DapTrenNenTuNHien_V3.pkt](./0.%20BIM/26.VetHuuCo/DapTrenNenTuNHien_V3.pkt) | — | — |
| [DapTrenNenTuNHien_V4.pkt](./0.%20BIM/26.VetHuuCo/DapTrenNenTuNHien_V4.pkt) | — | — |
| [DapTrenNenTuNHien_V5.pkt](./0.%20BIM/26.VetHuuCo/DapTrenNenTuNHien_V5.pkt) | — | — |
| [VetHuuCo_V1.pkt](./0.%20BIM/26.VetHuuCo/VetHuuCo_V1.pkt) | — | — |
| [VetHuuCo_v2.pkt](./0.%20BIM/26.VetHuuCo/VetHuuCo_v2.pkt) | — | T07 |
| [VetHuuCo.pkt](./0.%20BIM/26.VetHuuCo/thang/VetHuuCo.pkt) | thang | — |
| [VetHuuCo_v2.pkt](./0.%20BIM/26.VetHuuCo/thang/VetHuuCo_v2.pkt) | thang | T07 |

### C02. Lớp địa chất

[32.LopDiaChat](./0.%20BIM/32.LopDiaChat/) · 4 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DiaChat1lop_v1.pkt](./0.%20BIM/32.LopDiaChat/DiaChat1lop_v1.pkt) | — | — |
| [LopDiaChat_V1.pkt](./0.%20BIM/32.LopDiaChat/LopDiaChat_V1.pkt) | — | — |
| [LopDiaChat_V2.pkt](./0.%20BIM/32.LopDiaChat/LopDiaChat_V2.pkt) | — | — |
| [1.DiaChatTracNgang-HoDieuHo.pkt](./0.%20BIM/32.LopDiaChat/1.DiaChatTracNgang/1.DiaChatTracNgang-HoDieuHo.pkt) | 1.DiaChatTracNgang | **Sơ đồ chính trống** |

### C03. Taluy đào, đắp, giật cấp và theo địa chất

[5.Taluy](./0.%20BIM/5.Taluy/) · 189 PKT (gồm 21 BK)

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [Taluy_CD.pkt](./0.%20BIM/5.Taluy/Taluy_CD.pkt) | — | — |
| [Taluy_V1.pkt](./0.%20BIM/5.Taluy/Taluy_V1.pkt) | — | — |
| [Taluy_V2.pkt](./0.%20BIM/5.Taluy/Taluy_V2.pkt) | — | — |
| [Taluy_V3.pkt](./0.%20BIM/5.Taluy/Taluy_V3.pkt) | — | — |
| [Taluy_V4.pkt](./0.%20BIM/5.Taluy/Taluy_V4.pkt) | — | — |
| [Taluy_V5.pkt](./0.%20BIM/5.Taluy/Taluy_V5.pkt) | — | — |
| [Taluy_V6.pkt](./0.%20BIM/5.Taluy/Taluy_V6.pkt) | — | — |
| [Taluy_V7.pkt](./0.%20BIM/5.Taluy/Taluy_V7.pkt) | — | — |
| [Taluy_V8.pkt](./0.%20BIM/5.Taluy/Taluy_V8.pkt) | — | — |
| [Taluy_V9.pkt](./0.%20BIM/5.Taluy/Taluy_V9.pkt) | — | — |
| [Taluy_V10.pkt](./0.%20BIM/5.Taluy/Taluy_V10.pkt) | — | — |
| [Taluy_V11.pkt](./0.%20BIM/5.Taluy/Taluy_V11.pkt) | — | — |
| [Taluy_V12.pkt](./0.%20BIM/5.Taluy/Taluy_V12.pkt) | — | — |
| [Taluy_V13.pkt](./0.%20BIM/5.Taluy/Taluy_V13.pkt) | — | T11 |
| [Taluy_V13-2024.pkt](./0.%20BIM/5.Taluy/Taluy_V13-2024.pkt) | — | — |
| [1.Mai_ao_V1.pkt](./0.%20BIM/5.Taluy/1.DaoAoSACCR/1.Mai_ao_V1.pkt) | 1.DaoAoSACCR | — |
| [2.Ranh_Ao_V1.pkt](./0.%20BIM/5.Taluy/1.DaoAoSACCR/2.Ranh_Ao_V1.pkt) | 1.DaoAoSACCR | — |
| [DAO AO_SACCR_V1.pkt](./0.%20BIM/5.Taluy/1.DaoAoSACCR/DAO%20AO_SACCR_V1.pkt) | 1.DaoAoSACCR | — |
| [DAO AO_V9.pkt](./0.%20BIM/5.Taluy/1.DaoAoSACCR/DAO%20AO_V9.pkt) | 1.DaoAoSACCR | — |
| [MAT AO_V1.pkt](./0.%20BIM/5.Taluy/1.DaoAoSACCR/MAT%20AO_V1.pkt) | 1.DaoAoSACCR | — |
| [Taluy_V13.pkt](./0.%20BIM/5.Taluy/2.Hat%20nhan%202/Taluy_V13.pkt) | 2.Hat nhan 2 | T11 |
| [Taluy_V1_Duong ven bien.pkt](./0.%20BIM/5.Taluy/Dao%20dap%20ket%20hop/Taluy_V1_Duong%20ven%20bien.pkt) | Dao dap ket hop | — |
| [DaoGiatCap_V1.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V1.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V2.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V2.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V3.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V3.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V4.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V4.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V5.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V5.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V6.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V6.pkt) | DaoGiatCap | — |
| [DaoGiatCap_V7.pkt](./0.%20BIM/5.Taluy/DaoGiatCap/DaoGiatCap_V7.pkt) | DaoGiatCap | — |
| [Taluy_V13.pkt](./0.%20BIM/5.Taluy/DuongSat/Taluy_V13.pkt) | DuongSat | T11 |
| [GCNENDAP.pkt](./0.%20BIM/5.Taluy/GIA%20CO%20VAI%20DIA/GCNENDAP.pkt) | GIA CO VAI DIA | — |
| [GCNENDAP_V2.pkt](./0.%20BIM/5.Taluy/GIA%20CO%20VAI%20DIA/GCNENDAP_V2.pkt) | GIA CO VAI DIA | — |
| [GiaCoTaluyAmCo_V1.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo_V1/GiaCoTaluyAmCo_V1.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo_V1 | — |
| [GiaCoTaluyAmCo1_V2.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo_V1/GiaCoTaluyAmCo1_V2.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo_V1 | — |
| [GiaCoTaluyAmCo1_V3.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo_V1/GiaCoTaluyAmCo1_V3.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo_V1 | — |
| [GiaCoTaluyAmCo1_V4.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo_V1/GiaCoTaluyAmCo1_V4.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo_V1 | — |
| [GiaCoTaluyAmCo2_V1.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo2_V1/GiaCoTaluyAmCo2_V1.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo2_V1 | — |
| [GiaCoTaluyAmCo2_V2.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo2_V1/GiaCoTaluyAmCo2_V2.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo2_V1 | — |
| [GiaCoTaluyAmCo2_V3.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo2_V1/GiaCoTaluyAmCo2_V3.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo2_V1 | — |
| [GiaCoTaluyAmCo2_V4.pkt](./0.%20BIM/5.Taluy/GiaCoTaluyAm/GiaCoTaluyAmCo2_V1/GiaCoTaluyAmCo2_V4.pkt) | GiaCoTaluyAm / GiaCoTaluyAmCo2_V1 | — |
| [GiatCap_V1.pkt](./0.%20BIM/5.Taluy/GiatCap/GiatCap_V1.pkt) | GiatCap | — |
| [GiatCap_V2.pkt](./0.%20BIM/5.Taluy/GiatCap/GiatCap_V2.pkt) | GiatCap | — |
| [GiatCap_V3.pkt](./0.%20BIM/5.Taluy/GiatCap/GiatCap_V3.pkt) | GiatCap | — |
| [Varying_Slope.pkt](./0.%20BIM/5.Taluy/Mai%20taluy%20doi%20doc%201.5-1/Varying_Slope.pkt) | Mai taluy doi doc 1.5-1 | — |
| [Offset and elevation_v1.pkt](./0.%20BIM/5.Taluy/Offset%20and%20elevation/Offset%20and%20elevation_v1.pkt) | Offset and elevation | — |
| [Offset and elevation_v2.pkt](./0.%20BIM/5.Taluy/Offset%20and%20elevation/Offset%20and%20elevation_v2.pkt) | Offset and elevation | — |
| [Taluy_V14.pkt](./0.%20BIM/5.Taluy/Offset%20and%20elevation/Taluy_V14.pkt) | Offset and elevation | — |
| [TaluyDapDa.pkt](./0.%20BIM/5.Taluy/Taluy%20dap%20da/TaluyDapDa.pkt) | Taluy dap da | T12 · N03 · `A92E7C95D25E` |
| [TaluyDapDA.pkt](./0.%20BIM/5.Taluy/TaluyDapDA/TaluyDapDA.pkt) | TaluyDapDA | N03 · `F0399330E9D3` |
| [TaluyDapGiatCap_V1.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V1.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V2.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V2.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V3.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V3.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V4.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V4.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V5.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V5.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V6.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V6.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V7.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V7.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V8.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V8.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V9.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V9.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V10.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V10.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V11.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V11.pkt) | TaluyDapGiatCap | T12 |
| [TaluyDapGiatCap_V12.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V12.pkt) | TaluyDapGiatCap | — |
| [TaluyDapGiatCap_V14.pkt](./0.%20BIM/5.Taluy/TaluyDapGiatCap/TaluyDapGiatCap_V14.pkt) | TaluyDapGiatCap | — |
| [TaluyDoc_PT_V1.pkt](./0.%20BIM/5.Taluy/TaluyDoc_PT/TaluyDoc_PT_V1.pkt) | TaluyDoc_PT | — |
| [TaluyGiatCap_V1.pkt](./0.%20BIM/5.Taluy/TaluyGiatCap/TaluyGiatCap_V1.pkt) | TaluyGiatCap | N04 · `9986FA565ABC` |
| [TaluyGiatCap_V2.pkt](./0.%20BIM/5.Taluy/TaluyGiatCap/TaluyGiatCap_V2.pkt) | TaluyGiatCap | N05 · `A62AAB72B9D0` |
| [TaluyKhongDoi_V1.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V1.pkt) | TaluyKhongDoi | — |
| [TaluyKhongDoi_V2.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V2.pkt) | TaluyKhongDoi | — |
| [TaluyKhongDoi_V3.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V3.pkt) | TaluyKhongDoi | — |
| [TaluyKhongDoi_V4.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V4.pkt) | TaluyKhongDoi | — |
| [TaluyKhongDoi_V5.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V5.pkt) | TaluyKhongDoi | — |
| [TaluyKhongDoi_V6.pkt](./0.%20BIM/5.Taluy/TaluyKhongDoi/TaluyKhongDoi_V6.pkt) | TaluyKhongDoi | — |
| [TaluyTheoDiaChat.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v1.1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v1.1.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v1.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v2.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v2.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v3.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v3.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v4.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v4.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v5.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v5.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v6.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v6.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v7.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v7.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v8.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v8.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v9.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v9.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v9-11.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v9-11.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v10.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v10.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v12.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v12.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v13.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v13.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v14.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v14.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v15.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v15.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v15-tao SU.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v15-tao%20SU.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v16.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v16.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v17.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v17.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v18.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v18.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v19.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v19.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v20.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v20.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v21.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v21.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v21-bo auto.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v21-bo%20auto.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v22.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v22.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v23.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v23.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v24.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v24.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_V25.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_V25.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v26.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v26.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v27.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v27.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v28.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v28.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v29.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v29.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v32.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v32.pkt) | TaluyTheoDiaChat | — |
| [TaluyTheoDiaChat_v33.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/TaluyTheoDiaChat_v33.pkt) | TaluyTheoDiaChat | — |
| [Taluy_GiatCap_V1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V1.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V2.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V2.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V3.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V3.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V4.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V4.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V5.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V5.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V6.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V6.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V7.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V7.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V8.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V8.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V9.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V9.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V10.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V10.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V11.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V11.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V12.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V12.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V13.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V13.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V14.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V14.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V15.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V15.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V16.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V16.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V17.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V17.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V18.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V18.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V19.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V19.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V20.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V20.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V21.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V21.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V22.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V22.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V23.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V23.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V24.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V24.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V25.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V25.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [Taluy_GiatCap_V26.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/1%20lop/Taluy_GiatCap_V26.pkt) | TaluyTheoDiaChat / 1 lop | — |
| [TaluyTheoDiaChat_2 LOP_V1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/2%20LOP/TaluyTheoDiaChat_2%20LOP_V1.pkt) | TaluyTheoDiaChat / 2 LOP | — |
| [TaluyTheoDiaChat_2 LOP_V2.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/2%20LOP/TaluyTheoDiaChat_2%20LOP_V2.pkt) | TaluyTheoDiaChat / 2 LOP | — |
| [TaluyTheoDiaChat_2 LOP_V3.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/2%20LOP/TaluyTheoDiaChat_2%20LOP_V3.pkt) | TaluyTheoDiaChat / 2 LOP | — |
| [TaluyTheoDiaChat_2 LOP_V4.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/2%20LOP/TaluyTheoDiaChat_2%20LOP_V4.pkt) | TaluyTheoDiaChat / 2 LOP | — |
| [TaluyTheoDiaChat_3 LOP_V1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/3%20lop/TaluyTheoDiaChat_3%20LOP_V1.pkt) | TaluyTheoDiaChat / 3 lop | — |
| [TaluyTheoDiaChat_3 LOP_V2.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/3%20lop/TaluyTheoDiaChat_3%20LOP_V2.pkt) | TaluyTheoDiaChat / 3 lop | — |
| [TaluyTheoDiaChat_4 LOP_V1.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V1.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V2.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V2.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V3.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V3.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V4.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V4.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V5.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V5.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V6.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V6.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V7.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V7.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V8.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V8.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V9.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V9.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V10.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V10.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V11.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V11.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V12.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V12.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V13.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V13.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V14.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V14.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V15.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V15.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V16.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V16.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V17.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V17.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V18.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V18.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V19.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V19.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V20.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V20.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V21.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V21.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V22.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V22.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V23.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V23.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V24.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V24.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V25.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V25.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V26.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V26.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTheoDiaChat_4 LOP_V27.pkt](./0.%20BIM/5.Taluy/TaluyTheoDiaChat/4%20lop/TaluyTheoDiaChat_4%20LOP_V27.pkt) | TaluyTheoDiaChat / 4 lop | — |
| [TaluyTuongChan_V1.pkt](./0.%20BIM/5.Taluy/TuongChan/TaluyTuongChan_V1.pkt) | TuongChan | — |
| [TaluyTuongChan_V2.pkt](./0.%20BIM/5.Taluy/TuongChan/TaluyTuongChan_V2.pkt) | TuongChan | — |
| [TaluyTuongChan_V3.pkt](./0.%20BIM/5.Taluy/TuongChan/TaluyTuongChan_V3.pkt) | TuongChan | — |
| [5.1 TaLuy khong ranh.pkt](./0.%20BIM/5.Taluy/bk/5.1%20TaLuy%20khong%20ranh.pkt) | bk | BK |
| [5.OffsetAndSlope.pkt](./0.%20BIM/5.Taluy/bk/5.OffsetAndSlope.pkt) | bk | BK |
| [TaluyGC(Dap)KhongcheCotCD.pkt](./0.%20BIM/5.Taluy/bk/TaluyGC%28Dap%29KhongcheCotCD.pkt) | bk | BK |
| [TaluyGiatCap_V1.pkt](./0.%20BIM/5.Taluy/bk/TaluyGiatCap_V1.pkt) | bk | BK · N04 · `54845A35ECF9` |
| [TaluyGiatCap_V2.pkt](./0.%20BIM/5.Taluy/bk/TaluyGiatCap_V2.pkt) | bk | BK · N05 · `17142D393323` |
| [TaluyGiatCap_V3.pkt](./0.%20BIM/5.Taluy/bk/TaluyGiatCap_V3.pkt) | bk | BK |
| [TaluyGiatCap_V4.pkt](./0.%20BIM/5.Taluy/bk/TaluyGiatCap_V4.pkt) | bk | BK |
| [TaluyKhongcheCotCD.pkt](./0.%20BIM/5.Taluy/bk/TaluyKhongcheCotCD.pkt) | bk | BK |
| [TaluyTheoOffset.pkt](./0.%20BIM/5.Taluy/bk/TaluyTheoOffset.pkt) | bk | BK |
| [MaiTaluyDuoiThang.pkt](./0.%20BIM/5.Taluy/bk/MaiTLDuoiThang/MaiTaluyDuoiThang.pkt) | bk / MaiTLDuoiThang | BK |
| [OffsetAndSlope_DocPhanTram_V1.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndGrade/OffsetAndSlope_DocPhanTram_V1.pkt) | bk / OffsetAndGrade | BK |
| [OffsetAndSlope_DocPhanTram_V2.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndGrade/OffsetAndSlope_DocPhanTram_V2.pkt) | bk / OffsetAndGrade | BK |
| [SURFACEAndSlope_DocPhanTram_V2.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndGrade/SURFACEAndSlope_DocPhanTram_V2.pkt) | bk / OffsetAndGrade | BK |
| [SURFACEAndSlope_DocPhanTram_V3.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndGrade/SURFACEAndSlope_DocPhanTram_V3.pkt) | bk / OffsetAndGrade | BK |
| [OffsetAndSlope_DocTaluy_V1.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndSlope/OffsetAndSlope_DocTaluy_V1.pkt) | bk / OffsetAndSlope | BK |
| [OffsetAndSlope_DocTaluy_V2.pkt](./0.%20BIM/5.Taluy/bk/OffsetAndSlope/OffsetAndSlope_DocTaluy_V2.pkt) | bk / OffsetAndSlope | BK |
| [SlopeToObjectV1.pkt](./0.%20BIM/5.Taluy/bk/SlopeToObject/SlopeToObjectV1.pkt) | bk / SlopeToObject | BK |
| [Taluy90.pkt](./0.%20BIM/5.Taluy/bk/Taluy90/Taluy90.pkt) | bk / Taluy90 | BK |
| [Taluy90_V2.pkt](./0.%20BIM/5.Taluy/bk/Taluy90/Taluy90_V2.pkt) | bk / Taluy90 | BK |
| [TaluyGradeToSurface_V1.pkt](./0.%20BIM/5.Taluy/bk/TaluyGradeToSurface/TaluyGradeToSurface_V1.pkt) | bk / TaluyGradeToSurface | BK |
| [TaluySlopeToSurface_V1.pkt](./0.%20BIM/5.Taluy/bk/TaluySlopeToSurface/TaluySlopeToSurface_V1.pkt) | bk / TaluySlopeToSurface | BK |

### C04. Đắp phản áp

[35. DapPhanAp](./0.%20BIM/35.%20DapPhanAp/) · 1 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DapPhanAp-QL26B.pkt](./0.%20BIM/35.%20DapPhanAp/DapPhanAp-QL26B.pkt) | — | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## D. Tường chắn và gia cố

### D01. Tường chắn và rọ đá

[14.TuongChan](./0.%20BIM/14.TuongChan/) · 34 PKT (gồm 1 BK)

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [TuongChan_DanCuHt.pkt](./0.%20BIM/14.TuongChan/TuongChan_DanCuHt.pkt) | — | — |
| [TuongChan_DanCuHT_V2.pkt](./0.%20BIM/14.TuongChan/TuongChan_DanCuHT_V2.pkt) | — | — |
| [TuongChan_DanCuHT_V3.pkt](./0.%20BIM/14.TuongChan/TuongChan_DanCuHT_V3.pkt) | — | N06 · `595715CE39F9` |
| [TuongChan_V1.pkt](./0.%20BIM/14.TuongChan/TuongChan_V1.pkt) | — | — |
| [TuongChan_V2.pkt](./0.%20BIM/14.TuongChan/TuongChan_V2.pkt) | — | — |
| [TuongChanBT_V3.pkt](./0.%20BIM/14.TuongChan/TuongChanBT_V3.pkt) | — | — |
| [TuongChanBTCT_V3.pkt](./0.%20BIM/14.TuongChan/TuongChanBTCT_V3.pkt) | — | — |
| [TuongChanBTCT_V4.pkt](./0.%20BIM/14.TuongChan/TuongChanBTCT_V4.pkt) | — | — |
| [TuongChanTrongLuc_V1.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V1.pkt) | — | — |
| [TuongChanTrongLuc_V2.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V2.pkt) | — | — |
| [TuongChanTrongLuc_V3.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V3.pkt) | — | — |
| [TuongChanTrongLuc_V4.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V4.pkt) | — | — |
| [TuongChanTrongLuc_V5.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V5.pkt) | — | — |
| [TuongChanTrongLuc_V6 - HoDieuHoa.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6%20-%20HoDieuHoa.pkt) | — | — |
| [TuongChanTrongLuc_V6.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6.pkt) | — | — |
| [RODA_V1.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V1.pkt) | 1.RoDa | — |
| [RODA_V3.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V3.pkt) | 1.RoDa | — |
| [RODA_V4.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V4.pkt) | 1.RoDa | — |
| [RODA_V5.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V5.pkt) | 1.RoDa | — |
| [RODA_V6.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V6.pkt) | 1.RoDa | — |
| [RODA_V7.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V7.pkt) | 1.RoDa | — |
| [RODA_V8.pkt](./0.%20BIM/14.TuongChan/1.RoDa/RODA_V8.pkt) | 1.RoDa | — |
| [Tuong Chan TL_HatNhan.pkt](./0.%20BIM/14.TuongChan/2.HatNhan/Tuong%20Chan%20TL_HatNhan.pkt) | 2.HatNhan | — |
| [TuongChan_DanCuHT_V3.pkt](./0.%20BIM/14.TuongChan/2.Tuong%20chan%20Dien%20Lac/TuongChan_DanCuHT_V3.pkt) | 2.Tuong chan Dien Lac | N06 · `40ED00E6AE15` |
| [TuongChan_DanCuHT_V3-DienLac.pkt](./0.%20BIM/14.TuongChan/2.Tuong%20chan%20Dien%20Lac/TuongChan_DanCuHT_V3-DienLac.pkt) | 2.Tuong chan Dien Lac | — |
| [TuongChanChanTheoLeDuong_V1.pkt](./0.%20BIM/14.TuongChan/TuongChanChanTheoLeDuong/TuongChanChanTheoLeDuong_V1.pkt) | TuongChanChanTheoLeDuong | — |
| [TuongChanChanTheoLeDuong_V2.pkt](./0.%20BIM/14.TuongChan/TuongChanChanTheoLeDuong/TuongChanChanTheoLeDuong_V2.pkt) | TuongChanChanTheoLeDuong | — |
| [TuongChanChanTheoLeDuong_V3.pkt](./0.%20BIM/14.TuongChan/TuongChanChanTheoLeDuong/TuongChanChanTheoLeDuong_V3.pkt) | TuongChanChanTheoLeDuong | — |
| [TuongChanChanTheoLeDuong_V4.pkt](./0.%20BIM/14.TuongChan/TuongChanChanTheoLeDuong/TuongChanChanTheoLeDuong_V4.pkt) | TuongChanChanTheoLeDuong | — |
| [TuongChanTrongLuc_V1_HO DIEU HOA.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6-2024/TuongChanTrongLuc_V1_HO%20DIEU%20HOA.pkt) | TuongChanTrongLuc_V6-2024 | — |
| [TuongChanTrongLuc_V2_HO DIEU HOA.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6-2024/TuongChanTrongLuc_V2_HO%20DIEU%20HOA.pkt) | TuongChanTrongLuc_V6-2024 | — |
| [TuongChanTrongLuc_V3_HO DIEU HOA - phan ho.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6-2024/TuongChanTrongLuc_V3_HO%20DIEU%20HOA%20-%20phan%20ho.pkt) | TuongChanTrongLuc_V6-2024 | — |
| [TuongChanTrongLuc_V3_HO DIEU HOA.pkt](./0.%20BIM/14.TuongChan/TuongChanTrongLuc_V6-2024/TuongChanTrongLuc_V3_HO%20DIEU%20HOA.pkt) | TuongChanTrongLuc_V6-2024 | — |
| [RODA_V5 - Copy.pkt](./0.%20BIM/14.TuongChan/1.RoDa/bk/RODA_V5%20-%20Copy.pkt) | 1.RoDa / bk | BK |

### D02. Chân khay

[17. ChanKhay](./0.%20BIM/17.%20ChanKhay/) · 9 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [ChanKhayLoai1.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayLoai1.pkt) | — | — |
| [ChanKhayLoai2.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayLoai2.pkt) | — | — |
| [ChanKhayLoai3.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayLoai3.pkt) | — | — |
| [ChanKhayLoai4.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayLoai4.pkt) | — | — |
| [ChanKhayBT_V1.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayBT/ChanKhayBT_V1.pkt) | ChanKhayBT | — |
| [ChanKhayLoai2_hat nhan 2.pkt](./0.%20BIM/17.%20ChanKhay/ChanKhayLoai2/ChanKhayLoai2_hat%20nhan%202.pkt) | ChanKhayLoai2 | — |
| [ChanKhayBeTong_Loai2_V1.pkt](./0.%20BIM/17.%20ChanKhay/LOAI%202/ChanKhayBeTong_Loai2_V1.pkt) | LOAI 2 | — |
| [ChanKhayBeTong_Loai2_V2 - ho dieu hoa.pkt](./0.%20BIM/17.%20ChanKhay/LOAI%202/ChanKhayBeTong_Loai2_V2%20-%20ho%20dieu%20hoa.pkt) | LOAI 2 | T06 |
| [ChanKhayBeTong_Loai2_V2.pkt](./0.%20BIM/17.%20ChanKhay/LOAI%202/ChanKhayBeTong_Loai2_V2.pkt) | LOAI 2 | T06 |

### D03. Gia cố mái

[21.MaiGiaCo](./0.%20BIM/21.MaiGiaCo/) · 15 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [MaiGiaCoV1(TheoSurface).pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV1%28TheoSurface%29.pkt) | — | — |
| [MaiGiaCoV1.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV1.pkt) | — | — |
| [MaiGiaCoV2.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV2.pkt) | — | — |
| [MaiGiaCoV3.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV3.pkt) | — | — |
| [MaiGiaCoV4.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV4.pkt) | — | — |
| [MaiGiaCoV5.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV5.pkt) | — | — |
| [MaiGiaCoV6.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV6.pkt) | — | — |
| [MaiGiaCoV7.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV7.pkt) | — | — |
| [MaiGiaCoV8.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV8.pkt) | — | — |
| [MaiGiaCoV9.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV9.pkt) | — | — |
| [MaiGiaCoV10.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV10.pkt) | — | — |
| [MaiGiaCoV11.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV11.pkt) | — | — |
| [MaiGiaCoV12.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV12.pkt) | — | — |
| [MaiGiaCoV13.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV13.pkt) | — | — |
| [MaiGiaCoV14.pkt](./0.%20BIM/21.MaiGiaCo/MaiGiaCoV14.pkt) | — | — |

### D04. Đá hộc

[24. DaHoc](./0.%20BIM/24.%20DaHoc/) · 4 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DapDaHoc_V1.pkt](./0.%20BIM/24.%20DaHoc/DapDaHoc_V1.pkt) | — | — |
| [DapDaHoc_V2.pkt](./0.%20BIM/24.%20DaHoc/DapDaHoc_V2.pkt) | — | — |
| [DapDaHoc_V3.pkt](./0.%20BIM/24.%20DaHoc/DapDaHoc_V3.pkt) | — | — |
| [DapRoDa_V1.pkt](./0.%20BIM/24.%20DaHoc/DapRoDa_V1.pkt) | — | — |

### D05. Neoweb

[31. Neoweb](./0.%20BIM/31.%20Neoweb/) · 4 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [Neowweb_kenh_V1.pkt](./0.%20BIM/31.%20Neoweb/Neowweb_kenh_V1.pkt) | — | — |
| [Neowweb_kenh_V2.pkt](./0.%20BIM/31.%20Neoweb/Neowweb_kenh_V2.pkt) | — | — |
| [Neowweb_kenh_V3.pkt](./0.%20BIM/31.%20Neoweb/Neowweb_kenh_V3.pkt) | — | — |
| [Neowweb_kenh_V4.pkt](./0.%20BIM/31.%20Neoweb/Neowweb_kenh_V4.pkt) | — | — |

### D06. Đài cừ

[22. DaiCu](./0.%20BIM/22.%20DaiCu/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DaiCuBT.pkt](./0.%20BIM/22.%20DaiCu/DaiCuBT.pkt) | — | — |
| [DaiCuBT_V2.pkt](./0.%20BIM/22.%20DaiCu/DaiCuBT_V2.pkt) | — | — |

### D07. Đầu cừ bê tông cốt thép dự ứng lực

[25.DAU CU BTCT DUL](./0.%20BIM/25.DAU%20CU%20BTCT%20DUL/) · 1 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DauCuBTCT_DUL.pkt](./0.%20BIM/25.DAU%20CU%20BTCT%20DUL/DauCuBTCT_DUL.pkt) | — | — |

### D08. Đê biển

[23. DeBien](./0.%20BIM/23.%20DeBien/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DapDaHocV1.pkt](./0.%20BIM/23.%20DeBien/DapDaHocV1.pkt) | — | — |
| [DeChanSongV1.pkt](./0.%20BIM/23.%20DeBien/DeChanSongV1.pkt) | — | — |

### D09. Kết cấu Busaco

[30.Ket cau Busaco](./0.%20BIM/30.Ket%20cau%20Busaco/) · 6 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DauTuongBusaco_V1.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/1.%20DauTuongBusaco/DauTuongBusaco_V1.pkt) | 1. DauTuongBusaco | — |
| [DauTuongBusaco_V2.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/1.%20DauTuongBusaco/DauTuongBusaco_V2.pkt) | 1. DauTuongBusaco | — |
| [DauTuongBusaco_V3.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/1.%20DauTuongBusaco/DauTuongBusaco_V3.pkt) | 1. DauTuongBusaco | — |
| [DauTuongBusaco_V4.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/1.%20DauTuongBusaco/DauTuongBusaco_V4.pkt) | 1. DauTuongBusaco | — |
| [ChanKhayHop_Busaco_V1.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/2.ChanKhayHop_Busaco/ChanKhayHop_Busaco_V1.pkt) | 2.ChanKhayHop_Busaco | — |
| [ChanKhayHop_Busaco_V2.pkt](./0.%20BIM/30.Ket%20cau%20Busaco/2.ChanKhayHop_Busaco/ChanKhayHop_Busaco_V2.pkt) | 2.ChanKhayHop_Busaco | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## E. An toàn giao thông

### E01. Cọc tiêu và tường bảo vệ

[22. AnToanGiaoThong](./0.%20BIM/22.%20AnToanGiaoThong/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [CọcTieuV1.pkt](./0.%20BIM/22.%20AnToanGiaoThong/C%E1%BB%8DcTieuV1.pkt) | — | — |
| [TuongBaoVeV1.pkt](./0.%20BIM/22.%20AnToanGiaoThong/TuongBaoVeV1.pkt) | — | — |

### E02. Gờ chắn

[23. GoChanCacLoai](./0.%20BIM/23.%20GoChanCacLoai/) · 3 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [GoChanBT_V1.pkt](./0.%20BIM/23.%20GoChanCacLoai/GoChanBT_V1.pkt) | — | — |
| [GoChanBT_V2.pkt](./0.%20BIM/23.%20GoChanCacLoai/GoChanBT_V2.pkt) | — | — |
| [GoChanBT_V3.pkt](./0.%20BIM/23.%20GoChanCacLoai/GoChanBT_V3.pkt) | — | — |

### E03. Gờ lan can

[28.GoLanCan](./0.%20BIM/28.GoLanCan/) · 3 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [GoLanCan_V1.pkt](./0.%20BIM/28.GoLanCan/GoLanCan_V1.pkt) | — | — |
| [GoLanCan_V2.pkt](./0.%20BIM/28.GoLanCan/GoLanCan_V2.pkt) | — | — |
| [GoLanCan_V3.pkt](./0.%20BIM/28.GoLanCan/GoLanCan_V3.pkt) | — | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## F. Ranh giới và khối lượng

### F01. Phạm vi ranh giới và lộ giới

[7.PHAM VI RANH GIOI](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/) · 5 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [1.PhamViLoGioi.pkt](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/1.PhamViLoGioi.pkt) | — | — |
| [1.PhamViLoGioi_V2.pkt](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/1.PhamViLoGioi_V2.pkt) | — | — |
| [OffsetOnly_V1.pkt](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/OffsetOnly_V1.pkt) | — | — |
| [OffsetOnly_V2.pkt](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/OffsetOnly_V2.pkt) | — | — |
| [OffsetOnly_V3.pkt](./0.%20BIM/7.PHAM%20VI%20RANH%20GIOI/OffsetOnly_V3.pkt) | — | — |

### F02. Phân lô

[13.PhanLo](./0.%20BIM/13.PhanLo/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [1.PhanLo_V1.pkt](./0.%20BIM/13.PhanLo/1.PhanLo_V1.pkt) | — | **Sơ đồ chính trống** |
| [1.PhanLo_V2.pkt](./0.%20BIM/13.PhanLo/1.PhanLo_V2.pkt) | — | — |

### F03. Chiều dài chiếm dụng

[29.ChieuDaiChiemDung](./0.%20BIM/29.ChieuDaiChiemDung/) · 2 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [ChieuDaiChiemDung_V1.pkt](./0.%20BIM/29.ChieuDaiChiemDung/ChieuDaiChiemDung_V1.pkt) | — | — |
| [ChieuDaiChiemDung_V2.pkt](./0.%20BIM/29.ChieuDaiChiemDung/ChieuDaiChiemDung_V2.pkt) | — | — |

### F04. Tính toán khối lượng và dò cao độ

[19.tinh toan KL](./0.%20BIM/19.tinh%20toan%20KL/) · 11 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DoTimCaoDo_Elevation_V1.pkt](./0.%20BIM/19.tinh%20toan%20KL/DoTimCaoDo_Elevation_V1.pkt) | — | — |
| [DoTimCaoDo_Elevation_V2.pkt](./0.%20BIM/19.tinh%20toan%20KL/DoTimCaoDo_Elevation_V2.pkt) | — | — |
| [DoTimCaoDo_Elevation_V3.pkt](./0.%20BIM/19.tinh%20toan%20KL/DoTimCaoDo_Elevation_V3.pkt) | — | — |
| [DoTimCaoDo_Elevation_V4.pkt](./0.%20BIM/19.tinh%20toan%20KL/DoTimCaoDo_Elevation_V4.pkt) | — | — |
| [DoTimCaoDo_Surface_V1pkt.pkt](./0.%20BIM/19.tinh%20toan%20KL/DoTimCaoDo_Surface_V1pkt.pkt) | — | — |
| [Phep tinh.pkt](./0.%20BIM/19.tinh%20toan%20KL/Phep%20tinh.pkt) | — | — |
| [PheptinhV6.pkt](./0.%20BIM/19.tinh%20toan%20KL/PheptinhV6.pkt) | — | — |
| [PheptinhV7.pkt](./0.%20BIM/19.tinh%20toan%20KL/PheptinhV7.pkt) | — | — |
| [PheptinhV8.pkt](./0.%20BIM/19.tinh%20toan%20KL/PheptinhV8.pkt) | — | — |
| [PheptinhV9.pkt](./0.%20BIM/19.tinh%20toan%20KL/PheptinhV9.pkt) | — | — |
| [PheptinhV10.pkt](./0.%20BIM/19.tinh%20toan%20KL/PheptinhV10.pkt) | — | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)

## G. Cấu kiện cơ bản và tổ hợp

### G01. Hình cơ bản và liên kết hình học

[0.CacHinhCoBan](./0.%20BIM/0.CacHinhCoBan/) · 44 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [CaoDoTK_V1.pkt](./0.%20BIM/0.CacHinhCoBan/CaoDoTK/CaoDoTK_V1.pkt) | CaoDoTK | — |
| [Do_dai_Phuong_Dung_V1.pkt](./0.%20BIM/0.CacHinhCoBan/Do_dai_Phuong_Dung/Do_dai_Phuong_Dung_V1.pkt) | Do_dai_Phuong_Dung | — |
| [ElevationToVertical_V1.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/ElevationToVertical/ElevationToVertical_V1.pkt) | Generic / ElevationToVertical | **Sơ đồ chính trống** |
| [LinkOffsetAndElevation.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation.pkt) | Generic / LinkOffsetAndElevation | — |
| [LinkOffsetAndElevation_V1.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V1.pkt) | Generic / LinkOffsetAndElevation | — |
| [LinkOffsetAndElevation_V2 - Gia Nghia.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V2%20-%20Gia%20Nghia.pkt) | Generic / LinkOffsetAndElevation | — |
| [LinkOffsetAndElevation_V2 - nut DD.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V2%20-%20nut%20DD.pkt) | Generic / LinkOffsetAndElevation | T01 |
| [LinkOffsetAndElevation_V2 - Van dinh.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V2%20-%20Van%20dinh.pkt) | Generic / LinkOffsetAndElevation | — |
| [LinkOffsetAndElevation_V2.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V2.pkt) | Generic / LinkOffsetAndElevation | T01 |
| [LinkOffsetAndElevation_V2-QL26B.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkOffsetAndElevation/LinkOffsetAndElevation_V2-QL26B.pkt) | Generic / LinkOffsetAndElevation | — |
| [LinkSlopeToElavation_V1.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V1.pkt) | Generic / LinkSlopeToElevation | — |
| [LinkSlopeToElavation_V2.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V2.pkt) | Generic / LinkSlopeToElevation | — |
| [LinkSlopeToElavation_V3.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V3.pkt) | Generic / LinkSlopeToElevation | — |
| [LinkSlopeToElavation_V4 - DuongtSat.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V4%20-%20DuongtSat.pkt) | Generic / LinkSlopeToElevation | T02 |
| [LinkSlopeToElavation_V4 - GiaNghia.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V4%20-%20GiaNghia.pkt) | Generic / LinkSlopeToElevation | — |
| [LinkSlopeToElavation_V4 - nut DD.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V4%20-%20nut%20DD.pkt) | Generic / LinkSlopeToElevation | T02 |
| [LinkSlopeToElavation_V4 - PP.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V4%20-%20PP.pkt) | Generic / LinkSlopeToElevation | — |
| [LinkSlopeToElavation_V4.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToElevation/LinkSlopeToElavation_V4.pkt) | Generic / LinkSlopeToElevation | T02 |
| [LinkSlopeToSurface_V1.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V1.pkt) | Generic / LinkSlopeToSurface | — |
| [LinkSlopeToSurface_V2.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V2.pkt) | Generic / LinkSlopeToSurface | — |
| [LinkSlopeToSurface_V3 - ho dieu hoa.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V3%20-%20ho%20dieu%20hoa.pkt) | Generic / LinkSlopeToSurface | — |
| [LinkSlopeToSurface_V3.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V3.pkt) | Generic / LinkSlopeToSurface | — |
| [LinkSlopeToSurface_V4 - KH-BMT.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V4%20-%20KH-BMT.pkt) | Generic / LinkSlopeToSurface | — |
| [LinkSlopeToSurface_V4 - nut DD.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V4%20-%20nut%20DD.pkt) | Generic / LinkSlopeToSurface | T03 |
| [LinkSlopeToSurface_V4.pkt](./0.%20BIM/0.CacHinhCoBan/Generic/LinkSlopeToSurface/LinkSlopeToSurface_V4.pkt) | Generic / LinkSlopeToSurface | T03 |
| [1.HINHVUONG_V1.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/1.HINHVUONG_V1.pkt) | HinhVuong | — |
| [1.HINHVUONG_V3.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/1.HINHVUONG_V3.pkt) | HinhVuong | — |
| [HINHTHANG_V4.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/HINHTHANG_V4.pkt) | HinhVuong | — |
| [HINHTHANG_V5 - VAN DINH.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/HINHTHANG_V5%20-%20VAN%20DINH.pkt) | HinhVuong | T04 |
| [HINHTHANG_V5.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/HINHTHANG_V5.pkt) | HinhVuong | T04 |
| [HINHTHANG_V5_ro da_HoDH.pkt](./0.%20BIM/0.CacHinhCoBan/HinhVuong/HINHTHANG_V5_ro%20da_HoDH.pkt) | HinhVuong | — |
| [LINK_Grade_to Surface_V1.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V1.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V2.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V2.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V3.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V3.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V4.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V4.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V5.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V5.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V6.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V6.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to Surface_V7.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to%20Surface_V7.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V8.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V8.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V9.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V9.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V10.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V10.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V11.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V11.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V12.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V12.pkt) | LINK_Grade_to Surface | — |
| [LINK_Grade_to_Surface_V13.pkt](./0.%20BIM/0.CacHinhCoBan/LINK_Grade_to%20Surface/LINK_Grade_to_Surface_V13.pkt) | LINK_Grade_to Surface | — |

### G02. Bảng mã tiêu chuẩn T27

[0.Code standard](./0.%20BIM/0.Code%20standard/) · 0 PKT · [Mở bảng mã T27](./0.%20BIM/0.Code%20standard/1.Code%20T27.csv)

### G03. Tổ hợp cấu kiện

[18. ToHop](./0.%20BIM/18.%20ToHop/) · 5 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [DapCatK90.pkt](./0.%20BIM/18.%20ToHop/DapCatK90.pkt) | — | — |
| [TaluyCKKhongcheCotCD_V1.pkt](./0.%20BIM/18.%20ToHop/TaluyCKKhongcheCotCD_V1.pkt) | — | — |
| [TaluyCKKhongcheCotCD_V2.pkt](./0.%20BIM/18.%20ToHop/TaluyCKKhongcheCotCD_V2.pkt) | — | — |
| [TaluyCKKhongcheCotCD_V3.pkt](./0.%20BIM/18.%20ToHop/TaluyCKKhongcheCotCD_V3.pkt) | — | — |
| [TaluyCKKhongcheCotCD_V4.pkt](./0.%20BIM/18.%20ToHop/TaluyCKKhongcheCotCD_V4.pkt) | — | — |

### G04. Mẫu Ngọc Hồi

[10.NgocHoi](./0.%20BIM/10.NgocHoi/) · 7 PKT

| Tệp PKT | Thư mục con | Nhãn và lưu ý |
|:---|:---|:---|
| [4. GoPhanCachBT.pkt](./0.%20BIM/10.NgocHoi/4.%20GoPhanCachBT.pkt) | — | — |
| [8.GoChongCay.pkt](./0.%20BIM/10.NgocHoi/8.GoChongCay.pkt) | — | — |
| [9.ThanhPC.pkt](./0.%20BIM/10.NgocHoi/9.ThanhPC.pkt) | — | — |
| [10.CongHop.pkt](./0.%20BIM/10.NgocHoi/10.CongHop.pkt) | — | — |
| [11.LangBTXM.pkt](./0.%20BIM/10.NgocHoi/11.LangBTXM.pkt) | — | — |
| [12.GoChanBT_N1N3.pkt](./0.%20BIM/10.NgocHoi/12.GoChanBT_N1N3.pkt) | — | — |
| [GoBeTong_V1.pkt](./0.%20BIM/10.NgocHoi/GoBeTong_V1.pkt) | — | — |

[Về mục lục](#thư-viện-mẫu-mặt-cắt-ngang-đường-điển-hình)
