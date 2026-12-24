# AGYMemory V3 — thiết kế và kế hoạch triển khai

Mục tiêu: lưu văn bản an toàn theo lượt trong Autocad 2026_API, dùng lại V2 trên từng máy, không gọi mô hình, không tạo lịch. Khi người dùng yêu cầu, tạo mục lục chung có liên kết tương đối, không nhân đôi nội dung hay nhập vào dữ liệu ứng dụng.

1. Test.ps1: dữ liệu giả cô lập, sai dự án/phiên con, lọc bí mật, không lưu nháp, kiểm chứng tệp, ba máy trùng và lệch nội dung, chạy lặp.
2. Core.ps1 và Save.ps1: xác minh phiên chính bằng công cụ metadata trước khi đọc và trước khi ghi. Dùng khóa V2, bộ lọc đã kiểm và bản lưu bất biến. Chỉ sau khi xác minh tệp thì phát hành dấu đối chiếu cho máy khác. Khi thiếu quyền hoặc không xác minh được, không ghi nội dung.
3. Merge.ps1 và GOM_CHAT.cmd: đọc các dấu đối chiếu đã đồng bộ; chỉ lập mục lục cho các phiên bản đúng định dạng, đúng mã kiểm tra; không chạm nội dung thiếu xác nhận.
4. Install.ps1 và hook Stop trong dự án: tách theo máy, chỉ gọi mã cài cục bộ, có thể tạm dừng. Kiểm thử bằng dữ liệu giả rồi kiểm tra trên máy đích, không sửa lịch hoặc quét lưu toàn máy.

## Bản thử theo phiên Windows 3.1 (một máy)

Chỉ khởi chạy từ phiên chính đã xác minh. Không chuyển thông tin xác thực từ tiến trình khác, không tạo lịch hoặc dùng mã phiên do người gọi truyền vào. Không thay đổi hook chung. Mỗi người dùng Windows chỉ chạy một bộ theo dõi trong phiên đăng nhập. Chỉ nghe thay đổi của hai tệp hội thoại trong một thư mục đã xác nhận, không đi vào thư mục con. Kiểm lại quyền ở mỗi lần đọc và trước khi ghi như V3.0.1. Kết quả cục bộ riêng, không thay thế báo cáo Stop.

- Viết thử nghiệm sự kiện tệp giả, thao tác thay thế, dừng, trùng tiến trình, mất phạm vi, chống ghi trùng và không lưu lượt dở.
- Tạo WatchLib.ps1, Watch.ps1 và lệnh dừng; dùng lại lõi đã cài, khóa ghi và bộ lọc. Không thay đổi cấu hình V2. Khi vừa bật, chỉ lấy các lượt trước nếu lượt hiện tại còn dang dở.
- Cài phần mở rộng vào thư mục riêng trên máy đích, so khớp mã nguồn. Chạy từ phiên đã được xác nhận, kiểm tra báo cáo và bản đã lọc. Không coi việc khởi chạy thành công là xác nhận đồng bộ giữa các PC.
