# AGYMemory V3 — thiết kế và kế hoạch triển khai

Mục tiêu: lưu văn bản an toàn theo lượt trong Autocad 2026_API, dùng lại V2 trên từng máy, không gọi mô hình, không tạo lịch. Khi người dùng yêu cầu, tạo mục lục chung có liên kết tương đối, không nhân đôi nội dung hay nhập vào dữ liệu ứng dụng.

1. Test.ps1: dữ liệu giả cô lập, sai dự án/phiên con, lọc bí mật, không lưu nháp, kiểm chứng tệp, ba máy trùng và lệch nội dung, chạy lặp.
2. Core.ps1 và Save.ps1: xác minh phiên chính bằng công cụ metadata trước khi đọc và trước khi ghi. Dùng khóa V2, bộ lọc đã kiểm và bản lưu bất biến. Chỉ sau khi xác minh tệp thì phát hành dấu đối chiếu cho máy khác. Khi thiếu quyền hoặc không xác minh được, không ghi nội dung.
3. Merge.ps1 và GOM_CHAT.cmd: đọc các dấu đối chiếu đã đồng bộ; chỉ lập mục lục cho các phiên bản đúng định dạng, đúng mã kiểm tra; không chạm nội dung thiếu xác nhận.
4. Install.ps1 và hook Stop trong dự án: tách theo máy, chỉ gọi mã cài cục bộ, có thể tạm dừng. Kiểm thử bằng dữ liệu giả rồi kiểm tra trên máy đích, không sửa lịch hoặc quét lưu toàn máy.
