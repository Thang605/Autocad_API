---
name: civil3d-cat-ngang-dai-dien
description: >-
  Use when the user requests cắt ngang đại diện đường (CNĐD, MCNĐH), bản vẽ A3 theo mẫu, bổ sung nền đào/đắp hoặc Assembly Civil 3D có ConditionalCutOrFill hay ConditionalHorizontalTarget. Không dùng cho trắc ngang chi tiết theo cọc.
---

# Cắt ngang đại diện đường

## Overview — phạm vi
Tách bản in khỏi mô hình tính toán. Chỉ làm phần được yêu cầu. “Tham khảo” là đọc mẫu và đề xuất, không cho phép sửa hồ sơ.

## Dependencies — công cụ
Theo `cad-mcad` và `civil3d-patterns` khi thao tác DWG. Dùng `civil3d-subassembly-pkt` nếu cần tạo cấu kiện; dùng `civil3d-corridor-nut-giao` nếu được giao xử lý nút. Không thay Section View liên kết bằng hình tĩnh.

## Quick Start — ví dụ
“Lập một tờ A3 đào và đắp theo mẫu”: xác định mẫu, số liệu tuyến và bố cục; làm phần A. Không sửa Corridor.

## Workflow — quy trình
Xác định đúng tệp, phiên bản, đơn vị, chiều tuyến và phần được phép ghi. Phân biệt mẫu trình bày với nguồn thiết kế. Làm trên bản sao; thiếu mẫu hoặc dữ liệu quyết định hình học thì hỏi trước khi thay thế.

### A. Bản vẽ trình bày
1. Đọc Layout, vùng in, viewport, tỷ lệ, khung tên và Xref. Đối chiếu hình học với số liệu hồ sơ; không chép tên công trình, người ký, chữ ký, vật liệu hoặc thông số chưa xác nhận từ mẫu.
2. Khi dùng bố cục Đồng Điền đã thống nhất: A3 ngang 420 × 297 mm, khung T27 dưới; nền đào trên 1:50, nền đắp dưới trái 1:100; áo đường 1:10 và rãnh 1:20 bên phải. Đây là ví dụ theo hồ sơ, không phải chuẩn bắt buộc cho tuyến khác.
3. Tạo kích thước CAD đo được, khóa tỷ lệ viewport, in Layout 1:1. Không đưa sơ đồ nhánh Conditional lên tờ hồ sơ. Mở lại DWG, kiểm tra khung và phụ thuộc ngoài; đối chiếu PDF một trang với hình học, tỷ lệ, dấu tiếng Việt, chữ chồng và nét bị cắt. Nêu phần chỉ minh họa.

### B. Assembly và Corridor
1. Xét trái/phải theo chiều tăng lý trình tại mép lề; kiểm tra thêm mép ngoài rãnh nếu có. Thiếu địa hình hoặc đổi dấu qua rãnh: đánh dấu cần rà soát, không tự nối mái.
2. Khi cần tự chuyển đào/đắp, dùng `ConditionalCutOrFill` riêng từng bên. Gán đúng mặt tự nhiên của tuyến cho điều kiện và mái. Bên đào nối rãnh nếu thiết kế yêu cầu, rồi mái đào; bên đắp nối mái đắp.
3. Khi có đường khống chế chờ khép, dùng `ConditionalHorizontalTarget` theo từng bên. Với quy ước dừng khi gặp đường chờ, đặt nhánh đào/đắp dưới `Target Not Found`. Thử cả gặp và không gặp. Không tự đặt ranh nút; đường chờ tạm phải ghi rõ và kiểm tra lại khi đổi tim, địa hình hoặc tần suất.
4. Rebuild, lưu, mở lại. Kiểm tra từng Region, target, nhánh thực sinh và điểm cuối mái so với địa hình. Tách vị trí chờ có chủ ý khỏi mái chưa khép; báo tuyến, lý trình, bên và nguyên nhân đã kiểm chứng.

## Common Mistakes — lỗi cần tránh
- Không so trực tiếp Z tương đối của `StationOffsetElevationToBaseline` với cao độ tuyệt đối. Dùng `XYZ.Z` cho cao độ thực, hoặc so các độ chênh cùng mốc.
- Không coi trạng thái đã cập nhật là bằng chứng mái đã khép hoặc hồ sơ đủ điều kiện bóc khối lượng.
