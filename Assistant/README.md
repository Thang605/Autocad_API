# Trợ lý AI trong Civil 3D (bản cũ, không còn đóng gói)

> **Cách dùng hiện tại:** nhập yêu cầu trực tiếp trong Antigravity. Trong Civil 3D, chạy `AT_Khoi_Dong_Mcp_Bridge`, chọn **Chỉ đọc (ReadOnly)** và đóng hộp thoại. Xem [hướng dẫn MCP](../docs/MCP_CIVIL3D_2027.md). Không cần chạy Assistant Host hay Antigravity CLI. Các hướng dẫn bên dưới chỉ mô tả bản cũ, không áp dụng cho plugin hiện tại.

## Ghi chú lịch sử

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

## Antigravity – Đăng nhập Google (Windows)

- Dùng CLI Windows chính thức tại `%LOCALAPPDATA%\agy\bin\agy.exe`. Cài theo [hướng dẫn của Google](https://antigravity.google/docs/getting-started). Không cần đưa CLI vào PATH. Plugin gọi `agy login --status`, `agy login` và `agy acp`, không đọc kho thông tin đăng nhập.
- Nạp bản plugin mới khi phù hợp, mở `CT_Cau_Hinh_Tro_Ly_AI` → **Giao thức** → **Antigravity – Đăng nhập Google** → **Kiểm tra đăng nhập**. Chỉ bấm **Đăng nhập Google** nếu chưa đăng nhập. Chọn **Lưu và mở trợ lý**. Để trống Assistant Host để dùng bản đóng gói cùng plugin. Chọn lại giao thức cũ nếu muốn dùng API; không tự chuyển sang API trả phí khi CLI lỗi.
- Bật `AT_Khoi_Dong_Mcp_Bridge` ở **ReadOnly** để thử, chọn đúng bản vẽ rồi **Kết nối lại**. Hỏi “Đang chọn những đối tượng nào?” hoặc chọn một Profile rồi hỏi “Đọc Profile đang chọn, cho biết số PVI, không chỉnh sửa”. Khi CLI hỏi dùng công cụ, kiểm tra tên trước khi cho phép **một lần**. Đây không phải là nút **Duyệt thay đổi**. Chỉ duyệt ghi sau khi kiểm tra bảng xem trước và quyền Bridge cho phép. **Dừng** không phải Undo.
- Model và mức suy luận do CLI chọn, không lấy từ cấu hình HTTP. **Chờ AI** tính cả thời gian chờ cấp quyền; **Số bước tối đa** giới hạn số lần gọi công cụ Civil 3D mỗi lượt, không phải hạn mức tài khoản. Thao tác gửi chat/giọng nói gửi nội dung, ngữ cảnh và dữ liệu công cụ tới Antigravity; áp dụng hạn mức, xử lý dữ liệu và lịch sử phiên của CLI. Không gửi dữ liệu chưa được phép chia sẻ.
- ACP chạy theo từng phiên, dùng MCP `civil3d_preview` qua stdio và đường ống cục bộ của người dùng. Công cụ ghi và chọn phiên không được công bố hoặc chấp nhận qua đầu nối này. Không dùng `--dangerously-skip-permissions`, không thay đổi cấu hình MCP toàn máy. Quy tắc quyền và công cụ đã được cho phép ở CLI là phạm vi độc lập; không cấp quyền tự động cho máy chủ khác có thể ghi bản vẽ.
- Kiểm thử mặc định: `dotnet run --project tests/AssistantChecks/AssistantChecks.csproj -c Debug` (ACP giả lập). Kiểm tra có dùng hạn mức, chỉ khi được phép: thêm `-- --real-acp <đường-dẫn-host>` cho một tin nhắn thật hoặc `-- --real-acp-profile <đường-dẫn-host>` để tự xác nhận đọc Profile giả qua terminal. Không mở DWG thật.

### Dừng và theo dõi lượt Antigravity

Dòng trạng thái hiển thị thời gian cả lượt và thời gian công cụ đang chạy. Lịch sử lưu thời lượng từng kết quả. Khi cần xác nhận công cụ đọc/xem trước, chọn **Cho phép cả phiên** (ghi nhớ trong phiên hiện tại để không hỏi lặp lại), **Cho phép một lần** hoặc **Từ chối** ngay trên bảng; đây không phải thao tác duyệt ghi bản vẽ. Quy trình vẽ/vẽ lại trắc dọc tuyến dùng `civil_profile_catalog` đọc chuẩn style, Band Set, khung mẫu, cong nằm (cọc phân giác `P`), mặt TIN và nhóm cọc trước khi lập bảng xem trước bằng `civil_plan_profile_redraw`. **Dừng** cũng dùng được khi chờ xác nhận. Nếu Host vẫn chưa phản hồi sau khoảng 2 giây kể từ khi bấm Dừng hoặc quá hạn chờ ACP, bảng ngắt phiên cũ; kiểm tra bản vẽ hiện hành trước khi gửi yêu cầu tiếp theo. Trợ lý không tự gửi lại câu hỏi hoặc thao tác ghi. Nếu đã duyệt ghi, dùng **Đối soát** trước khi làm tiếp; Dừng không hoàn tác bản vẽ.

Khi Host đang được sử dụng, `BuildProject.ps1 -SideBySide` tạo thư mục riêng chứa DLL và `AssistantHost`, không thay đích nạp lại mặc định. Giữ nguyên cả thư mục và để trống ô **Assistant Host** để dùng bản đi kèm.

## Thiết lập và sử dụng với API

Sau khi người phụ trách tích hợp/nạp plugin vào Civil 3D:

1. Bật bridge bằng AT_Khoi_Dong_Mcp_Bridge. Có thể dùng ReadOnly để tra cứu, SafeWrite cho quy trình Profile. Trợ lý không tự nâng quyền bridge.
2. Mở lệnh **CT_Cau_Hinh_Tro_Ly_AI**, hoặc nút **Cấu hình** trong tab Trợ lý AI.
3. Nhập endpoint đầy đủ, ví dụ endpoint kết thúc bằng /v1/chat/completions, và model hỗ trợ tool calling. Endpoint từ xa phải dùng HTTPS; HTTP chỉ cho loopback.
4. Chỉ nhập **tên biến môi trường** chứa API key, mặc định CIVIL3D_AI_API_KEY. Không nhập khóa vào endpoint/ô tên biến/file cấu hình. Host ưu tiên biến Process; khi không có thì đọc biến User Windows, kể cả khi Civil 3D đã mở trước lúc lưu khóa. Chọn mức suy luận nhà cung cấp hỗ trợ; Auto không gửi tham số, Max gửi reasoning_effort=max. Thời gian chờ AI mặc định 300 giây, điều chỉnh được trong Form.
5. Thêm thư mục tài liệu, mỗi dòng một thư mục, nếu cần. Có thể để trống endpoint để chỉ dùng kết nối/ngữ cảnh.
6. Chọn bản vẽ muốn làm việc, bấm **Kết nối lại**. Phiên chat giữ bản vẽ này khi người dùng chuyển tab DWG. Bấm **Ngữ cảnh** để đọc lựa chọn hiện tại.
7. Ví dụ: “Đọc thông tin Profile đang chọn, cho tôi kế hoạch nâng 0,25 đơn vị trong khoảng lý trình 100 đến 300.” AI phải hỏi thêm khi thiếu dữ liệu; raw station được dùng trong công cụ.
8. Kiểm tra tên Profile, Handle, revision và bảng trước/sau, rồi chọn **Duyệt thay đổi**. **Bỏ kế hoạch** không ghi.
9. Xem status=verified và thông tin Undo trong kết quả. Khi mất phản hồi dùng **Đối soát** với operation_id. Bấm Dừng chỉ hủy chờ; không phải hoàn tác một transaction đã commit.

Gửi chat sẽ gửi ngữ cảnh bản vẽ và dữ liệu công cụ liên quan tới nhà cung cấp AI đã cấu hình. Đọc ngữ cảnh/đối soát đơn thuần không gọi nhà cung cấp AI.

Cấu hình lưu tại %LOCALAPPDATA%\Civil3D_Tools_AI\settings.json, không lưu API key. Journal trợ lý ở thư mục operations bên cạnh, chứa snapshot PVI và mã thao tác, không chứa pairing token. Lịch sử chat hiển thị được giữ trong phiên plugin, có giới hạn bộ nhớ.

### Đổi nhanh mức suy luận

Mở **AT_Show_Palette** rồi chọn tab **Trợ lý AI**. Nút **Suy luận: Trung bình ▾** cho phép chọn Trung bình (`medium`), Cao (`high`), Rất cao (`xhigh`) hoặc Tối đa (`max`). Cấu hình mới mặc định Trung bình để ưu tiên tốc độ; các cấu hình cũ có giá trị rõ ràng vẫn được giữ. Đổi mức không đổi model, endpoint, API key hay giọng nói.

Lựa chọn được lưu và áp dụng từ câu hỏi gõ/giọng nói kế tiếp, giữ nguyên hội thoại và kết nối hiện tại. Nút khóa trong lúc xử lý hoặc chờ duyệt kế hoạch. Khi cần Auto, Minimal hoặc Low, dùng **Cấu hình**; mức này vẫn hiển thị đúng trên nút. Nếu nhà cung cấp không hỗ trợ mức đã chọn, lỗi được hiển thị và không tự đổi sang mô hình khác.

Nút mới cần DLL và AssistantHost được build cùng phiên bản. Khi nạp thủ công vào phiên Civil 3D mới, dùng **NETLOAD** chọn `Civil3D_Tools.dll` trong thư mục output Codex ở trên, rồi **AT_Show_Palette**. Bật **AT_Khoi_Dong_Mcp_Bridge** nếu trợ lý chưa kết nối. Không nạp chồng DLL vào phiên đang có kế hoạch chưa duyệt.

Nếu journal thuộc phiên CAD đã đóng/khởi động lại, không thể lấy journal trong RAM của phiên cũ. Trợ lý giữ trạng thái chưa rõ và chặn ghi tiếp. Người phụ trách phải kiểm tra DWG thực tế, ghi nhận kết quả rồi lưu trữ riêng bản ghi operations đó trước khi tiếp tục; không xóa bản ghi chỉ để tự động chạy lại.

## Voice tiếng Việt

Đã thêm **Nói → Nói xong → nhận văn bản → AI → đọc trả lời**. Đây là thoại theo lượt, không phải cuộc gọi liên tục/full duplex. Micro chỉ mở sau khi bấm Nói và kết nối bridge thành công; tự kết thúc sau 30 giây (cấu hình 3–60 giây). Dừng hủy thu âm hoặc ngắt đọc. Ngắt giọng đọc không làm mất kế hoạch đang chờ duyệt. Kế hoạch vẫn cần nút Duyệt thay đổi; lời nói không tự cấp quyền ghi.

Cài bộ chạy cục bộ, không cần tài khoản dịch vụ âm thanh:

~~~powershell
powershell -ExecutionPolicy Bypass -NoProfile -File .\Assistant\Install-VietnameseVoice.ps1
~~~

Sau đó bật voice và đọc trả lời trong Form cấu hình. Bộ cài lấy Whisper.cpp 1.8.3, model đa ngôn ngữ large-v3-turbo Q5 và Piper Windows với model tiếng Việt vais1000 tương thích (ghim phiên bản). Binaries/model ở LocalAppData, kiểm tra SHA-256, không nằm trong Git. Giấy phép và thẻ model ở thư mục licenses của gói cài. Chỉ host ngoài CAD dùng NAudio; plugin không nạp thư viện âm thanh vào AutoCAD.

Âm thanh được xử lý cục bộ và xóa khỏi thư mục tạm sau mỗi lượt khi host kết thúc bình thường; host bị cưỡng bức dừng có thể để lại thư mục tạm. Chỉ văn bản nhận dạng và ngữ cảnh được gửi tới nhà cung cấp AI. Dùng micro/loa mặc định của Windows. Không thay đổi ngôn ngữ Windows và không tự thu âm khi mở palette.

Đã thử tổng hợp rồi nhận dạng lại câu tiếng Việt bằng engine thật, không mở micro/loa. Còn nhầm thuật ngữ như “trắc dọc” thành “chắc dọc”; mẫu tổng hợp có sai số từ 16,7% khi bỏ dấu và dấu câu. Đây không phải đánh giá giọng nói thực hoặc cam kết độ chính xác. Kiểm tra lời nhận dạng và bảng PVI trước khi duyệt; cần nghiệm thu với micro thật và giọng người dùng.

Kiểm tra riêng (mặc định không chạy dịch vụ AI thật hoặc mở thiết bị âm thanh):

~~~powershell
dotnet run --project tests/AssistantChecks/AssistantChecks.csproj -c Debug -- --voice-smoke
# Chỉ chạy khi được phép gọi 9Router thật; CAD luôn là fixture riêng:
dotnet run --project tests/AssistantChecks/AssistantChecks.csproj -c Debug -- --real-provider 'C:\CadBuild\Autocad2026_API\worktrees\Autocad 2026_API_Codex\MyFirstProject\bin\Debug\AssistantHost\Civil3D.Assistant.Host.exe'
~~~

Nguồn: [Whisper models](https://github.com/ggml-org/whisper.cpp/blob/master/models/README.md), [Piper Windows](https://github.com/rhasspy/piper/releases/tag/2023.11.14-2), [model tiếng Việt tương thích](https://huggingface.co/rhasspy/piper-voices/blob/v1.0.0/vi/vi_VN/vais1000/medium/MODEL_CARD).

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
| civil_plan_alignment | Xem trước tim tuyến gồm các đoạn thẳng qua 2–256 điểm WCS |
| civil_plan_crossing_road | Xem trước tim tuyến nhánh theo lý trình trên tuyến chính, góc ngược chiều kim đồng hồ và chiều dài hai phía |
| civil_plan_intersection | Tìm giao điểm của hai tim tuyến, duyệt để mở Create Intersection. Chọn giao điểm và tuyến chính trong CAD, hoàn tất rồi bấm Đối soát. |
| civil_apply_plan | Ghi sau khi người dùng đã duyệt plan_id và approved=true, rồi đọc lại |
| civil_reconcile | Đối soát operation_id, không chạy lại ghi |
| library_search | Tra cứu tài liệu được cấu hình |

Trong bảng chat tích hợp, AI không được cấp civil_apply_plan hoặc civil_connect; phía ứng dụng giữ quyền chọn phiên và duyệt kế hoạch. Client MCP bên ngoài phải thực hiện xác nhận người dùng trước khi gọi civil_apply_plan. Không có công cụ arbitrary C#/LISP/reload trong server này.

Các route POST cho trợ lý gồm ba route hình học `/assistant/road-preview`, `/assistant/road-apply`, `/assistant/road-read` và các route sau:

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

- Đã kiểm thử 9Router thật với dữ liệu CAD giả lập: combo Civil3D-Premium-Max, provider báo model gpt-6.2-astra, ba lượt inference có reasoning_effort=max, xem trước không ghi, duyệt ghi một lần và đọc lại đủ ba PVI. Kiểm chứng được tham số gửi tới 9Router, không đo được mức tính toán suy luận bên trong upstream. Chưa ép lỗi để nghiệm thu từng model dự phòng.
- Chưa nạp DLL hoặc chạy CAD thật. Antigravity phụ trách phần này theo AGENTS.md.
- Quy trình ghi hoàn chỉnh hiện là dịch Profile FG; các thao tác tạo Alignment/Corridor, chỉnh SampleLine, gắn Property Set, xuất PDF và arbitrary code chưa được mở cho AI.
- Không tự thay đổi hệ tọa độ/đơn vị, Rebuild Corridor, lưu DWG hay thực hiện Undo.
- API host không cung cấp hệ tọa độ hoặc quan hệ Surface/FeatureLine sẽ có null/cảnh báo; không suy diễn thành quan hệ chắc chắn.
- Thư viện chưa đọc PDF/DOCX/OCR, chưa có bộ tiêu chuẩn đã xác thực.
- Endpoint provider chưa hỗ trợ streaming token; UI báo tiến độ theo bước/công cụ.

Nguồn hợp đồng: [MCP C# SDK v1.4.2](https://github.com/modelcontextprotocol/csharp-sdk/tree/v1.4.2), [hướng dẫn tool calling](https://developers.openai.com/api/docs/guides/function-calling/). Bridge HTTP riêng được bọc bằng MCP chuẩn; không đồng nhất HTTP route với giao thức MCP.
