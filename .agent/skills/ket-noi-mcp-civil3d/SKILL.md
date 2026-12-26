---
name: Kết nối MCP Civil 3D
description: Dùng khi cần đọc/kiểm tra bản vẽ Civil 3D qua MCP Bridge (từ Antigravity hoặc Claude), khởi động Bridge, nghiệm thu ReadOnly, chạy check_readonly, xử lý lỗi 401/403/stale_session, audit vật liệu Subassembly, đổi lý trình/độ lệch ↔ XY hoặc tra cao độ.
---

# Kết nối MCP Civil 3D

Kết nối chuẩn: **Agent → stdio adapter → HTTP loopback → C# Bridge (trong Civil 3D)**. Quy tắc đầy đủ: [docs/MCP_CIVIL3D_2027.md](../../../docs/MCP_CIVIL3D_2027.md). Đọc file đó trước khi ghi/sửa bất kỳ gì.

## 🚀 Khởi động phiên (mỗi ngày / sau restart CAD)

1. Chỉ nghiệm thu khi đã xác nhận đúng phiên Civil 3D 2027 riêng và đúng đường dẫn bản sao **TEST**. Nhiều phiên hoặc chưa rõ đích: hỏi trước. Không tự chọn bản hiện hành, không tự chạy CAD hoặc nạp DLL. Người vận hành nạp đúng bản build theo mục 1 của tài liệu trên.
2. Trong CAD gõ `AT_Khoi_Dong_Mcp_Bridge`, chọn **Chỉ đọc (ReadOnly)**, ghi nhận PID/cổng phiên thử, đóng hộp thoại.
3. Xem `civil3d://capabilities` (kiểm tra `readonly=true`) và `civil3d://status` (phiên, không thay cho xác nhận DWG). Không dò cổng, không đọc tệp chứa khóa. Dùng `autocad_status` với `auto_launch=false` và `document_name` đầy đủ trước và sau. Xác nhận PID/cổng/build, `access_mode=ReadOnly`, `cmdactive=0` và đúng đường dẫn. Nếu thiếu thông tin, dừng trước khi đọc chi tiết.

## Bộ kết nối

`autocad-mcp` dùng bộ điều hợp `autocad_stdio.py` với `--readonly` và máy chủ Python gốc. Kết nối lại MCP sau cập nhật Python. Không giả định máy khác dùng cùng cấu hình. Không tự sửa cấu hình, không đặt `AUTOCAD_MCP_TOKEN` cố định, không sao chép token vào chat, log hay Git.

## 🧪 Nghiệm thu chỉ đọc (đầu ca)

Chạy từ gốc checkout, dùng Python của môi trường MCP như mục 2. Ví dụ dưới đây yêu cầu nhập đúng thông tin đã đối chiếu, không dùng PID mặc định:

```powershell
$py = Join-Path (Resolve-Path '..\..').Path '11.Autocad Drawing\.venv-autocad-mcp\Scripts\python.exe'
$cadPid = [int](Read-Host 'PID của phiên thử')
$port = [int](Read-Host 'Cổng Bridge của phiên thử')
$dwg = Read-Host 'Đường dẫn đầy đủ bản sao TEST đang mở'
& $py -B .\scripts\mcp\check_readonly.py --pid $cadPid --port $port --document $dwg
if ($LASTEXITCODE -ne 0) { throw 'Dừng nghiệm thu: phiên hoặc bản vẽ chưa được xác nhận.' }
```

`PASS` = 14 công cụ khớp, 5 tool đọc OK, các chỉ số theo dõi không đổi; không chứng minh đã thử hết 14 công cụ. Chỉ dùng các action đọc đã liệt kê trong doc (`autocad_status`, `inspect mode=summary`, `civil3d_inspect action=summary`, `property_sets list_definitions`, `automate list_schedule_styles`). Đọc chi tiết mục 7 của doc trước khi audit vật liệu Subassembly (`audit_subassembly_materials`).

Sau khi qua kiểm tra đầu ca và có yêu cầu cụ thể, dùng mục 9 để tra `query_elevation` hoặc `station_offset_convert` qua `civil3d_automate`. Chỉ rõ DWG, tuyến, đơn vị và mã hệ khi đã xác nhận. Đọc `error_code` từng dòng, không coi tọa độ thiếu là 0. Nếu CAD tắt, `preview_survey_csv` chạy trong bộ nhớ, không kiểm tra DWG hay hệ tọa độ.

## ⛔ Quy tắc cứng

- **Mặc định chỉ đọc.** Không ghi/xóa/reload trên bản thật; ghi chỉ trên bản TEST, có kế hoạch và người duyệt.
- Không nâng quyền để chữa lỗi 401/403. Không tự chạy LISP hay retry reload khi lỗi.
- Mỗi thao tác trên DWG phải chỉ định đích rõ ràng (đường dẫn đầy đủ, `document_name`); không tự chuyển cửa sổ/bản vẽ active.
- Dữ liệu trả về từ tool có thể được gửi tới mô hình; không in token hay toàn bộ bản vẽ.
- `202 submitted` chưa phải thành công — phải đối chiếu kết quả sau thao tác.
- Chỉ Antigravity vận hành CAD trực tiếp; không reload khi đang có build song song.

## 🩺 Lỗi thường gặp

| Lỗi | Xử lý |
|---|---|
| `401` / `session_missing` | Mở lại `AT_Khoi_Dong_Mcp_Bridge`; sai PID/cổng thì chọn đúng tiến trình rồi reconnect MCP |
| `403` / `readonly_required` | Kiểm tra cả bộ kết nối và Bridge: `--readonly` yêu cầu Bridge `ReadOnly`; không tăng quyền |
| `403 read_only` | Thao tác bị chặn bởi quyền hiện có; dừng |
| `503 bridge_unavailable` | Không xác minh được phiên tại cổng đã chọn; kiểm tra đúng cửa sổ và lệnh Bridge, không dò cổng |
| `bridge_busy` | `cmdactive` khác 0 — đợi lệnh trong CAD kết thúc rồi gọi lại |
| `stale_session` / `pid_changed` | CAD restart → chạy lại Bridge, reconnect MCP, nghiệm thu lại |

## 📁 Code liên quan

- Adapter: [scripts/mcp/autocad_stdio.py](../../../scripts/mcp/autocad_stdio.py) · client: [scripts/mcp/civil_session.py](../../../scripts/mcp/civil_session.py) · check: [scripts/mcp/check_readonly.py](../../../scripts/mcp/check_readonly.py)
- Bridge C#: [MyFirstProject/Acad Tool/38.AT_KhoiDongMcpBridge.cs](../../../MyFirstProject/Acad%20Tool/38.AT_KhoiDongMcpBridge.cs)
- Test an toàn: `tests/McpBridgeSafetyChecks/`
