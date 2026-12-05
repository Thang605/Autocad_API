# Bàn giao trợ lý AI và MCP Civil 3D — 05/12/2026

## Phạm vi và trạng thái

Triển khai theo bản bàn giao trong chat “Triển khai trợ lý AI và MCP Civil 3D”: tab chat tiếng Việt, điều phối ngoài CAD, MCP riêng, nhận ngữ cảnh, workflow có duyệt/đọc lại, nền tảng thư viện cấu hình được.

Đã có mã chạy và kiểm thử xuyên suốt với bridge/provider giả lập. Chưa nghiệm thu AutoCAD/Civil 3D thật hoặc provider/model thật.

- Checkout: C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API_Codex.
- Nhánh: codex/work.
- Base commit: 24fbef2b77236619bbf6ab062a9915fab3aea552.
- Commit triển khai: xem commit chứa tài liệu này, tiêu đề “feat: add Civil 3D AI assistant and project MCP host”.
- Không merge master, push, reload, sửa Nodal hoặc gửi nhiệm vụ cho Antigravity.
- Checkout master được kiểm tra chỉ đọc; thay đổi cer.log có sẵn được giữ nguyên.

## Mã thay đổi

| Vị trí | Nội dung |
|---|---|
| Assistant/Core/ | Cấu hình, discovery, HTTP bridge/provider, tool engine, workflow, plan/journal/readback, tìm tài liệu |
| Assistant/Host/ | Executable --assistant/--mcp, SDK stdio, tool schema, giao thức UI và vòng đời tiến trình |
| MyFirstProject/Assistant/ | Tab WinForms, tiến trình nền, hội thoại, bảng PVI, nút duyệt/hủy/đối soát, persistence |
| MyFirstProject/Commands/CT/CauHinhTroLyAI/ | Lệnh/Form cấu hình scaffold bằng NewCommand.ps1, options/service/layout/settings |
| MyFirstProject/Shared/Civil/AssistantProfileService.cs | Đọc/dịch Profile FG theo Handle, transaction và validation |
| MyFirstProject/Acad Tool/38.AT_McpBridge_AssistantContext.cs | Ngữ cảnh lựa chọn/đơn vị/quan hệ, adapter ba route |
| 38.AT_KhoiDongMcpBridge.cs | Đăng ký route mới vào hàng đợi và ràng buộc đúng bản vẽ |
| 38.AT_McpBridge_SafetyAndDispatch.cs | Health thêm started_utc và assistant_api |
| Shared/Mcp/McpBridgePolicy.cs | Phân loại quyền ba route mới |
| Menu form/ToolPaletteLoader.cs, ToolPaletteDataReader.cs | Tab Trợ lý AI và mục cấu hình |
| Extensions/Civil3DToolsExtensionApplication.cs | Dọn tiến trình trợ lý khi terminate |
| MyFirstProject.csproj, BuildProject.ps1 | Link DTO cấu hình, metadata vị trí host, build gói host ngoài CAD |
| tests/AssistantChecks/, tests/AssistantUiChecks/ | Test core, HTTP, MCP, executable, UI thực |
| tests/McpBridgeSafetyChecks/Program.cs | Bốn kiểm tra phân quyền route mới |

Không đổi Autodesk HintPath, tên lệnh cũ hoặc chuyển cấu trúc legacy. File mới đều dưới 400 dòng.

## Build

Lệnh: powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1

Kết quả: **0 warning, 0 error**. Build host và plugin thành công.

Artifact kiểm tra:

- Plugin: C:\CadBuild\Autocad2026_API\worktrees\Autocad 2026_API_Codex\MyFirstProject\bin\Debug\Civil3D_Tools_qrq2sps0g0m.dll.
- Bản tên cố định Civil3D_Tools.dll cùng thư mục.
- Gói host: AssistantHost\Civil3D.Assistant.Host.exe cùng thư mục plugin.
- Log cục bộ: .codex-tmp/assistant-build-final.log (không commit artifact/log).

## Kiểm thử

| Bộ kiểm tra | Kết quả thực tế |
|---|---|
| AssistantChecks, gồm apphost build ra | **80 PASS**, không CAD/provider thật |
| McpBridgeSafetyChecks | **355 PASS, 0 FAIL** |
| PaletteChecks | **26 PASS**, WPF control thật ngoài CAD |
| AssistantUiChecks | PASS: WinForms thật, hàng PVI, gates duyệt/busy, nút ≥40 px, UseMnemonic=false, render 440/320 px |
| git diff --check | PASS |

Điểm đã kiểm tra: token không xuất trong response; stale PID/build/start bị loại; thiếu API key và endpoint không an toàn bị chặn; preview không ghi; chưa duyệt không ghi; revision/session thay đổi bị chặn; một plan không chạy hai lần; mất phản hồi sau commit đối soát không retry; pending journal sống qua restart; thay đổi ngoài khoảng PVI gây verification_failed; Data Reference bị từ chối; AI không thể tự gọi apply; initialize/list/call MCP thật; UI stdio → hai tiến trình → HTTP provider/bridge giả lập → đọc lại, đóng tiến trình sạch. Kiểm tra cả đường dẫn có dấu cách, &, Unicode.

Log cục bộ: .codex-tmp/assistant-checks-final.log, assistant-ui-final.log, assistant-bridge-regression.log, assistant-palette-regression.log. Ảnh đã xem: .codex-tmp/assistant-ui/chat.png, plan.png, narrow.png. Các log/ảnh tạm không commit.

## Dùng thử sau khi tích hợp

Theo [hướng dẫn](../../Assistant/README.md). Mở CT_Cau_Hinh_Tro_Ly_AI, đặt endpoint/model/tên biến API key, bật bridge, chọn bản vẽ và tab Trợ lý AI. Cấu hình chưa có model/key thì báo rõ; không gọi API thật trong test.

## Ca nghiệm thu dành Antigravity

1. Review commit riêng trên base nêu trên, đặc biệt menu registration vì master có các lệnh khác mới hơn. Không ghi đè master bằng checkout Codex.
2. Build tại checkout Antigravity sau tích hợp, nạp đúng DLL theo quy trình của Antigravity. Kiểm tra tab AI chỉ có một bản sau hot reload, tiến trình cũ đóng.
3. Hai phiên Civil 3D: palette phải chọn đúng PID. Hai DWG có cùng Handle: chat giữ document ID ban đầu; đóng DWG phải lỗi, không nhảy sang bản khác.
4. PickFirst nhiều loại đối tượng; đổi DWG active; INSUNITS chưa đặt; hệ tọa độ được gán/chưa gán; Profile EG/FG; Corridor baseline tuyến/FeatureLine. So sánh ngữ cảnh với UI CAD.
5. Trên bản vẽ thử: FG có PVI trong/ngoài khoảng, dốc và đường cong đứng. Preview đối chiếu tất cả before/after; Bỏ kế hoạch không đổi DWG; Duyệt dịch đúng delta, không thêm/xóa PVI. Corridor liên quan có thể cần Rebuild thủ công.
6. Sửa bản vẽ giữa preview và duyệt phải trả stale_revision; xóa Profile, đổi layer khóa, Profile Data Reference, bridge ReadOnly phải từ chối không ghi.
7. Kiểm tra Undo thực tế sau thành công, kể cả trường hợp bridge báo undo_recorded=false. Không suy ra khả năng Undo chỉ từ kết quả test giả lập.
8. Ngắt kết nối trước/sau commit, bấm Dừng, đóng palette, khởi động lại host: kiểm tra operation_id, recent_operations, journal và đối soát; không được ghi delta hai lần.
9. Cấu hình một provider/model/key thật do người dùng chọn, thử câu tiếng Việt thiếu/thừa tham số và model trả lỗi. Không dùng dữ liệu sản xuất trước khi các ca an toàn đạt.
10. Kiểm tra DPI 125/150/200%, dock 320 px, gõ Ctrl+Enter, dùng bàn phím, đóng/mở cấu hình và thư viện TXT/MD/CSV thật.

## Rủi ro/giới hạn còn lại

- API Civil/selection/docking/Undo chỉ được compile với DLL Autodesk trên máy, chưa chạy live.
- Chỉ mở workflow ghi Profile FG; các nhóm khác hiện đọc. Không có cam kết bao phủ toàn Civil 3D.
- Hệ tọa độ và một số quan hệ được đọc có điều kiện theo API; dữ liệu thiếu có cảnh báo.
- Kết quả kiểm chứng PVI không thay thế việc đánh giá thiết kế/cập nhật Corridor.
- Journal của phiên CAD cũ không thể truy hồi sau host restart; phải kiểm tra DWG thủ công trước khi giải phóng chặn ghi.
- Library chỉ đọc các định dạng text được nêu; chưa có bộ tiêu chuẩn của người dùng.
