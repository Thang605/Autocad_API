---
trigger: always_on
---

# Lưu trữ dữ liệu dự án

Khi tìm, tạo hoặc tổ chức hồ sơ, đọc [bảng tra thư mục](../../docs/LUU_TRU_DU_LIEU.md) từ gốc kho `docs/LUU_TRU_DU_LIEU.md`. Quy tắc này không cấp quyền ghi.

1. **Chọn nguồn trước.** Xác định công trình, tuyến/hạng mục, tệp nguồn, mẫu và đích. Ưu tiên chỉ định của người dùng và quy trình chuyên môn. Kiểm tra đường dẫn thật trong đúng checkout. Nếu có nhiều nguồn hợp lệ, nêu các lựa chọn và hỏi trước khi ghi; không tự chọn theo ngày sửa, tên “chốt”, số phiên bản hay bản vẽ đang mở.
2. **Bảo vệ bản gốc.** Chỉ đọc đầu vào, thư viện mẫu, bản đã chốt và gói đã giao. Làm trên bản sao mới. Không tự xóa, di chuyển, đổi tên, gộp hay ghi đè dữ liệu cũ. Kiểm tra Xref và Data Shortcuts trước khi sao chép DWG; nếu chưa xác định được nguồn liên kết, dừng thao tác ghi liên quan. Không sửa XML hoặc xóa tệp khóa để xử lý lỗi.
3. **Chọn đích theo công trình.** Mặc định dùng `output/<MaDuAn>/<nhóm 01–10>/` theo bảng tra, chỉ tạo phần cần dùng. Không đặt kết quả rời ở gốc kho hoặc gốc `output/`. Giữ tên bắt buộc của công cụ/skill; nếu không có, dùng `<HangMuc>_<NoiDung>_R01`, tăng `R02`, `R03`… khi trùng. Tách bản thử vào `_TEST/` trong nhóm; chỉ đưa bản đã kiểm tra vào `09_Ho_so_ban_giao/` khi được yêu cầu bàn giao.
4. **Tránh chọn nhầm.** `output/DongDien/02_Tai_lieu_dau_vao/` là nguồn NTD mặc định của Đồng Điền. Không dùng lẫn `DongDien_codex`, `TEST`, thư mục lưu trữ hoặc worktree khác. `output/` có cả dữ liệu gốc và mẫu Excel, không phải vùng được phép dọn dù Git bỏ qua.
5. **Sau khi ghi**, kiểm tra đúng tệp tại đích, báo nguồn/mẫu, liên kết kết quả, phiên bản, trạng thái thử hay bàn giao và phần chưa kiểm chứng. Yêu cầu chỉ xem xét không cho phép sửa hồ sơ.
