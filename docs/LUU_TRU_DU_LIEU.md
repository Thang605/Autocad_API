# Bảng tra nơi lưu dữ liệu AutoCAD / Civil 3D

Dùng cùng [quy tắc lưu trữ của Antigravity](../.agents/rules/luu-tru-du-lieu.md). Đường dẫn bên dưới tính từ **gốc checkout đang làm việc**. Bảng này hướng dẫn tìm dữ liệu và đặt tệp mới, không yêu cầu chuyển hồ sơ cũ.

## 1. Tìm đúng nơi trước khi mở hoặc ghi

| Cần tìm hoặc lưu | Nơi dùng | Điều cần tránh |
|---|---|---|
| Mã nguồn, lệnh, kiểm thử, công cụ dùng lại | Dự án tương ứng, `MyFirstProject/Commands/`, `tests/`, `scripts/` theo [AGENTS.md](../AGENTS.md) | Không lấy mã từ bản sao nằm trong hồ sơ. Không bỏ script dùng lại vào thư mục kết quả. |
| Quy tắc, kỹ năng | `.agents/rules/` cho quy tắc; tra cả `.agent/skills/` và `.agents/skills/` cho quy trình hiện có | Cập nhật đúng nguồn đang được dùng, không nhân bản quy tắc sang nhiều nơi. |
| Tài liệu dùng chung, ghi nhớ lần làm việc | `docs/`; báo cáo sinh tự động ở `docs/project-memory/`, bản bàn giao phiên ở `handoffs/` bên trong | Không coi báo cáo cũ là trạng thái Git hiện tại, quy tắc hay bản duyệt của công trình. Kiểm tra lại nguồn thật. |
| Mẫu Civil 3D | `CAD file/C3D-GT-2024 - Toi uu.dwg` nếu không có mẫu riêng, theo [GEMINI.md](../GEMINI.md) | Không lấy bản `-clean` hoặc bản sao lưu thay thế chỉ vì mới hơn. |
| Mẫu mặt cắt và PKT | `CAD file/TRA_CUU_MAT_CAT_NGANG.md` → `CAD file/0. BIM/` | Chỉ tham khảo; không ghi kết quả vào thư viện. |
| Mẫu Excel khối lượng | **`output/Khoi luong/THKL_Hai_ranh.xlsm`** theo [quy tắc bóc khối lượng](../.agents/rules/mau-boc-khoi-luong.md) nếu không có chỉ định khác | `Mau Excel/` không tự thay thế mẫu này. Sao chép mẫu sang nhóm 07 của công trình, không sửa mẫu. |
| Hồ sơ kỹ thuật | `output/<MaDuAn>/` theo mục 2 | Không tìm nguồn bằng cách quét mọi DWG/NTD trong toàn bộ `output/`. |
| Build, reload, kiểm thử phần mềm | Theo [BuildProject.ps1](../BuildProject.ps1), [Directory.Build.props](../Directory.Build.props) và [hướng dẫn kiểm thử](../README.md) | `bin/`, `obj/`, `CadBuild/`, `last_dll.txt`, `last_reload.lsp` không phải hồ sơ; không đổi đường dẫn hay đưa vào Git. |
| Cấu hình trợ lý, bộ nhớ phiên, sao lưu | Để ứng dụng quản lý ở `%LOCALAPPDATA%/Civil3D_Tools_AI/` và `%LOCALAPPDATA%/Civil3D_Tools_MCP/`; sao lưu hội thoại có [quy tắc riêng](../.agents/rules/sao-luu-hoi-thoai.md) | Không sao chép cấu hình cá nhân, thông tin xác thực hoặc nhật ký thô vào tài liệu hay hồ sơ bàn giao. |

[Git bỏ qua `output/`](../.gitignore). Clone kho mã không khôi phục được những tệp này. Nếu máy khác thiếu mẫu hoặc dữ liệu, báo đúng đường dẫn thiếu; không thay bằng bản gần giống hoặc tạo lại thư mục trống rồi coi như đã có nguồn. Không ép Git nhận hồ sơ, bản sao lưu hay tệp tạm.

## 2. Chọn nhóm theo vai trò, không theo đuôi tệp

Dùng lại mã và cách viết của thư mục công trình đã xác định, ví dụ `DongDien`, `QL24`. Với công trình mới đã xác định rõ, dùng mã ngắn không dấu, không chứa ngày chạy hay tên tác nhân. Không tạo sẵn cả cây. Với hồ sơ cũ lưu phẳng, giữ đường dẫn cũ để đọc; áp dụng nhóm dưới đây cho kết quả **mới** nếu không có quy ước riêng.

| Thư mục trong `output/<MaDuAn>/` | Nội dung |
|---|---|
| `01_Phap_ly/` | Quyết định, văn bản, căn cứ pháp lý đã nhận. |
| `02_Tai_lieu_dau_vao/` | Dữ liệu gốc nhận từ bên giao: NTD, DWG, địa hình, bảng tính. Nếu được giao tiếp nhận đợt mới, tách `nhan_YYYYMMDD/`, giữ tên gốc, không chép đè đợt cũ. |
| `03_Khao_sat/` | Kết quả xử lý khảo sát, đối chiếu cọc, DWG khảo sát từ NTD. |
| `04_Mo_hinh_Civil3D/` | Mô hình địa hình, tim, Surface, Corridor, Assembly. |
| `05_Ban_ve_thiet_ke/` | Bình đồ, trắc dọc, trắc ngang, bố trí tờ và bản in kiểm tra. |
| `06_Thuyet_minh/` | Thuyết minh và phụ lục. |
| `07_Khoi_luong/` | Bảng tính, bảng tổng hợp và bản in khối lượng. |
| `08_Du_toan/` | Dự toán và dữ liệu tính giá. |
| `09_Ho_so_ban_giao/` | Gói riêng theo đợt đã kiểm tra, có nêu nguồn và trạng thái; không dùng làm nơi chỉnh sửa. |
| `10_Luu_tru/` | Bản lịch sử được yêu cầu lưu; không tự chuyển bản cũ vào đây. |

Đặt các tệp cùng lần xuất trong một thư mục phiên bản nếu có nhiều tệp. Ví dụ: `output/DongDien/07_Khoi_luong/TCQL1_HaiRanh_R01/` chứa bản tính và PDF tương ứng. Nếu tên đã có, chọn số tiếp theo chưa dùng trong cùng hạng mục, không ghi đè. Khi phải giữ hậu tố riêng như `*_RESULT_A.dwg`, đặt số phiên bản ở thư mục cha. Số phiên bản không biểu thị đã duyệt.

Bản thử cần giữ: ví dụ `output/DongDien/05_Ban_ve_thiet_ke/_TEST/TCQL1_TracDoc_R01/`. Tệp xử lý tạm của tác nhân ở vùng tạm của phiên, không lẫn với hồ sơ. Không tự tạo bản thử nếu nhiệm vụ chỉ yêu cầu đọc.

## 3. Các ngoại lệ dễ chọn nhầm

- **Đồng Điền:** tra NTD dưới `output/DongDien/02_Tai_lieu_dau_vao/`, đối chiếu đúng tuyến và đợt nhận. Có NTD trùng nội dung giữa các thư mục tuyến. So sánh đường dẫn và SHA-256 để phát hiện trùng; không suy tuyến từ tên thư mục, không chạy lặp cùng đầu vào cho cùng tuyến, không tự xóa bản trùng. Không suy rộng quy ước NTD thành quyết định bản DWG nào đã chốt.
- **Hai cây Đồng Điền không độc lập.** `output/DongDien_codex/` có dữ liệu riêng nhưng XML trong `DS_DongDien/` có đường dẫn về `output/DongDien/`. Kiểm tra nguồn thực tế của Xref và Data Shortcuts, kể cả đường dẫn tương đối và tuyệt đối. Giữ nguyên `DS_DongDien/`, `_Shortcuts/`, `0.REF/`, thư mục bản chốt và các tệp `.bak`, `.dwl`, `.dwl2`. Không tự đồng bộ hai cây.
- **Ngoại lệ trong `output/`:** `BD-TD/BDTDA/` là worktree Git riêng (kiểm tra bằng `git worktree list`); `AGYMemory_Windows/` không phải công trình. Các thư mục như `TEST_DD_*`, `TNCT_ThamChieu_*` và gói kỹ năng không mặc nhiên là nguồn sản xuất. Không dọn hàng loạt theo tên hoặc tuổi tệp.
- **Phạm vi của quy tắc:** mở đúng gốc dự án trong Antigravity. [Trợ lý tích hợp](../Assistant/Host/AntigravityConversation.cs) khởi tạo [phiên ACP](../Assistant/Host/AcpClient.cs) từ thư mục riêng ngoài kho; không mặc định phiên đó đã nhận quy tắc ở đây.

Khi bàn giao nhiều tệp, dùng lại danh mục nguồn của đợt nếu có. Nếu chưa có, kèm `DANH_MUC.md` trong **gói mới**, ghi từng hạng mục theo mẫu: `Tuyến | Nguồn và mẫu (đường dẫn tương đối) | Kết quả | Phiên bản | Liên kết phụ thuộc | Đã kiểm tra / còn thiếu`. Không trộn hồ sơ thử, dữ liệu cá nhân hay nhật ký phiên vào gói giao.
