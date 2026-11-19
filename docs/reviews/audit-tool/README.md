# Công cụ tái lập bằng chứng rà soát

Công cụ console .NET 10 sử dụng Roslyn đi kèm SDK; không nạp Autodesk DLL. Chỉ ghi báo cáo vào `docs/reviews` của root truyền vào và fixture trong TEMP. Không chạy lệnh CAD và không truy cập APPDATA thật.

**Chạy trên bản sao/snapshot riêng**: công cụ ghi lại các JSON/CSV có cùng tên, không chạy trên bộ bằng chứng đã chốt nếu muốn giữ kết quả lịch sử. Không chép bin/obj vào Git.

```powershell
# Các biến là đường dẫn snapshot đã chuẩn bị; không dùng checkout Antigravity đang sửa.
$reviewRoot = 'C:\path\to\review-snapshot'
$baselineRoot = 'C:\path\to\baseline-2f9a0c8'
dotnet run --project .\Analyzer.csproj -- $reviewRoot $baselineRoot
```

Baseline có thể chuẩn bị từ `git archive 2f9a0c8 -- MyFirstProject CAD_Reloader NetReload`, giải nén vào thư mục tạm mới. Snapshot review ban đầu là aa3c479 cộng các file/hash trong SOURCE_SNAPSHOT; bản sửa R01–R02 sau đó được ghi riêng trong TEXT_FIX_SNAPSHOT. Nếu chạy trên mã đã sửa thì kết quả/line/count có thể khác bằng chứng cũ.

- Inventory: đọc AST của ba project production, loại bin/obj; tìm CommandMethod gắn trực tiếp vào method, lấy tên literal. Không thay thế danh mục lệnh tích hợp sẵn của AutoCAD.
- `Changed`: file đổi so baseline hoặc thư mục Sample Line mới, không phải mọi method trong file đã đổi.
- So sánh body: namespace/type/method/parameter text làm khóa; bỏ trivia trong thân hàm. Dùng để định hướng review, không chứng minh semantic equivalence. Đổi chữ ký/namespace và một số thay đổi cách viết có thể được tính thêm/xóa.
- Probe BIM: trích nguyên `LoadPresets`/`SavePresets` từ hai phiên bản, compile trong bộ nhớ; chỉ thay path lưu và default-list provider. Fixture hợp lệ cũ phải còn nguyên sau đọc. JSON `Preserved=false` là lỗi tái hiện, không phải test đạt.
- Probe KML: trích nguyên `BuildWgsCoordString`, thay API chuyển hệ tọa độ bằng identity trên input WGS84 có sẵn; kiểm tra mỗi tuple có đúng ba thành phần ở en-US/vi-VN/de-DE. Không kiểm Map 3D hoặc render KML.

Hai probe không sửa mã production. Các test hiện có và build thực được chạy riêng theo báo cáo chính.
