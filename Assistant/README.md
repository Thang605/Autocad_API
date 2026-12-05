# Trợ lý AI và MCP Civil 3D

Bản triển khai cung cấp tab **Trợ lý AI** cạnh tab Commands, bộ điều phối AI ngoài tiến trình CAD và MCP server stdio của dự án. Có luồng thực thi hoàn chỉnh cho dịch cao độ Profile FG: đọc ngữ cảnh → lập kế hoạch → duyệt → ghi → đọc lại mọi PVI.

## Phạm vi hiện có

| Nhóm | Chức năng |
|---|---|
| Kết nối | Dò session trong LocalAppData; đối chiếu PID còn sống, port, build ID, thời điểm khởi động và phiên bản API. UI chỉ kết nối PID Civil 3D đang chứa palette. Client MCP ngoài phải chỉ định PID nếu nhiều phiên. |
| Ngữ cảnh | Lựa chọn PickFirst hiện hành, đơn vị chèn, đơn vị Civil/hệ tọa độ nếu API host cung cấp, quan hệ tuyến–Profile, Surface–Profile và Corridor–baseline. Trả cảnh báo và cờ giới hạn thay vì bịa dữ liệu. |
| AI | HTTP Chat Completions tương thích OpenAI với function calling thật; model/endpoint do người dùng chọn. Quản lý nhiều bước, kết quả công cụ, giới hạn bước, lịch sử phiên và hủy. Không có router từ khóa giả làm AI. |
| Xem trước/ghi | Profile FG nội bộ theo Handle; delta và khoảng raw station tùy chọn; bảng từng PVI trước/sau; duyệt thủ công. Không sửa Profile EG/Data Reference, không tự Rebuild Corridor. |
| Kiểm chứng | Giữ document ID/revision, mã thao tác duy nhất, đọc lại cả PVI trong/ngoài phạm vi, so sánh station/elevation với sai số 1e-6. Hiển thị cờ Undo do bridge trả. |
| Mất phản hồi | Lưu journal cục bộ trước khi gửi; hỏi journal bridge, không tự retry ghi. Lịch sử thao tác gần nhất được đưa lại vào ngữ cảnh sau kết nối. |
| Thư viện | Tìm UTF-8 TXT/Markdown/CSV trong các thư mục cấu hình; nguồn và số dòng, tìm tiếng Việt có/không dấu. Không quét toàn ổ, không đi theo reparse point, không khẳng định hiệu lực tiêu chuẩn. |

Các công cụ đọc tận dụng bridge hiện có: kiểm kê Alignment/Surface/Profile/Corridor/Parcel/Pipe/Cogo/Assembly, kiểm tra Surface/Corridor lỗi thời, Property Set và Schedule Table. Adapter giới hạn 30 kết quả mỗi nhóm cho công cụ inspect; bridge legacy vẫn có thể quét nhiều đối tượng trước khi trả kết quả. Dùng bộ lọc tên/loại cho bản vẽ lớn.

## Build và gói chạy

Tại root checkout:

~~~powershell
powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1
~~~

Script build/đóng gói host trước, rồi build plugin. Các Autodesk Reference/HintPath không đổi. DLL Autodesk vẫn lấy từ AutoCAD/Civil 3D 2027 trên máy này; không suy ra phiên bản host từ tên thư mục 2026.

Output Codex:

- Plugin: C:\CadBuild\Autocad2026_API\worktrees\Autocad 2026_API_Codex\MyFirstProject\bin\Debug\
- Host: cùng thư mục trên, dưới AssistantHost\Civil3D.Assistant.Host.exe.
- Host cần .NET 10 runtime. Các thư viện MCP chỉ nằm ở host, không được nạp vào tiến trình AutoCAD.
- Khi shadow copy chỉ mang DLL, metadata build chỉ về host gốc. Khi đóng gói sang máy khác, giữ thư mục AssistantHost cạnh DLL hoặc đặt đường dẫn host trong Form cấu hình.

Build chỉ tạo artifact cục bộ. Không tự nạp DLL, đổi cấu hình MCP toàn cục, push hay tích hợp vào master.

## Thiết lập và sử dụng

Sau khi người phụ trách tích hợp/nạp plugin vào Civil 3D:

1. Bật bridge bằng AT_Khoi_Dong_Mcp_Bridge. Có thể dùng ReadOnly để tra cứu, SafeWrite cho quy trình Profile. Trợ lý không tự nâng quyền bridge.
2. Mở lệnh **CT_Cau_Hinh_Tro_Ly_AI**, hoặc nút **Cấu hình** trong tab Trợ lý AI.
3. Nhập endpoint đầy đủ, ví dụ endpoint kết thúc bằng /v1/chat/completions, và model hỗ trợ tool calling. Endpoint từ xa phải dùng HTTPS; HTTP chỉ cho loopback.
4. Chỉ nhập **tên biến môi trường** chứa API key, mặc định CIVIL3D_AI_API_KEY. Không nhập khóa vào endpoint/ô tên biến/file cấu hình. Khóa phải có trong môi trường mà Civil 3D kế thừa; nếu mới đặt biến User, khởi động lại Civil 3D để nhận biến.
5. Thêm thư mục tài liệu, mỗi dòng một thư mục, nếu cần. Có thể để trống endpoint để chỉ dùng kết nối/ngữ cảnh.
6. Chọn bản vẽ muốn làm việc, bấm **Kết nối lại**. Phiên chat giữ bản vẽ này khi người dùng chuyển tab DWG. Bấm **Ngữ cảnh** để đọc lựa chọn hiện tại.
7. Ví dụ: “Đọc thông tin Profile đang chọn, cho tôi kế hoạch nâng 0,25 đơn vị trong khoảng lý trình 100 đến 300.” AI phải hỏi thêm khi thiếu dữ liệu; raw station được dùng trong công cụ.
8. Kiểm tra tên Profile, Handle, revision và bảng trước/sau, rồi chọn **Duyệt thay đổi**. **Bỏ kế hoạch** không ghi.
9. Xem status=verified và thông tin Undo trong kết quả. Khi mất phản hồi dùng **Đối soát** với operation_id. Bấm Dừng chỉ hủy chờ; không phải hoàn tác một transaction đã commit.

Gửi chat sẽ gửi ngữ cảnh bản vẽ và dữ liệu công cụ liên quan tới nhà cung cấp AI đã cấu hình. Đọc ngữ cảnh/đối soát đơn thuần không gọi nhà cung cấp AI.

Cấu hình lưu tại %LOCALAPPDATA%\Civil3D_Tools_AI\settings.json, không lưu API key. Journal trợ lý ở thư mục operations bên cạnh, chứa snapshot PVI và mã thao tác, không chứa pairing token. Lịch sử chat hiển thị được giữ trong phiên plugin, có giới hạn bộ nhớ.

Nếu journal thuộc phiên CAD đã đóng/khởi động lại, không thể lấy journal trong RAM của phiên cũ. Trợ lý giữ trạng thái chưa rõ và chặn ghi tiếp. Người phụ trách phải kiểm tra DWG thực tế, ghi nhận kết quả rồi lưu trữ riêng bản ghi operations đó trước khi tiếp tục; không xóa bản ghi chỉ để tự động chạy lại.

## MCP cho client bên ngoài

Chạy cùng executable với đối số --mcp. stdout chỉ dành cho JSON-RPC; SDK MCP chính thức xử lý initialize, tools/list, tools/call, notification và cancellation.

Ví dụ cấu hình cho client dùng JSON:

~~~json
{
  "mcpServers": {
    "civil3d-project": {
      "command": "C:\\CadBuild\\Autocad2026_API\\worktrees\\Autocad 2026_API_Codex\\MyFirstProject\\bin\\Debug\\AssistantHost\\Civil3D.Assistant.Host.exe",
      "args": ["--mcp"]
    }
  }
}
~~~

Đây là ví dụ cấu hình, không được tự cài vào Codex/Nodal hay Antigravity. Nếu client bọc lệnh qua shell, dùng cách gọi executable có hỗ trợ đường dẫn chứa khoảng trắng của client đó.

| Công cụ | Tác dụng |
|---|---|
| civil_connect | Chọn PID và tên bản vẽ chính xác, nhận context và thao tác đang chờ |
| civil_context | Đọc ngữ cảnh và lịch sử thao tác gần nhất |
| civil_inspect | Kiểm kê Civil có lọc và phân trang |
| civil_profile | Đọc đầy đủ PVI của Profile theo Handle |
| civil_surface_check | Chỉ kiểm tra Surface/Corridor |
| civil_property_sets | Chỉ đọc definition/value/style/table |
| civil_plan_profile_shift | Tạo kế hoạch dịch PVI, chưa ghi |
| civil_apply_plan | Ghi sau khi người dùng đã duyệt plan_id và approved=true, rồi đọc lại |
| civil_reconcile | Đối soát operation_id, không chạy lại ghi |
| library_search | Tra cứu tài liệu được cấu hình |

Trong bảng chat tích hợp, AI không được cấp civil_apply_plan hoặc civil_connect; phía ứng dụng giữ quyền chọn phiên và duyệt kế hoạch. Client MCP bên ngoài phải thực hiện xác nhận người dùng trước khi gọi civil_apply_plan. Không có công cụ arbitrary C#/LISP/reload trong server này.

Bridge thêm ba POST route:

- /assistant/context: chỉ đọc.
- /assistant/profile: chỉ đọc, nhận handle.
- /assistant/profile-shift: ghi, bắt buộc expected_document_id, expected_revision, operation_id; nhận handle, delta, start/end. Không chấp nhận dry_run giả. Đi qua token, policy, queue, main-thread dispatch, DocumentLock và journal hiện có.

## Kiểm thử tái lập

Chạy tuần tự từ root checkout; không build song song trong cùng checkout:

~~~powershell
dotnet run --project tests/AssistantChecks/AssistantChecks.csproj -c Debug -- 'C:\CadBuild\Autocad2026_API\worktrees\Autocad 2026_API_Codex\MyFirstProject\bin\Debug\AssistantHost\Civil3D.Assistant.Host.exe'
dotnet run --project tests/AssistantUiChecks/AssistantUiChecks.csproj -c Debug -- .codex-tmp/assistant-ui
dotnet run --project tests/McpBridgeSafetyChecks/McpBridgeSafetyChecks.csproj -c Release
dotnet run --project tests/PaletteChecks/PaletteChecks.csproj -c Release
~~~

AssistantChecks dùng bridge HTTP và nhà cung cấp AI giả lập, nhưng chạy SDK MCP, HTTP client, bộ điều phối và executable thật. Tham số executable tùy chọn kiểm tra cả gói host build ra, với đường dẫn cấu hình có khoảng trắng, &, Unicode. Không dùng DWG, API key hay provider thật.

AssistantUiChecks khởi tạo WinForms control thật ngoài CAD, render các ảnh chat/plan/narrow và kiểm tra trạng thái duyệt/busy. Đây không phải bằng chứng dock/pick/Undo đã chạy đúng trong AutoCAD.

## Giới hạn và nghiệm thu host

- Chưa kiểm thử provider trả phí hoặc model thật; cần endpoint/model/key do người dùng chọn.
- Chưa nạp DLL hoặc chạy CAD thật. Antigravity phụ trách phần này theo AGENTS.md.
- Quy trình ghi hoàn chỉnh hiện là dịch Profile FG; các thao tác tạo Alignment/Corridor, chỉnh SampleLine, gắn Property Set, xuất PDF và arbitrary code chưa được mở cho AI.
- Không tự thay đổi hệ tọa độ/đơn vị, Rebuild Corridor, lưu DWG hay thực hiện Undo.
- API host không cung cấp hệ tọa độ hoặc quan hệ Surface/FeatureLine sẽ có null/cảnh báo; không suy diễn thành quan hệ chắc chắn.
- Thư viện chưa đọc PDF/DOCX/OCR, chưa có bộ tiêu chuẩn đã xác thực.
- Endpoint provider chưa hỗ trợ streaming token; UI báo tiến độ theo bước/công cụ.

Nguồn hợp đồng: [MCP C# SDK v1.4.2](https://github.com/modelcontextprotocol/csharp-sdk/tree/v1.4.2), [hướng dẫn tool calling](https://developers.openai.com/api/docs/guides/function-calling/). Bridge HTTP riêng được bọc bằng MCP chuẩn; không đồng nhất HTTP route với giao thức MCP.
