# Kế hoạch triển khai MCP lý trình Civil 3D 2027

> Thực hiện lần lượt theo `superpowers:executing-plans` trong checkout Antigravity.

**Mục tiêu:** Sửa nhánh tra cao độ sai trước, sau đó dùng chung phép đổi tọa độ cho hành động chỉ đọc. Không thêm lệnh CAD, không tạo bề mặt hoặc nạp DLL.

**Kiến trúc:** .NET 10, lõi `Shared/Mcp/McpStationQuery.cs` nhận hàm chuyển đổi và tra cao độ; `38.AT_McpBridge_CivilInspection.cs` giữ transaction và gọi API 2027. Python stdio giữ 14 công cụ. Ưu tiên mở rộng Bridge hiện tại thay vì đổi DLL, cổng, quyền hoặc tạo dịch vụ khác.

- [x] A. Kiểm thử `StationQueryChecks.cs` với hàm đổi tọa độ ném lỗi, trả điểm gốc thật, dữ liệu thiếu và đầu ra không hữu hạn. Chỉ lấy mẫu khi có tọa độ hợp lệ. Giữ thứ tự, trả lỗi từng dòng và tổng hợp trạng thái.
- [x] B. Thử và thêm `station_offset_convert` qua `civil3d_automate` với DWG và tuyến chính xác, chỉ đọc, không tra mặt. Đối chiếu `expected_units`, `expected_coordinate_system` trước truy vấn; kiểm tra dữ liệu sai và luồng stdio với Bridge giả. Cập nhật chính sách, schema, hướng dẫn và kiểm tra liên kết.
- [x] Ghi nhận điều kiện kỹ thuật tạo TIN và mặt thể tích; chưa triển khai ghi. Chạy `dotnet run --project tests/McpBridgeSafetyChecks -c Release --no-launch-profile`, Python `-B -m unittest discover -s tests/McpBridgeSafetyChecks`, sau đó `BuildProject.ps1` và soát diff. Chỉ commit đúng phạm vi sau build thành công.
- [ ] Nghiệm thu riêng theo [quy trình chỉ đọc](../../MCP_CIVIL3D_2027.md) khi xác minh được phiên TEST. Không đổi quyền hoặc tự nạp lại DLL.

**Kết quả ngoại tuyến:** 558 kiểm tra C# đạt, 20 bài Python đạt, build 0 cảnh báo và 0 lỗi. Cần phiên thử để xác nhận API thật; Bridge chưa xác minh được (`503 bridge_unavailable`).
