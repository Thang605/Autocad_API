---
name: dongdien-tracdoc-outlet
description: >-
  Use when updating DongDien Civil 3D longitudinal profiles from new outlet,
  KMZ/XLSX, bridge, or route inputs. Apply the copy-first, Bridge ReadOnly
  baseline, alignment/profile/surface verification, Outlet-to-station mapping,
  approved annotation-only or native-pipe workflow, Save As RESULT, reopen,
  and post-write audit procedure.
---

# DongDien: trắc dọc và Outlet

## Quy trình bắt buộc

1. Xác nhận tuyến và phạm vi. Nếu người dùng chọn T1/T2/T3 thì không tự thêm
   tuyến 4A/4B. Xác nhận bản DWG nền và tạo bản sao riêng có timestamp/RESULT.
2. Chụp hash bản gốc và bản sao. Không mở đồng thời bản gốc và bản sao nếu có
   nguy cơ nhầm tài liệu active.
3. Khởi động Bridge ở ReadOnly. Đối soát PID, port, build, `cmdactive=0`,
   `document_id`, `revision`, full path và bản vẽ active. Dừng nếu sai đích,
   Bridge bận, hoặc quyền chưa đúng.
4. Đọc đúng Alignment thiết kế, Profile đường đỏ, ProfileView, Surface,
   SampleLineGroup và PipeNetwork. Không tự chọn Alignment khi có nhiều ứng viên.
5. Xác định hệ tọa độ từ DWG/Map Settings trước khi chuyển Outlet lon/lat sang
   tọa độ phẳng. Không đặt Outlet theo phép chiếu đoán nếu chưa khớp với tim tuyến.
6. Dùng truy vấn station/offset/profile elevation chỉ đọc để lập bảng Outlet:
   tên, tọa độ phẳng, lý trình, offset, cao độ đường đỏ, cọc gần nhất và cảnh báo
   ngoài vùng Surface.
7. Phân biệt rõ:
   - polyline/text CAD chỉ là trình bày;
   - PipeNetwork/Pipe/Structure mới là đối tượng Civil 3D native.
   Không dùng lệnh chỉnh đáy Pipe khi PipeNetwork đang bằng 0.
8. Với phương án annotation-only, chỉ tạo marker và MText trên bản sao; không
   tạo PipeNetwork, không sửa PVI/Alignment/Profile/Surface.
9. Chỉ chuyển FullAccess trên bản sao sau khi người dùng duyệt phương án ghi.
   Mỗi nhóm ghi là một giao dịch; giữ `undo_recorded` và `operation_id`.
10. Save As tên mới `*_RESULT_A.dwg`; không ghi đè bản gốc hoặc bản sao nền.
11. Mở lại RESULT trong Civil 3D. Kiểm tra active path, số entity, layer marker,
    số Circle/MText, Alignment/Profile/ProfileView, PipeNetwork/Pipe/Structure,
    revision và hash trên đĩa.
12. Chỉ báo hoàn tất khi mọi deliverable có bằng chứng tệp thực tế và hậu kiểm.
    Khi `/goal` được dùng, tiếp tục audit cho đến khi đủ bằng chứng.

## Phương án A mặc định

- Đánh dấu Outlet bằng Circle + MText trên layer dự án đã xác nhận.
- Ghi rõ `PKm`, offset, cao độ đường đỏ và cảnh báo `CẦN KIỂM TRA PHẠM VI`.
- Đánh dấu cầu theo lý trình/tim cầu được xác nhận từ bản vẽ hoặc thuyết minh;
  không lấy Outlet lệch tim làm tim cầu.
- Không tạo cống native nếu người dùng chưa duyệt Part Family/Part Size,
  Structure và invert đầu/cuối.

## Bằng chứng tối thiểu khi bàn giao

- Link tới từng `*_RESULT_A.dwg`.
- Hash SHA-256 từng tệp; nếu tệp đang bị khóa thì ghi rõ chưa hash được và
  kiểm tra lại sau khi đóng tài liệu.
- Bảng station/offset/cao độ của Outlet.
- Số marker/chú thích đọc lại từ RESULT.
- Xác nhận `pipe_network_count`, `pipe_count`, `structure_count` phù hợp với
  phương án (0 nếu annotation-only).
