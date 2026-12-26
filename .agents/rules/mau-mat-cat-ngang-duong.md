---
trigger: always_on
---

Khi thiết kế hoặc chỉnh sửa mặt cắt ngang đường điển hình (MCNĐH) trong dự án này, trừ khi người dùng chỉ định khác:

- Ưu tiên tra cứu thư viện mẫu `CAD file/0. BIM/` từ thư mục gốc dự án. Xem `CAD file/TRA_CUU_MAT_CAT_NGANG.md` để tìm nhóm cấu kiện, kể cả Subassembly Civil 3D (.pkt) dùng cho Assembly/Corridor.
- Mẫu chỉ để tham khảo. Đối chiếu bề rộng, độ dốc, kết cấu và các điểm nối với yêu cầu của từng tuyến; không mặc định thông số mẫu đã được duyệt. Nếu dùng mẫu, nêu đường dẫn mẫu đã chọn.
- Giữ nguyên thư viện. Nếu cần hiệu chỉnh, làm trên bản sao riêng cho hồ sơ, không ghi đè tệp mẫu.
- Với cắt ngang đại diện, phân biệt bản vẽ trình bày với Assembly dùng cho Corridor. Kiểm tra các trường hợp đào, đắp và nửa đào nửa đắp theo phạm vi được giao; ghi thông số trong bảng không thay thế hình học. Dùng kỹ năng `civil3d-cat-ngang-dai-dien` cho phần việc tương ứng.
