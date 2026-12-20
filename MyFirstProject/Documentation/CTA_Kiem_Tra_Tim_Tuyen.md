# Kiểm tra tim tuyến và phạm vi khảo sát

Gọi `CTA_Kiem_Tra_Tim_Tuyen` trong nhóm **C1 – Tuyến**. Chọn tim thiết kế, tiêu chuẩn và tốc độ, sau đó chọn đúng tim khảo sát và bề mặt TIN cùng hệ tọa độ. Chỉ kiểm tra bản vẽ theo mét. Tim có phương trình cọc chưa được hỗ trợ.

Ví dụ: trong dự án đường liên xã, chọn `TK_NhanhA`, `KS_NhanhA`, `TN_NhanhA`, nhập bước `2 m` và bấm **Kiểm tra**. Lý trình kết quả thuộc tim thiết kế. Lệnh xét các đầu mút, nút nối và mẫu trong đoạn. Cảnh báo đoạn chêm dùng ngưỡng của bộ thông số đã chọn, không phải quyết định phê duyệt. Một nhóm ba mẫu ngoài TIN không có nghĩa chính xác 3 m thiếu địa hình. Không có mẫu tim ngoài TIN cũng không chứng minh đủ phạm vi taluy.

Độ lệch là khoảng cách phẳng ngắn nhất từ mỗi mẫu tim thiết kế tới tim khảo sát, có xét đầu cuối. Đoạn thẳng dùng hình chiếu giới hạn; cung tròn và cụm chuyển tiếp clothoid đối xứng dùng dây cung với sai số mục tiêu 0,0001 m. Không dùng tim khảo sát có chuyển tiếp rời chưa xác định được bán kính giới hạn. Nếu vượt 250.000 đoạn hoặc 50 triệu phép chiếu, hãy tăng bước lấy mẫu hoặc chia tuyến. Chêm bằng 0 giữa hai cong riêng vẫn được xét; các điểm nối bên trong một cụm SCS không tính là chêm.

**Xuất CSV** ghi toàn bộ kết quả ra một tệp mới. Thay đổi nguồn hoặc tùy chọn sẽ xóa kết quả cũ. Phép kiểm không ghi DWG; chỉ **Vẽ dấu lỗi** mới thêm vòng tròn vào không gian mô hình, không sửa hình học tim hay tham chiếu. Kiểm tra theo mẫu không thay thế thẩm tra hình học, siêu cao, tầm nhìn và hành lang thực tế.
