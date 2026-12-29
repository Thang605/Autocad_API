# Antigravity ↔ Civil 3D 2027: vận hành MCP an toàn

Dùng cửa sổ chat **Antigravity** để gửi yêu cầu trực tiếp qua `autocad-mcp` đến MCP Bridge. Plugin không còn tab Trợ lý AI, lệnh cấu hình trợ lý hay tiến trình Assistant Host. Không cần cài Antigravity CLI hoặc nhập khóa API vào Civil 3D. Nếu đang dùng bản cũ, bắt đầu phiên Civil 3D mới và chỉ nạp bản DLL mới để tránh giữ lại lệnh đã đăng ký.

Khi gặp `403 readonly_required`, bộ kết nối đang yêu cầu chỉ đọc nhưng Bridge không ở `ReadOnly`. Chọn **Chỉ đọc** trong `AT_Khoi_Dong_Mcp_Bridge` ở đúng phiên và đóng hộp thoại. Chế độ này chỉ cho phép đọc; muốn ghi cần duyệt riêng phạm vi trên bản thử và thực hiện quy trình ở mục 4.

## 1. Đầu ca: chỉ đọc

1. Chạy Civil 3D 2027 với cùng tài khoản Windows chạy Antigravity. Khi nghiệm thu, dùng **phiên riêng chỉ mở bản sao TEST**. Không chuyển bản vẽ, sửa đối tượng hoặc chạy song song một lệnh khác trong lúc kiểm thử.
2. Trong phiên thử, dùng `NETLOAD` cho DLL vừa build (xem [BuildProject.ps1](../BuildProject.ps1) và đường dẫn trong `last_dll.txt`). Nếu đã nạp bản khác, ưu tiên mở phiên thử mới thay vì nạp chồng vào phiên sản xuất. Không đổi `SECURELOAD`.
3. Gõ `AT_Khoi_Dong_Mcp_Bridge`, xác nhận **Chỉ đọc (ReadOnly)**, cổng, trạng thái, sau đó đóng hộp thoại để trả CAD về trạng thái rảnh. Mỗi tiến trình một cổng. Bản mới khởi tạo ReadOnly, bật yêu cầu xác nhận phá hủy và chỉ kế thừa cổng đang dùng khi thay assembly trong cùng AppDomain. Luôn kiểm tra lại sau restart/reload.
4. Chọn đúng PID theo tiêu đề cửa sổ. Kiểm thử từ gốc kho, thay PID và tên bằng **bản thử đã mở**. Với nhiều bản cùng tên, chỉ định đường dẫn tuyệt đối. Script không cần sửa cấu hình Antigravity.
5. Nếu có nhiều phiên hoặc nhiều DWG và đích chưa rõ, đối chiếu PID/cổng, quyền và danh sách bản vẽ đang mở. Chỉ nêu các tên cần thiết để người dùng chọn. Sau khi xác nhận, dùng đường dẫn đầy đủ cho `--document` và `document_name`; không chuyển cửa sổ thay người dùng. Nếu phiên hoặc đích thay đổi, dừng và xác minh lại.
6. Trước khi đọc chi tiết, kiểm tra bộ kết nối dùng `--readonly`, Bridge báo `ReadOnly`, CAD rảnh và phiên xác thực đúng PID/cổng/build/thời điểm. Nếu thiếu điều kiện, báo bước bị chặn; không nâng quyền để xử lý lỗi 401, không yêu cầu gửi token qua chat. Khi nghiệm thu kích hoạt trong Antigravity, gọi thêm `autocad_status` ngay từ Antigravity với `auto_launch=false` và đúng `document_name`; so khớp với phiên đã kiểm tra bằng script.

```powershell
Get-Process acad | Select-Object Id, MainWindowTitle
$py = 'C:\Dropbox\0.AI AGENT\11.Autocad Drawing\.venv-autocad-mcp\Scripts\python.exe'
& $py -B .\scripts\mcp\check_readonly.py --pid 12345 --port 18888 --document 'TEST_MCP.dwg'
```

[check_readonly.py](../scripts/mcp/check_readonly.py) yêu cầu Bridge ReadOnly, `cmdactive=0`, PID và tên đích. Nó tạo một MCP client/server stdio riêng, đối chiếu 14 tên công cụ, gọi 5 công cụ theo bảng bên dưới và kiểm tra lại trạng thái. Dừng nếu sai đích, sai quyền hoặc đổi phiên. Không in token hay nội dung DWG. `PASS` chỉ cho biết các chỉ số đã đối chiếu không đổi; không chứng minh mọi đối tượng giống nhau từng byte.

| Công cụ | Đối số cho nghiệm thu | Endpoint |
|---|---|---|
| `autocad_status` | `auto_launch=false`, `document_name` trước và sau | GET `/status` |
| `autocad_inspect_drawing` | `mode=summary`, `max_entities=10` | POST `/bulk` |
| `civil3d_inspect` | `action=summary`, `summary_only=true` | POST `/civil` |
| `civil3d_property_sets` | `action=list_definitions` | POST `/propsets` |
| `civil3d_automate` | `action=list_schedule_styles` | POST `/civil` |

Chỉ các **action đã chọn** là đọc. Không thử chín công cụ còn lại trên DWG thật, kể cả xuất preview, zoom, LISP, quản lý tài liệu hoặc reload. Việc liệt kê được 14 công cụ không xác nhận kết nối tới CAD.

## 2. Kích hoạt riêng autocad-mcp trong Antigravity

Dùng Python 3.12 và môi trường `mcp` 1.30.0 hiện có (FastMCP). Cần máy chủ Python gốc trong thư mục `11.Autocad Drawing`; script trong kho là bộ điều hợp, không phải một bản sao server. Không chạy từ checkout không tin cậy. Khi thay phiên bản server bên ngoài, chạy lại bộ test vì bộ điều hợp thay hàm vận chuyển của module lúc khởi động.

Trong `%USERPROFILE%\.gemini\config\mcp_config.json`, giữ nguyên `command` trỏ tới Python của môi trường hiện có, giữ nguyên `env` và các server khác. Lưu lại riêng giá trị `args` cũ. Khi không còn công việc dùng cấu hình cũ, thay **chỉ `args` của `mcpServers.autocad-mcp`** bằng:

```json
[
  "-B",
  "C:/Dropbox/0.AI AGENT/6.C#/Autocad 2026_API/scripts/mcp/autocad_stdio.py",
  "--server",
  "C:/Dropbox/0.AI AGENT/11.Autocad Drawing/autocad_mcp_server.py",
  "--readonly"
]
```

Kết nối lại `autocad-mcp` để tiến trình stdio mới nhận cấu hình. Đặt `AUTOCAD_MCP_BRIDGE_URL` trong `env` nếu dùng cổng khác, chỉ dạng `http://127.0.0.1:18889`. Có thể ghim `AUTOCAD_MCP_PID` theo PID mong muốn. Không cấu hình `AUTOCAD_MCP_TOKEN` cố định. Không sao chép token từ CAD vào chat, log, Git, Dropbox, biến môi trường hoặc ảnh chụp.

- **Hoàn tác:** trả `args` về đúng giá trị đã lưu (trên máy hiện tại là mảng một phần tử đường dẫn server Python gốc), bỏ các biến tùy chỉnh vừa thêm và kết nối lại MCP. Dùng phiên CAD mới với DLL đã được duyệt trước đó nếu cần hoàn tác plugin. Không ghi đè DWG.
- **Giới hạn:** bộ điều hợp không mở CAD qua COM và không hỗ trợ `new`/`open` dựa trên COM; hãy mở sẵn bản thử. Không dùng `run_command_after_reload`. Các mô tả schema tĩnh cũ có thể mô tả hành vi của server gốc. Chỉnh trực tiếp `args` không thay đổi tiến trình đang chạy.

## 3. Kiến trúc và phân quyền

`Antigravity → stdio → autocad_stdio.py → logic 14 công cụ gốc → civil_session.py → HTTP loopback → C# Bridge → kiểm tra quyền → hàng đợi → CAD`. [Trợ lý trong Palette](../Assistant/Core/BridgeDiscovery.cs) có đường kết nối riêng; thay đổi stdio không cấu hình provider, model hay API key của trợ lý.

- [Bridge](../MyFirstProject/Acad%20Tool/38.AT_KhoiDongMcpBridge.cs) giữ cổng trước khi công bố phiên. [Chính sách phiên](../MyFirstProject/Shared/Mcp/McpBridgePolicy.cs) ghi nguyên tử vào `%LOCALAPPDATA%\Civil3D_Tools_MCP\bridge_session_<port>.json`. Khi dừng, chỉ xóa nếu listener còn giữ cổng và PID/cổng/build/thời điểm/token khớp. Mở lại lệnh Bridge trên DLL mới sẽ công bố lại phiên đang chạy, không thay token.
- `GET /health` công khai không trả khóa. [Client](../scripts/mcp/civil_session.py) chỉ dùng cổng đã chọn, so PID, cổng, `build_id`, `started_utc`, `access_mode`, không tự dò phiên khác. Tệp thiếu hoặc khác thông tin thì dừng. `GET /session` có xác thực trên DLL mới, không cần đọc bản vẽ. Với DLL cũ, kiểm tra tương thích dùng `/status` nên cần sẵn DWG thử. Token không được chuyển qua proxy hay redirect.
- Nếu khóa đổi trong cùng phiên, chỉ cho phép đọc lại một lần sau 401 khi có khóa khác. Không tự gửi lại ghi. Không hạ xuống COM/NETLOAD khi lỗi xác thực hay mất kết nối. Đổi PID phải xác nhận lại và khởi động lại MCP. Token bị mất không thể suy ra từ `/health`.
- `--readonly` buộc cả hai phía chỉ đọc. Dùng mặc định cho rà soát. `SafeWrite` chỉ dùng trên bản sao với phạm vi ghi được duyệt; `FullAccess` dành riêng cho phiên phát triển cách ly. Không tăng quyền để chữa 401. Đối với dự án thật, chỉ đọc các trường cần thiết; dữ liệu trả về từ tool có thể được gửi tới mô hình.

### Truy vấn chỉ đọc trong phiên phát triển

`audit_subassembly_materials` và `station_offset_convert` dùng `/civil` với khóa đọc trên đúng DWG. Chúng hỗ trợ hai cặp chế độ: bộ điều hợp `--readonly` + Bridge `ReadOnly` (mặc định), hoặc bộ điều hợp phát triển không có `--readonly` + Bridge `FullAccess` **trên phiên TEST cách ly đã duyệt** (mục 4). Không dùng `SafeWrite`, không tự đổi quyền và không trộn hai cấu hình. `check_readonly.py` vẫn chỉ nghiệm thu `ReadOnly`.

Dùng đúng DLL và bộ điều hợp mới. Đối chiếu PID, cổng, build, quyền, `cmdactive=0` và đường dẫn đầy đủ trước khi gọi. Không gửi tùy chọn ghi. Xác minh `read_only=true` trong kết quả và đối chiếu `document_id`, `revision`, số đối tượng trước/sau. `read_only` mô tả thao tác, không thay thế `access_mode` của phiên. Truy vấn không cấp quyền ghi hoặc reload.

## 4. Chu kỳ phát triển và reload trên bản thử

1. Chụp trạng thái đầu: PID/cổng/build/thời điểm, `full_path`, `document_id`, `revision`, số đối tượng và chỉ số nghiệp vụ liên quan. Chỉ định đích trong từng tool. Không dùng bản gốc làm mục tiêu ghi. Xác định trước kết quả dự kiến, cách phục hồi và người duyệt.
2. Sửa code trong đúng checkout, build và test lần lượt; không build đồng thời trong một checkout. Chỉ Antigravity vận hành CAD; không để Codex/agent khác reload đồng thời.

```powershell
powershell -ExecutionPolicy Bypass -NoProfile -File .\BuildProject.ps1
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
dotnet run --project .\tests\McpBridgeSafetyChecks\McpBridgeSafetyChecks.csproj -c Release --no-launch-profile
& $py -B .\tests\McpBridgeSafetyChecks\test_civil_session.py
```

3. Chỉ sau khi được duyệt, trên **phiên thử cách ly**, cho phép quy trình phát triển bằng cách bỏ `--readonly`, ghim PID thử, kết nối lại MCP, chọn FullAccess cho phiên thử và đóng hộp thoại. Gọi `autocad_build_and_reload` **không kèm lệnh**. Công cụ tự build lại, gửi một lần `/reload` và kiểm tra kết quả; không chạy song song với build thủ công. Không gọi reload trong bài kiểm tra chỉ đọc.
4. `202 submitted` chưa phải thành công. [Bộ điều hợp](../scripts/mcp/autocad_stdio.py) yêu cầu đúng PID/cổng, build và thời điểm mới, xác thực được phiên, tên assembly khớp DLL. Sau reload không chạy tiếp lệnh CAD, không dùng lại `document_id`, revision hay kế hoạch cũ. Trả hai phía về ReadOnly, chạy lại kiểm tra đầu ca. Nếu cần ghi, lập kế hoạch mới và duyệt riêng.
5. Khi đã được duyệt ghi trên TEST: chỉ định đích theo đường dẫn, dùng `expected_document_id`/`expected_revision` nếu action hỗ trợ; xem trước, đối chiếu sau ghi và kiểm tra thủ công các quan hệ phụ thuộc. Không tự động lưu hoặc chuyển kết quả lên hồ sơ gốc. Kết thúc bằng build, review diff và commit cục bộ chỉ các tệp yêu cầu, không push tự động.

## 5. Xử lý lỗi

| Dấu hiệu | Cách xử lý |
|---|---|
| `401`, `session_missing`, `invalid_session` | Kiểm tra cùng tài khoản Windows/cổng. Mở lại lệnh Bridge bản mới. Bản cũ: chọn Chỉ đọc trong hộp thoại để công bố lại tệp; nếu vẫn lỗi, dùng phiên TEST mới với DLL đã sửa. Không tạo tệp token thủ công. |
| `token_conflict`, `stale_session`, `pid_changed` | Bỏ biến token cũ nếu có, xác nhận cổng/PID và phiên bản DLL. Không thử cổng người khác. Kết nối lại MCP sau khi chọn đúng tiến trình. |
| `403`, `readonly_required`, `bridge_busy` | Kiểm tra quyền, đóng hộp thoại và kết thúc lệnh CAD. Không tăng quyền khi đang kiểm tra chỉ đọc. |
| `reload_unverified`, `wrong_assembly`, không phản hồi | Không retry reload hoặc chạy LISP. Đối chiếu build, thời điểm, trạng thái phiên và đích. Với ghi DWG, truy vấn `operation_id` nếu journal còn ở phiên đó; reload không đi vào journal ghi và sau đổi phiên phải đối chiếu thủ công. |
| `404` hoặc `409` về đích | Chọn lại đường dẫn đầy đủ, đọc lại ID/revision. Không tự chuyển bản vẽ active. |

## 6. Biên bản nghiệm thu cần lưu

Ghi ngày giờ, commit, phiên bản CAD, tên DLL/build, PID/cổng, quyền, tên **bản thử**, danh mục và các action đã chạy, trạng thái trước/sau, lỗi và phần chưa xác minh. Không đính kèm khóa hay toàn bộ bản vẽ. Tách kết quả giả lập khỏi kết quả trên CAD thật. Bộ thử Python sử dụng thư mục phiên giả, cổng ngẫu nhiên và mock build, không chạy lệnh CAD thật.

- Đối chiếu trước/sau: cùng phiên, đường dẫn, `document_id`, `revision` và số đối tượng ModelSpace. Nếu cần xác nhận tệp trên đĩa không đổi, so SHA-256 trước và sau. Khi `Get-FileHash` gặp lỗi chia sẻ tệp, thử luồng .NET với `FileMode.Open`, `FileAccess.Read`, `FileShare.ReadWrite` và giải phóng luồng sau khi băm. Nếu vẫn bị khóa, không ép mở, đóng hay lưu DWG; báo rõ chưa kiểm chứng SHA-256. Mã băm chỉ phản ánh tệp trên đĩa, không thay thế kiểm tra trạng thái trong CAD.

## 7. Kiểm tra vật liệu Subassembly (chỉ đọc)

Đây là action mới của `civil3d_inspect`, không phải lệnh CAD hay bảng chèn vào DWG. Dùng DLL có action mới trên **phiên chỉ mở bản sao TEST**, theo mục 1. Mặc định dùng `--readonly` và Bridge `ReadOnly`; phiên phát triển `FullAccess` tuân theo mục 3. Không tự rebuild, nạp lại PKT, chỉnh style, gán vật liệu hay lưu DWG. Không thay đổi máy chủ Python bên ngoài kho.

Dùng đúng Python có gói `mcp` và các phụ thuộc của server, không dùng môi trường ảo sao chép từ máy khác nếu đường dẫn Python gốc không còn. Ví dụ, thay PID/cổng/tên bằng thông tin đã xác nhận:

```powershell
python -B .\scripts\mcp\check_readonly.py --pid 12345 --port 18888 --document 'TEST_MCP.dwg' --materials
```

`--materials` kiểm tra thêm action, nhận dạng phiên, cấu trúc 5 dòng đầu và tổng số dòng. Không in dữ liệu hình học. `PASS` xác nhận giao thức, **không** chứng minh mô hình đủ vật liệu. Khi cần báo cáo, gửi tham số dưới đây qua `civil3d_inspect` (ưu tiên đường dẫn đầy đủ, không chọn theo tên gần giống):

```json
{"action":"audit_subassembly_materials","document_name":"TEST_MCP.dwg","page":1,"page_size":50}
```

- Bỏ `target_name` để lấy toàn bộ Assembly hoặc truyền đúng tên một Assembly. `summary_only=true` chỉ trả thống kê. `page_size` bị giới hạn bởi `max_items` và 200. Đọc đến khi `has_more=false`, giữ nguyên `document_id`, `build_id` và `revision` giữa các trang; dừng nếu thay đổi. Mỗi trang quét lại dữ liệu, không giữ đối tượng CAD sau transaction.
- Trình bày `rows` theo **Assembly → Subassembly → Shape Code → Vật liệu → Trạng thái**. Dùng thêm `side`, `corridor`, `sample_line_group`, `material_list`, `reason` và handle để phân biệt. Mã được gộp theo Subassembly trong từng Corridor, không cộng lặp tại mỗi lý trình. Một mã có thể có nhiều dòng theo nhóm cọc và danh sách; tổng đếm dòng, không phải tổng khối lượng. Xét từng danh sách riêng: thiếu trong một danh sách chuyên biệt không đồng nghĩa thiếu trên toàn dự án.
- **Đủ**: có Shape đã tính (`applied`), nguồn Corridor được lấy mẫu và khớp duy nhất vật liệu `Structure` qua mục `CorridorShape`. API 2027 chỉ công bố tên mục QTO, không công bố trực tiếp `CorridorId` trên mục đó. Chấp nhận mã trần khi chỉ có một nguồn hoặc đúng tên Corridor kèm khoảng trắng (định dạng gốc Civil 3D 2027), ` - `, `:` hay `|` và mã. Nếu nhiều tên Corridor cùng là tiền tố thì cần xác minh thủ công. Không dò chuỗi con. Kết quả chỉ xác nhận liên kết QTO, không chứng minh đúng chủng loại thiết kế, bề dày hay thể tích.
- **Thiếu**: Shape thực tế không có mã (`shape_without_code`), nguồn đã lấy mẫu chưa có danh sách (`no_material_list`) hoặc không tìm thấy mã trong danh sách đã đọc (`not_in_material_list`). **Chưa xác minh**: không lấy mẫu, chỉ có layout, không sinh Shape, nhiều vật liệu/nguồn mơ hồ, tên mục không nhận dạng, PKT thiếu/cũ, Corridor chưa cập nhật hoặc lỗi đọc. Không tự coi Subassembly chỉ có Link là thiếu vật liệu.
- `display` là thông tin tham khảo của Code Set Style, chỉ đọc Shape tường minh mà API đang cho phép xem. Không đổi chế độ của style để tìm Shape. Không suy ra vật liệu QTO từ tên style, render, layer, PKT hay danh mục thư viện. Phạm vi không bao gồm đào đắp tính từ cặp Surface.
- Nếu `status=partial` hoặc có `warnings`, không kết luận đủ toàn bộ. Giới hạn 5.000 Applied Assembly/lần tránh đọc quá nhiều trên luồng CAD; vùng vượt giới hạn không được coi là kiểm tra xong. Thu hẹp theo Assembly nếu cần. Đối chiếu mẫu với Corridor Properties, Assembly Properties và Sample Line Group Properties → Material List trong Civil 3D, ít nhất một trường hợp có gán và một trường hợp thực sự thiếu.

## 8. Khám phá phiên và kiểm tra điểm khảo sát trước khi nhập

Bộ điều hợp [autocad_stdio.py](../scripts/mcp/autocad_stdio.py) bổ sung nhãn MCP và hai tài nguyên, không đổi tên hoặc tham số đầu vào của 14 công cụ. Kết nối lại `autocad-mcp` sau khi cập nhật mã Python; không cần nạp lại DLL cho thay đổi này. Giữ `--readonly` cho nghiệm thu. Nếu trình khách không hiển thị tài nguyên, dùng `tools/list` để kiểm tra mô tả `civil3d_automate` và chạy ví dụ dưới đây.

- `civil3d://status`: xác thực bằng `/health` và `/session`, chỉ công bố trạng thái kết nối, yêu cầu chỉ đọc của bộ điều hợp, PID, cổng, quyền và trạng thái lệnh khi xác thực được. Với Bridge cũ thiếu `session_api=1`, trả `session_api_required` thay vì đọc DWG qua `/status`. `connected=true` không có nghĩa là CAD rảnh hay đã xác nhận bản vẽ.
- `civil3d://capabilities`: xem giới hạn kiểm tra CSV ngay cả khi không có CAD. Trường `readonly` phản ánh tùy chọn của tiến trình Python, không thay quyền Bridge.
- `ToolAnnotations` gợi ý cho trình khách, không cấp quyền. `autocad_status` và `autocad_inspect_drawing` được gắn nhãn chỉ đọc; `civil3d_inspect` chỉ nhận nhãn đó khi có `--readonly` vì action do bên gọi cung cấp. Công cụ hỗn hợp như `civil3d_automate` luôn được đánh dấu có thể ghi, dù riêng tác vụ kiểm tra CSV không ghi.

### Kiểm tra không ghi bằng `civil3d_automate`

```json
{
  "action": "preview_survey_csv",
  "params": {
    "format": "PENZD",
    "csv_text": "1,510000,1800000,2.10,TN\n2,510001,1800020,-1.50,TN",
    "expected_bounds": [509000, 1799000, 511000, 1801000]
  }
}
```

Dữ liệu giả lập. Chỉ gửi nội dung được phép chia sẻ với trình khách MCP. [Bộ kiểm tra](../scripts/mcp/survey_preview.py) không mở đường dẫn, không gọi Bridge, không đưa mô tả điểm vào kết quả. Yêu cầu 5 cột phân cách bằng dấu phẩy, không tiêu đề, dấu chấm thập phân. `PENZD` = số điểm, Đông, Bắc, cao độ, mô tả; `PNEZD` đổi vị trí Bắc và Đông. Giới hạn 5.000 điểm và 500.000 ký tự; số điểm là số nguyên dương không trùng. Ví dụ trả về 2 điểm, phạm vi Đông–Bắc `[510000,1800000,510001,1800020]`, cao độ `[-1.5,2.1]`.

`expected_bounds` không bắt buộc, theo thứ tự `[minE,minN,maxE,maxN]` trong cùng hệ tọa độ và đơn vị với dữ liệu. Gặp điểm ngoài biên, công cụ dừng ở lỗi đầu và trả `line`; `possible_en_swap` nghĩa là đảo thử hai giá trị thì điểm đó lọt vào biên, không phải kết luận toàn bộ tệp đảo trục. Không tự sửa. Không có biên thì `bounds_checked=false`. Kết quả thành công vẫn là `dry_run=true`, `drawing_checked=false`: chưa kiểm tra đơn vị, hệ tọa độ, số điểm trùng trong DWG hay điều kiện ghi. Không dùng kết quả làm xác nhận cho `apply_cogo_csv`.

Kiểm thử không mở CAD: `py -3 -B -m unittest discover -s tests/McpBridgeSafetyChecks -p "test_*.py" -v` với Python có SDK MCP, Pillow và server Python gốc tại vị trí mục 2. Kiểm thử riêng bộ phân tích: `py -3 -B tests/McpBridgeSafetyChecks/test_survey_preview.py` chỉ cần thư viện chuẩn. Ý tưởng tham khảo [civil3d-mcp-server v1.2.0](https://github.com/thanhvannguyendiy-tech/civil3d-mcp-server/tree/586b988c08801d4213ff39245fd0f1402e60f7d5); không cần Node.js hoặc Bridge của dự án đó khi dùng bộ điều hợp này.

## 9. Đổi lý trình và tra cao độ trên bản thử

Sau khi nạp đúng bản plugin trong phiên thử mới, kết nối lại `autocad-mcp` và hoàn thành mục 1. `check_readonly.py` chỉ kiểm tra đầu ca, **không** tự chạy hai truy vấn này. Mặc định dùng `civil3d_automate` với bộ kết nối `--readonly` và Bridge `ReadOnly`. Trong phiên phát triển `FullAccess`, đổi lý trình theo mục 3; tra cao độ giữ nguyên điều kiện về nguồn và bản vẽ. Không đưa đường dẫn hay tên tuyến vào `params`. Ví dụ cấu trúc, phải thay đường dẫn, tên đối tượng, mã hệ và số liệu bằng thông tin đã đối chiếu:

```json
{
  "action": "station_offset_convert",
  "document_name": "C:/TEST/TEST_MCP.dwg",
  "alignment_name": "T1",
  "params": {
    "expected_units": "Meters",
    "expected_coordinate_system": "MA_HE_DA_XAC_NHAN",
    "points": [[500100.25, 1600030.75]],
    "stations": [100, {"station": 120.5, "offset": -3.5}]
  }
}
```

- `station_offset_convert` không tra Surface hoặc Profile. Gửi một hoặc cả hai mảng (tổng 1–1000 dòng). `points` là WCS `[X=E,Y=N]`, `stations` là **lý trình thô**, số đơn nghĩa là offset 0. Không dùng chuỗi KM, không tự chỉnh phương trình lý trình, không đảo trục. Offset theo quy ước Civil 3D, giữ nguyên dấu. Đầu ra không làm tròn khi đổi. Không ngoại suy điểm lỗi.
- Khi cần cao độ, đổi `action` thành `query_elevation`, phải chỉ rõ `surface_name`, `profile_name` hoặc cả hai cùng cấp `alignment_name`. Khi có `stations` hoặc `profile_name` bắt buộc có tên tuyến. Truy vấn XY chỉ lấy mặt thì bỏ tên tuyến. Khác bản cũ, không tự chọn tuyến, mặt hoặc trắc dọc đầu tiên. Kết quả làm tròn 3 chữ số **sau** khi tra. Luôn ghi rõ tên nguồn muốn dùng, không dùng tên gần giống. Không dùng kết quả nếu phản hồi không khớp nguồn, `document_id`, `revision`, `build_id` hoặc trạng thái trước/sau. Kiểm tra đúng phiên bản DLL; bản cũ có thể bỏ qua điều kiện mới.
- `expected_units`: `Meters` hoặc `Feet`, đối chiếu cả DrawingUnits và INSUNITS. Mặc định `Meters` cho phép đổi tuyến; với `query_elevation` chỉ kiểm tra khi truyền. `expected_coordinate_system`: so khớp trọn mã, bỏ khoảng trắng hai đầu và không phân biệt hoa thường; mã thiếu hoặc khác khi yêu cầu sẽ dừng. Không chuyển hệ, không suy ra mốc cao độ. Nếu bỏ qua, `coordinate_system_checked=false`. Kiểm `units_checked`, `civil_units`, `insunits`, `coordinate_system` trước khi dùng kết quả.
- `results` theo `points` rồi `stations`, `source` và `index` từ 0 trong từng mảng. `error_count` đếm số dòng lỗi; `partial` là một phần lỗi, `error` nếu mọi dòng lỗi. Mỗi dòng báo lỗi đầu tiên. Ví dụ `point_location_failed`: không có XY, không tra mặt/trắc dọc; `(0,0)` thật vẫn hợp lệ. `station_offset_failed`: còn có thể có cao độ mặt tại XY đã cung cấp, không có lý trình/độ lệch. Không thay dữ liệu thiếu bằng 0.
- Nghiệm thu bổ sung: đối chiếu một điểm đã biết trên đoạn thẳng và đường cong ở hai phía tuyến. Đổi đi–về với cùng tuyến, kiểm sai số theo yêu cầu hồ sơ. Thử lý trình ngoài miền, mã hệ sai và đơn vị sai; xác nhận dòng lỗi không sinh tọa độ giả và số đối tượng, revision không đổi.

## 10. TIN và mặt thể tích — nghiên cứu, chưa có hành động tạo mặt qua MCP

Đã đối chiếu chữ ký trong `AeccDbMgd` Civil 3D 2027 (13.9.1308.0). Đây là điều kiện thiết kế, chưa chạy trên DWG và không cấp quyền ghi:

- TIN: `TinSurface.Create(name, styleId)` hoặc `Create(database, name)`. Kiểm tên duy nhất, style đúng DB, tối thiểu ba XY phân biệt không thẳng hàng, Z không mâu thuẫn, cùng hệ và đơn vị. Trong transaction ghi riêng khi được duyệt: `AddVertices`, đường gãy, biên ngoài, `Rebuild()` và đọc lại phạm vi, tam giác, cao độ điểm chuẩn. Xem [CreateTerrain](../MyFirstProject/Commands/CT/ChuyenNtd/ChuyenNtdService.Build.cs).
- Mặt thể tích: `TinVolumeSurface.Create(name, baseSurfaceId, comparisonSurfaceId, styleId)` hoặc bỏ `styleId`. Chọn hai mặt khác nhau, cùng DB, đã cập nhật, cùng mốc cao độ, có vùng giao thực. Kiểm `BaseSurface` và `ComparisonSurface` qua `GetVolumeProperties()`. Tách thể tích gốc `Unadjusted*` và hiệu chỉnh `Adjusted*` cùng `CutFactor`/`FillFactor`; không suy chiều từ Net. [Truy vấn bề mặt hiện tại](../MyFirstProject/Acad%20Tool/38.AT_McpBridge_CivilInspectionHelpers.cs) chỉ đọc các số đã hiệu chỉnh và làm tròn.
- Ca thử đề xuất: hai mặt ngang trùng vùng 10 × 10 m, EG gốc 100 m, FG so sánh 101 m. Dự kiến đắp gốc 100 m³, đào 0; đảo hai nguồn phải đổi chiều. Không phải số liệu công trình hay kết quả đo. Cần phê duyệt riêng trước mọi thử nghiệm tạo mặt trên bản sao.
