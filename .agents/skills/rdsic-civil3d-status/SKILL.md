---
name: rdsic-civil3d-status
description: Dùng khi người dùng muốn kiểm tra kết nối RDSIC Civil 3D trong Antigravity, backend file_ipc, worker, pending, different_build hoặc gặp lỗi systemArguments thiếu operation, không can thiệp DWG.
---

# RDSIC Civil 3D — kiểm tra độc lập V2

**Câu gọi:** “Dùng skill rdsic-civil3d-status kiểm tra kết nối Civil 3D.”

Dùng [script V2](scripts/check_status.py) **một lần** thay vì tự gửi tham số qua bộ chuyển tiếp MCP. Đây là phiên MCP stdio độc lập dùng Python của RDSIC 3.2.0 trên Windows. Kết quả không xác nhận phiên MCP tích hợp của Antigravity, đúng ứng dụng Civil 3D, đúng DWG hoặc quyền ghi. Không cần mở thêm CAD hay bản vẽ.

## Chạy kiểm tra

Trong PowerShell, chạy từ thư mục chứa SKILL.md. Nếu dùng vị trí khác, thay đường dẫn Python bằng đường dẫn tuyệt đối của môi trường `.venv` RDSIC đã xác nhận. Không chạy Python mặc định hoặc dùng Bridge C# `autocad-mcp` thay thế.

```powershell
$py = 'D:\RDSIC_MCP\civil3d\.venv\Scripts\python.exe'
if (-not (Test-Path -LiteralPath $py -PathType Leaf)) { throw 'Không thấy Python RDSIC' }
& $py -I -B -X utf8 .\scripts\check_status.py
$exitCode = $LASTEXITCODE
```

Máy chủ con có tên nội bộ `autocad-mcp`. Script ép `file_ipc`, tắt `AUTO_BOOTSTRAP` và `AUTOLOAD` riêng cho tiến trình con. Nó dùng thư mục IPC mặc định của RDSIC, không đọc cấu hình cá nhân. Nếu ứng dụng dùng thư mục IPC khác, không quy kết kết quả cho hàng đợi của ứng dụng đó. Khóa đồng bộ IPC tạm có thể được tạo, không phải khóa DWG.

Sau khi kiểm tra lược đồ, script chỉ gọi `system` với `operation=runtime`, sau đó `operation=worker`, `data.action=observe` nếu backend và bản nạp phù hợp. Giới hạn chờ 25 giây, không thử lại. Không truyền thêm đối số. Không gọi `status`, `health`, `get_backend` hoặc `init`: các thao tác đó có thể khởi tạo worker khi tự khởi động bật.

## Đọc một dòng JSON, kể cả khi mã thoát khác 0

| Kết quả | Cách báo |
|---|---|
| `0` / `observed` | Có tín hiệu rảnh gần đây, không thấy yêu cầu chờ hay chuyển giao và bản kiểm định khớp. Không phải xác nhận vận hành bản vẽ. |
| `1` / `warning` | Quan sát được hàng đợi nhưng có cảnh báo. Liệt kê từng dấu hiệu và dừng. |
| `2` / `blocked`, không có JSON hoặc lỗi | Báo bước `stage` và mã `error` nếu có; trường `null` là chưa xác minh. Không coi thiếu dữ liệu là hàng đợi trống. |

- `runtime_ok` cho biết máy chủ độc lập phản hồi. `backend_env` là yêu cầu cấu hình; chỉ `backend=file_ipc` sau `observe` mới xác nhận nhận diện backend. `tools` chỉ đếm tên công cụ.
- `worker=absent`: không thấy tín hiệu hợp lệ, không suy ra CAD đã đóng. `idle_recent=true` yêu cầu `idle` và tín hiệu từ 0 đến 2 giây. Không khởi động hoặc gia hạn worker.
- `pending=true` hoặc `handoff=true`: có yêu cầu chưa đối soát hoặc chuyển giao chưa xác minh. Dừng, không xác nhận, hủy, xóa khóa hay gửi lại, kể cả khi đã có biên nhận.
- `build_match` so bản nạp với bản trên đĩa. `qualification=different_build` nghĩa là khác bản đã kiểm định; `unqualified` là thiếu bằng chứng kiểm định. Hai phép so sánh này độc lập.
- `missing_operation`, `no_cad_window`, `NATIVE_BACKEND_REQUIRED`, `DESKTOP_BUSY_OTHER_CLIENT`, `timeout`: giữ nguyên trạng thái, không tự khắc phục hay đổi sang `ezdxf`.

**Báo bằng tiếng Việt:** nguồn phiên độc lập và thời điểm → máy chủ → backend → worker → yêu cầu chờ và chuyển giao → kiểm định → giới hạn. Chỉ dùng bản tóm tắt đã lọc, không in nhật ký thô, chứng từ IPC, mã phiên hay dữ liệu bản vẽ. Không sửa cấu hình, đổi quyền, chạy COM/LISP, mở, chuyển, sửa, lưu, đóng hoặc xóa DWG. Nếu người dùng cần kiểm tra riêng kênh tích hợp Antigravity, nêu rõ giới hạn của phép thử này.
