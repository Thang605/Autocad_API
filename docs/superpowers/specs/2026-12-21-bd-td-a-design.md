# Bình đồ – trắc dọc A | Thử nghiệm trên một tuyến

**Quyết định:** làm A trước. Đầu vào đã có tim, mặt tự nhiên (TN), đường đỏ thiết kế (TK) và cọc. Chỉ chuyển sang B/C khi nghiệm thu riêng A. **Hướng triển khai trong [kế hoạch giai đoạn A](../plans/2026-12-21-bd-td-a.md):** AI hỗ trợ rà soát, Civil 3D thực hiện bằng lệnh C# `CT_Lap_Binh_Do_Trac_Doc`. Đây là đặc tả, chưa phải lệnh đã cài đặt. Phê duyệt thiết kế không cấp quyền ghi DWG hay nạp DLL.

## Mục tiêu và giới hạn

Giảm công việc ghép nguồn và dàn tờ lặp lại, cho phép kỹ sư kiểm tra từng tờ trước khi in. Thử trên bản sao riêng của DWG đích có dữ liệu thật. Dùng `1.BD-TD.dwg` Ninh Thuận làm **chuẩn trình bày**, không lấy dữ liệu tuyến mẫu thay dữ liệu đích. Có thể thử hồi quy bằng bản sao mẫu khi chưa có đích: lúc đó chỉ kiểm tra việc nhận ra nội dung đã có, không chứng minh khả năng dựng mới.

Lần đầu: một tuyến được chỉ định, toàn chiều dài hợp lệ, một bình đồ A0 và bộ trắc dọc A3 dạng hai cửa sổ. Các tờ đã có được giữ nếu khớp. Kiểm kê `ToaDo` và các bố cục ghép; không tự tạo lại bảng hoặc ép tờ ghép thành tờ đơn. Không thiết kế tim, sinh cọc, thay PVI, tái tạo đường đỏ, sửa mặt, tự đồng bộ Data Shortcuts hay tự phát hành. Không sửa mẫu, DWG nguồn, Xref, định nghĩa style dùng chung hoặc đối tượng do người dùng đã chỉnh.

## Cách triển khai cân nhắc

- **Chỉ AI + lệnh có sẵn:** dùng ngay nhiều công cụ nhưng các hộp thoại và thao tác chọn điểm làm kết quả khó lặp lại. Lệnh trắc dọc hàng loạt có thể thêm Profile View dù đã có.
- **Chỉ lệnh C#:** kiểm soát được giao dịch, số liệu và chia tờ; kỹ sư phải tự phân tích mọi nguồn mơ hồ và đọc báo cáo.
- **Đề xuất kết hợp:** lệnh C# chạy độc lập; AI qua MCP chỉ đọc, giải thích cảnh báo và đề xuất lựa chọn. Không cho AI gửi chuỗi lệnh tự do hoặc tự nhận quyền ghi. Kỹ sư duyệt trong Civil 3D. Dùng đúng nghiệp vụ của các lệnh hiện có, không điều khiển hộp thoại tự động.

## Cách dùng và kết quả

```text
Chọn bản thử và tuyến → Kiểm tra → Danh sách tờ → Duyệt tạo trên bản thử
                       ↳ Thiếu/không rõ: hiển thị lý do, không ghi
Đọc lại → Lưu tên mới có xác nhận → Mở lại kiểm tra → Xem trước và in thử
```

Cửa sổ WinForms tiếng Việt có ba nhóm: **Nguồn** (tuyến, Surface, TN, TK, nhóm cọc, Profile View nếu có), **Mẫu** (tờ chuẩn, style, bộ bảng, khổ, tỷ lệ), **Dự kiến** (mỗi hàng là một tờ). Nhớ tùy chọn theo phiên, xác thực lại đối tượng đúng DWG. Không nhớ quyền ghi hoặc xác nhận duyệt. Có thể chọn trên màn hình. Không yêu cầu dịch vụ AI khi chạy trực tiếp. Đầu ra gồm danh mục CSV UTF-8, báo cáo chênh lệch và, sau duyệt riêng, DWG thử cùng PDF kiểm tra từng tờ. Không ghi đè tệp có sẵn.

`Tuyến | Từ cọc – đến cọc | Lý trình thực | TN/TK | Nhóm cọc | Khung dọc | Layout | Vị trí tờ | VP | Tỷ lệ | Giữ/Tạo/Cần duyệt | Lý do`

## Điều kiện bắt đầu

1. Xác định tệp mẫu và bản thử khác đường dẫn, PID/cổng nếu dùng MCP, tài liệu, phiên bản, quyền, đơn vị và hệ tọa độ. Với `pid_changed`, dừng nhánh MCP, chọn lại phiên chỉ đọc theo [hướng dẫn MCP](../../MCP_CIVIL3D_2027.md). Không dò hoặc tự chọn bản hiện hành. Không dùng kết quả phiên cũ để ghi. Kiểm tra Xref thực sự nạp và tham chiếu Civil đúng nguồn, không chỉ dựa vào việc tệp tồn tại.
2. Đọc lại mẫu trong Civil 3D: style thực đang dùng, label set, thứ tự và liên kết từng Band, độ phóng đứng, vị trí và nội dung từng VP, layer bị đóng băng, khung tên, CTB và thiết lập in. Đối chiếu theo tên **và** chức năng trong bản thử, không truyền ObjectId giữa DWG. Chỉ dùng khung, Xref và style tương ứng đã có trong bản thử hoặc đã được kỹ sư chuẩn bị, xác nhận. Thiếu thì liệt kê và dừng, không nhập cả bản mẫu.
3. Kỹ sư xác nhận đúng tuyến và nguồn. So `AlignmentId`, trạng thái tham chiếu, khoảng lý trình, tập cọc, vùng phủ mặt, Profile TN/TK, khung hiện có. Nếu thiếu riêng đường TN nhưng có mặt đã chọn, cho phép đề xuất tạo Profile TN từ mặt. Không tự chọn khi có nhiều ứng viên. Dừng khi sai đơn vị, thiếu cao độ hoặc có phương trình lý trình chưa xử lý được.

## Quy tắc trình bày

- **Bình đồ:** giữ nền đúng vị trí. Áp dụng cấu hình hiển thị theo VP, không xoay hình học. A0 có vùng chính và vùng nhỏ chứa trong vùng chính; xác nhận vai trò trước khi dùng. Chỉ thêm nhãn đầu/cuối, nhãn nút giao liên kết nguồn còn thiếu, và chỉ khi có dữ liệu xác định. Nếu phạm vi không lọt vùng chính theo tỷ lệ đã duyệt, trả `Cần duyệt`, không tự co tỷ lệ.
- **Trắc dọc:** giữ khung đã có nếu đúng; nếu thiếu tạo với Band Set ngay khi tạo, không xóa rồi vẽ lại. Ràng buộc hàng TN/TK và nhóm cọc đúng tuyến, đối chiếu ShowLabels và số nhãn. Không thay bằng chữ tĩnh. Khi PVI nằm trong cong nằm, báo sai lệch so với cọc P, không tự dịch.
- **Chia tờ:** trên mẫu, `A3-D #01` có VP 34,8485 × 251,17 và 353,154 × 251,17 mm. Đây là kích thước tham khảo, không phải chiều dài chia cố định. Xác nhận VP hẹp có phải đầu bảng. Nếu đúng, giữ đầu bảng và dịch vùng nội dung theo lý trình, đồng bộ cao độ hai vùng. Hệ số giấy/Model xấp xỉ 1 với mét và mm tương ứng ngang 1:1.000 khi in 1:1. Tỷ lệ đứng phải lấy từ style. Tính chiều dài dùng được theo phép đổi tọa độ của Profile View, trừ lề và phần nhãn; chọn cọc cuối còn vừa, không cắt cụm nút giao hoặc cong đứng. Hai tờ liền nhau dùng chung cọc nối; không chồng đoạn khác nếu chưa duyệt. Không tìm được cọc tiến lên hoặc vượt chiều cao thì dừng và báo vị trí. Tờ cuối kết thúc đúng cuối tuyến; thiếu cọc biên thì báo, không tự sinh.
- **Khung và in:** mỗi tờ có một vùng in dù khung Xref và block thông tin cùng xuất hiện. Giữ điểm đặt tương đối theo loại khung, A0 không đồng gốc như A3. A3 xếp theo bước 420 mm trên Layout được chọn, lấy gốc theo khung chuẩn tại đích; chặn va chạm trước khi tạo. Khóa VP sau đặt. In theo vùng bao của một loại khung đã kiểm tra, từng Layout từ trái sang phải; xem trước, không in máy thật. Không suy loại tuyến từ ký tự D/N. Tờ ghép chỉ được nhận dạng và báo riêng trong lần thử.

## Hai quy tắc kỹ sư đã duyệt ngày 21/12/2026

1. **Khoảng không ngắt tờ qua nút giao.** Kỹ sư chọn hai cọc hoặc nhập lý trình đầu và cuối trên đúng tuyến cho từng nút. Cho phép xác nhận tuyến không có khoảng cần bảo vệ. COGO Point chỉ gợi vị trí nút, không dùng một điểm để suy ra hai biên. Nếu chưa xác nhận thì chỉ cho xem dự kiến, không tạo. Kiểm tra đầu < cuối, thuộc phạm vi tuyến; gộp các đoạn giao nhau hoặc tiếp giáp. Không chọn cọc nối nằm trong hoặc trùng biên vùng bảo vệ. Nếu cọc dự kiến vướng, lùi đến cọc hợp lệ gần nhất bảo đảm cả cụm và nhãn nằm gọn trên một tờ. Nếu không có cách chia phù hợp, ghi rõ tên nút và khoảng lý trình, chuyển `Cần duyệt`, không tự đổi tỷ lệ hoặc bỏ quy tắc.
2. **Xem trước khi chưa có Profile View.** Chỉ đọc nguồn, tính theo style, bộ bảng, khổ, lề và độ phóng đứng đã xác minh. Đánh dấu `Ước tính` trên từng tờ liên quan, không dựng tạm trong DWG ở bước xem trước. Thiếu thông số thì dừng. Sau khi kỹ sư duyệt tạo trên bản thử, dựng khung và đo lại trong cùng giao dịch trước khi ghi nhận. Nếu không đo được, số tờ hoặc cọc nối thay đổi, nhãn/bảng vượt vùng hữu dụng hay sai tỷ lệ, hủy toàn bộ giao dịch của tuyến và báo chênh lệch để duyệt lại. Không lưu, in hay tự chạy lại. Khi đã có khung hợp lệ, dùng kích thước đo thực tế ngay từ đầu.

## Tái sử dụng và kiểm soát thay đổi

- Tái sử dụng nghiệp vụ `CTA_Gan_Nhan_Dau_Cuoi_Tuyen`, `CTP_Gan_Nhan_Nut_Giao_Len_Trac_Doc` (phải có COGO Point đúng nguồn), `CTP_Thay_Doi_Profile_Band` (không coi là công cụ dựng lại hàng rỗng). Tách phần xử lý cần dùng khỏi giao diện nếu chưa có dịch vụ; không đổi hành vi lệnh cũ.
- Tham khảo `CTP_Ve_Trac_Doc_Tu_Nhien_Tat_Ca_Tuyen` nhưng tách nhánh tạo TN và khung; không gọi hàng loạt. Dùng nghiệp vụ `AT_Bo_Tri_Viewport_Theo_Hinh`, `AT_Bo_Tri_Viewport_Theo_2_Diem` cho vùng nhìn. Khi nghiệm thu, kỹ sư dùng `AT_In_Ban_Ve_Theo_Block` để duyệt và xuất PDF. Không coi một lệnh tương tác là API tự chạy.
- Theo kiến trúc dự án: lệnh CT đăng ký một lần, WinForms, Options, xử lý chia tờ độc lập CAD, dịch vụ Civil theo giao dịch. Chỉ đọc khi xem trước. So lại tài liệu, nguồn, bố cục và phiên bản ngay trước ghi. Mỗi lần tạo trên một tuyến dùng giao dịch riêng, kiểm tra trong giao dịch rồi mới commit; lỗi hoặc hủy phải rollback. Không đưa in hoặc lưu DWG vào giao dịch. Lỗi sau commit thì ngừng, báo rõ thay đổi trong bản thử, không lưu hoặc in tiếp.
- Đánh dấu đối tượng mới bằng định danh tuyến trong bản vẽ, loại đối tượng, phạm vi lý trình và vai trò VP. Kiểm tra hình học, nguồn, style và bố cục thực tế, không chỉ tên hay dấu. Đối tượng không có dấu nhưng đã tương đương thì giữ; khác, mơ hồ hoặc đã sửa tay thì dừng chờ duyệt. Đổi cấu hình không phải lý do tạo bản trùng. Không xóa đối tượng cũ. Cách phân lớp nội bộ, lưu dấu và bộ kiểm thử do người triển khai quyết định.

## Nghiệm thu và giới hạn bằng chứng

| Ca | Bằng chứng bắt buộc |
|---|---|
| Mẫu đã hoàn thiện | Đối chiếu kiểm kê: A0 1/2; A3-D 14/34; A3-N 19/30; ToaDo 4/4 (khung/VP khóa). Không tính 4 VP không khóa vào 70 VP khóa. Các tờ A3-D 04, 13, 14 có 4 VP; A3-N 06 có 3, 11–19 có 1. Không tạo thêm. Đây không phải số lượng bắt buộc cho dự án mới. |
| Tuyến thử thiếu trình bày | Đối chiếu dự kiến với thực tạo; phủ đủ lý trình, không lặp đoạn, tên cọc và cao độ TN/TK đúng nguồn ở từng cọc theo độ chính xác hiển thị. Kiểm tra chiều tăng, điểm nối, nhãn, Xref, khung, tỷ lệ ngang và đứng. |
| Nút giao | Thử cọc nối ở trong, ngay biên và ngoài vùng bảo vệ; thử khoảng dài hơn vùng in, hai khoảng chồng nhau và nút chỉ có một điểm. Không ngắt qua nút, không tự suy biên, không tạo khi chưa giải quyết được. |
| Chưa có khung | Xem trước không làm thay đổi bản vẽ. Thử một ca đo khớp dự kiến và một ca sai cọc nối hoặc tràn bảng; ca sai không để lại đối tượng nào được tạo trong lần thử. |
| An toàn | So tim, mặt TN, PVI, cọc, tuyến ngoài phạm vi và đối tượng thủ công trước/sau; không thay đổi. Thử thiếu mặt, nhiều đường đỏ, Xref lỗi, đổi tài liệu, thiếu style, đụng khung, hủy giữa chừng: không ghi dở. |
| Lưu, mở lại, in và chạy lại | Kiểm tra từng Band, liên kết, nhãn thực tế, từng VP khóa và layer. Kiểm tra PDF bằng mắt: đúng số trang, không mất chữ, cắt bảng hoặc chồng nhãn. Chạy lại cùng dữ liệu: 0 đối tượng mới, không nhân tờ. |

Chỉ coi đạt thí điểm sau khi kỹ sư duyệt kết quả trên CAD thật và PDF. Trước khi nhân rộng phải kiểm tra riêng mọi bố cục ghép cần dùng. Chưa coi việc đọc CSV là nghiệm thu. Đầu vào chạy thử cần chốt: bản thử đầy đủ Xref và tên tuyến. Các tên style và nguồn cụ thể là dữ liệu phải đọc tại lúc chạy, không đặt cứng từ bản khảo sát sơ bộ.
