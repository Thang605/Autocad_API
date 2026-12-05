# Bàn giao voice tiếng Việt và 9Router Max

## Phạm vi

Base: `8727f14` trên `codex/work`. Tiếp nối assistant/MCP đã có. Chỉ sửa checkout Codex; không push, merge, nạp DLL hoặc thao tác DWG thật.

- Provider: thêm mức suy luận và thời gian chờ; gửi `stream=false` để 9Router trả JSON thuần (lượt thử đầu thiếu cờ này nhận JSON kèm dữ liệu khác). Đọc khóa từ User environment khi tiến trình CAD chưa kế thừa biến mới.
- Voice: Whisper.cpp ngoài CAD nhận dạng tiếng Việt, Piper đọc tiếng Việt, NAudio chỉ nằm trong Assistant Host. Nút Nói/Nói xong, trạng thái thu/nhận dạng/đọc, Dừng, cấu hình thư mục/giai đoạn thu/đọc trả lời. Không tự mở micro; lời nói đi qua Conversation và cơ chế duyệt hiện có.
- Hủy khi đang đọc giữ lại preview; hủy thu âm không gửi transcript. Thu âm giới hạn thời gian, chặn mẫu quá ngắn/yên lặng; đây không phải VAD đủ để bảo đảm không bao giờ nhận nhầm tiếng ồn. Các child process có timeout, bị hủy cùng lượt; WAV/transcript tạm được xóa khi kết thúc bình thường.

## Máy hiện tại

- `%LOCALAPPDATA%\Civil3D_Tools_AI\settings.json`: endpoint 9Router `/v1/chat/completions`, combo `Civil3D-Premium-Max`, `ReasoningEffort=max`, timeout 300 giây, voice bật, đọc trả lời bật, thu tối đa 30 giây.
- Khóa ở biến User `CIVIL3D_AI_API_KEY`; không có khóa trong Git hoặc file settings.
- Gói cục bộ ở `%LOCALAPPDATA%\Civil3D_Tools_AI\voice`. Whisper.cpp 1.8.3, multilingual large-v3-turbo Q5, Piper 2023.11.14-2 + vais1000 v1.0.0. Installer ghim hash runtime/model/config, lưu giấy phép và manifest.
- Combo ưu tiên Astra 6.2, Astra 6, Sol 6.2. Không đổi provider hiện có hay tắt yêu cầu API key.

## Kiểm chứng

- BuildProject.ps1: build sạch, 0 warning/0 error.
- AssistantChecks: 92 checks gồm provider, Max, MCP/process thật với fixture, luồng voice giả lập và duyệt/hủy. Không gọi CAD thật.
- Voice smoke: 4 kiểm tra dùng Whisper/Piper thật với âm thanh tổng hợp; không mở micro/loa. Phát hiện giọng đọc và nhận dạng còn nhầm “trắc dọc” thành “chắc dọc”; WER mẫu 16,7% khi bỏ dấu/dấu câu. Tiêu chí smoke là giữ ý chính và WER không quá 25%; kiểm tra khớp chính xác thuật ngữ trước đó không đạt. Chưa nghiệm thu độ chính xác cho giọng người dùng, số liệu, dấu tiếng Việt hoặc môi trường ồn.
- RealProviderChecks: 3 lượt gọi 9Router thật; response báo `gpt-6.2-astra`; mỗi request gửi Max, model không có tool apply. Preview không ghi; duyệt ghi fixture một lần, đọc lại đủ 3 PVI, delta 0.5 chính xác, child host đóng sạch. Không đưa dữ liệu DWG thật cho provider. Không suy ra khả năng điều khiển toàn bộ Civil 3D từ phép thử này.
- AssistantUiChecks: control WinForms thực, 440/320px; trạng thái thu âm vẫn bấm Nói xong được; đang nhận dạng/chờ duyệt chặn lượt voice mới. Ảnh trong `.codex-tmp/voice-ui`, không commit ảnh/log/binaries.

## Việc Antigravity cần nghiệm thu

1. Review diff/commit; tích hợp vào master, build và nạp bằng quy trình của Antigravity. Codex chưa nạp live CAD.
2. Bridge đang chạy trước đây thiếu `started_utc` và `assistant_api`; nạp plugin mới rồi kiểm tra health/session đúng PID và bản vẽ.
3. Mở bảng trợ lý, bấm Nói; thử giọng thật, Nói xong, Dừng trong thu và trong đọc, micro bị chiếm/quyền bị tắt, đóng palette khi đang thu, đổi thiết bị mặc định và khởi động lại host.
4. Trên DWG thử: kiểm tra lời nhận dạng/số/đơn vị, preview, duyệt, đối soát, Undo thực tế và chuyển tab DWG. Không dùng voice để duyệt; mọi thay đổi vẫn cần nút duyệt rõ ràng.
5. Cần cải thiện chất lượng giọng đọc/thuật ngữ nếu người dùng thấy chưa đạt. Hiện là voice theo lượt, chưa có tự phát hiện hết câu, full duplex hoặc tự nghe liên tục.
