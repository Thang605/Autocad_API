# CT_Tao_Cong_Trinh — Tạo hồ sơ công trình

Lệnh tạo cây thư mục trên đĩa, không chỉnh bản vẽ. Trong Civil 3D 2027, gõ `CT_Tao_Cong_Trinh` hoặc chọn **Tạo hồ sơ công trình** ở nhóm C10.

1. Chọn **Thư mục cha** đã có và nhập **Tên công trình**, ví dụ `Đường ven hồ Bắc`. Chỉ nhập tên, không nhập đường dẫn. Muốn bổ sung hồ sơ cũ, chọn lại đúng thư mục cha và tên đó.
2. Sửa danh sách 10 nhóm mặc định nếu cần, mỗi dòng một tên. Muốn chỉ tạo thư mục, để danh sách tệp trống. Muốn chép số liệu, chọn **Nhóm đích** (ví dụ `03_Khao_sat`) rồi **Thêm tệp…**. Lặp lại cho nhóm khác. **Bỏ dòng chọn** không xóa tệp gốc. Nếu đổi tên nhóm sau khi thêm tệp, hãy bỏ và thêm lại các dòng liên quan.
3. Nhấn **Xem trước**. Kiểm tra đường dẫn, số nhóm sẽ tạo, từng tệp và cảnh báo. Tệp trùng SHA-256 trong cùng nhóm được bỏ qua, kể cả khi khác tên; trùng ở nhóm khác chỉ cảnh báo. Lệnh đối chiếu tệp ngay trong các nhóm đang liệt kê, không duyệt thư mục con.
4. Sửa các xung đột rồi xem lại. Nhấn **Tạo hồ sơ** và xác nhận. Đọc kết quả từng mục trong hộp thoại hoặc ở dòng lệnh sau khi đóng.

**Bảo vệ dữ liệu:** Không ghi đè, di chuyển hay xóa bản gốc. Lưu và đóng DWG nguồn trước khi chép. Không nhập `.dwl`/`.dwl2`, không dùng liên kết chuyển hướng, tên thiết bị hay tên kết thúc bằng dấu chấm/khoảng trắng. Nếu cùng tên khác nội dung, hãy chọn nguồn hoặc nhóm khác. Nếu nguồn, đích hay khóa thay đổi, kiểm tra rồi xem trước lại.

**Hủy xử lý** hoặc **Esc** yêu cầu dừng; những mục đã tạo vẫn còn. Chạy lại chỉ bổ sung mục thiếu. Form nhớ lựa chọn trong phiên, nhưng mỗi lần ghi đều phải xem trước và xác nhận lại.
