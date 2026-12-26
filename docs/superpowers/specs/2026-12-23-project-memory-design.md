# Project Memory & Handoff Generator — Design

## Mục tiêu
Tạo công cụ PowerShell chỉ-đọc để ghi lại trạng thái dự án AutoCAD/Civil 3D và sinh ngữ cảnh có thể dùng cho lần làm việc sau.

## Phạm vi
- Đọc Git local: HEAD, commit count, commit gần nhất, branch tracking, remote và working tree.
- Đọc danh sách tài liệu dự án được chọn và số dòng/kích thước.
- Phân loại thay đổi `modified`, `deleted`, `untracked`.
- Xuất một báo cáo Markdown dễ đọc và một tệp JSON máy đọc được.
- Hỗ trợ `-Root` và `-OutputDirectory` để chạy ở checkout khác.

## Không thuộc phạm vi
- Không commit, push, checkout, reset, restore hoặc xóa file.
- Không build, reload DLL, kết nối AutoCAD/Civil 3D hay đọc token/credential.
- Không coi thay đổi working tree là lịch sử Git chính thức.

## Đầu ra
- `PROJECT_MEMORY.md`: báo cáo ổn định, có thể commit vào repository.
- `handoffs/PROJECT_HANDOFF_yyyyMMdd-HHmmss.md`: snapshot bàn giao theo thời điểm.
- `project-memory.json`: dữ liệu có cấu trúc để công cụ khác đọc.

## Tiêu chí đạt
- Chạy được trên Windows PowerShell 5.1.
- Không lỗi khi một tài liệu tùy chọn không tồn tại.
- Báo đúng số lượng trạng thái Git và hash/subject commit gần nhất.
- Báo rõ khi repository không sạch hoặc Git không khả dụng.
