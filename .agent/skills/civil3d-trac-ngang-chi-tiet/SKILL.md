---
name: civil3d-trac-ngang-chi-tiet
description: >-
  Use when the user requests trắc ngang chi tiết (TNCT), vẽ hoặc kiểm tra trắc ngang thiết kế theo cọc, mẫu 4.TNCT TĐC Hạt nhân 2, bảng QTO trên Section View, xếp tờ A3 hoặc rà nhãn cắt ngang Civil 3D. Không dùng thay cho thiết kế mặt cắt điển hình hay tạo PKT.
---

# Trắc ngang chi tiết Civil 3D

## Overview — phạm vi

Dùng dữ liệu mô hình của **bản đích**, quy cách của **mẫu**, và danh sách cọc **đã duyệt**. AI lập phiếu và kiểm tra, Civil 3D giữ liên kết hình học, nhãn và khối lượng. Không coi yêu cầu lập quy trình hoặc xem mẫu là quyền sửa DWG. Trả lời tiếng Việt.

## Dependencies — công cụ

- `civil3d-patterns`: chuẩn Civil 3D, đối chiếu nguồn, style, nhãn và nghiệm thu. `cad-mcad` và hướng dẫn Autodesk khi thao tác DWG; theo [quy trình MCP Civil](../../../docs/MCP_CIVIL3D_2027.md) khi dùng Bridge.
- Chỉ khi cần xử lý riêng nút giao hoặc tạo cấu kiện, chuyển sang `civil3d-corridor-nut-giao` hoặc `civil3d-subassembly-pkt` sau khi được phép. Không tự sửa mô hình để chữa bố cục.
- `uv`: chạy [trình lập phiếu](scripts/tnct.py) ngoại tuyến bằng thư viện chuẩn. Không cần mạng, không gọi CAD từ script.

## Quick Start — ví dụ

> Lập TNCT cho bản sao [đường dẫn DWG], tuyến D10, theo mẫu TĐC Hạt nhân 2. Lập danh sách cọc, nguồn, số bảng dự kiến và đề xuất một tờ thử, chưa ghi DWG.

Nếu chưa có đích mà chỉ hỏi mẫu, dùng dữ liệu tham chiếu và báo giới hạn. Nếu cần vẽ mà thiếu đích, hỏi đường dẫn và phạm vi. Không chọn bản hiện hành thay người dùng. Đọc [Quy tắc chọn lệnh và đối chiếu mẫu](references/mau-va-lenh.md) trước khi ra quyết định.

## Workflow — cách làm

1. **Chỉ đọc.** Xác nhận phiên, tên đầy đủ DWG và quyền bằng `autocad_status`. Chọn mẫu người dùng chỉ định; nếu không có chỉ định riêng, dùng `CAD file/C3D-GT-2024 - Toi uu.dwg`. Nếu thiếu thành phần hoặc không truy cập được, dừng hỏi, không tự thay thế. Chỉ làm việc trên bản sao đã xác định, không sửa mẫu hay tự nâng quyền. Ghi mốc trước khi thao tác.
2. **Kiểm kê.** Dùng `civil3d_inspect` với `document_name` đầy đủ, `action=inspect_all`, đọc tổng quan rồi đọc từng trang chi tiết `summary_only=false`, `page_size=50`, `max_items=500`. Đọc tất cả nhóm không đặt `target_name`; so tổng rồi mới chọn đúng tuyến trong báo cáo (lọc chuỗi có thể khớp một phần). Đọc toàn bộ nhóm cùng tuyến kể cả nhóm rỗng. Rà Profile, Corridor/baseline, phạm vi, nguồn, mặt cắt, Xref, Data Shortcuts, bảng và chỉnh sửa hiện hữu. Không suy ra dữ liệu không có trong phản hồi. Dùng Properties/`LIST` bổ sung theo quyền.
3. **Lập phiếu 04** theo hướng dẫn dưới. Xác minh lại handle, lý trình gốc và chiều cắt của từng cọc trong bản đích. Điền nguồn TN, Top, Datum, mặt phụ, nhóm khung, bộ vật liệu, lý do IN/BỎ/CHỜ và GIỮ/TẠO/KIỂM vào bản làm việc. Nếu không có căn cứ, để CHỜ. BỎ nghĩa là không in, không xóa cọc. Không tự duyệt. Đề nghị kỹ sư chốt phiếu và bản thử trước khi ghi.
4. **Thử đúng một tờ.** Xác nhận lại đích, quyền ghi, phiên và revision. Khi thay đổi ngoài dự kiến, dừng và đọc lại. Đối chiếu bảng chọn lệnh; chỉ chạy thao tác đã được hỗ trợ và cho phép. Lệnh có hộp thoại hoặc chọn điểm: đưa tham số cho kỹ sư chạy; không giả lập đã nhấn OK. Giữ khung đúng, không tạo lại để bổ sung một cọc.
5. **Nghiệm thu.** Sau khi được phép lưu tên mới, mở lại và điền phiếu 05 từng cọc IN: nhóm, tờ, khung, bốn hàng CĐTK → KC-TK → CĐTN → KC-TN, nguồn, MSS, cao độ, khoảng cách, nhãn thật, số bảng theo từng danh sách, đơn vị và chồng lấn. So hình học trước/sau. Đối chiếu PDF với mô hình tại đầu, giữa, cuối và cọc đặc biệt. Ghi ĐẠT/LỖI/CHƯA KIỂM kèm bằng chứng. Không chạy toàn tuyến nếu chưa duyệt tờ thử; khi lỗi, giữ bản trước, không tự chạy lại thao tác ghi.
6. **Bàn giao** đường dẫn mẫu và đích, phạm vi, cọc/khung/bảng theo nhóm, ngoại lệ, liên kết phiếu, phần đã chạy thật và phần cần kỹ sư xử lý. Không coi tệp PDF thử hoặc số bảng trùng tổng là nghiệm thu.

## Utility Scripts — lập phiếu chỉ đọc

Chạy từ gốc dự án trong PowerShell, chọn thư mục đầu ra **chưa tồn tại**. Hai lệnh dưới là hai trường hợp độc lập:

```powershell
$cli = '.agent\skills\civil3d-trac-ngang-chi-tiet\scripts\tnct.py'
# CSV 01–03 đã trích từ bản mẫu; không dùng làm phiếu thi công.
uv run --offline --no-project --python 3.12 python -X utf8 $cli reference 'output\TNCT_ThamChieu_20261221' --output 'output\TNCT_Mau_R01'
# Các trang JSON chi tiết cùng phiên do AI lưu, thay tên bằng tệp thực.
uv run --offline --no-project --python 3.12 python -X utf8 $cli inspect 'trang1.json' 'trang2.json' --output 'output\TNCT_Dich_R01'
```

Mỗi JSON giữ đối tượng kết quả `inspect_all` có `document`, `sample_line_groups` và các trường phân trang bên trong nhóm. Nếu thiếu, bổ sung `document_id` và `revision` từ `autocad_status` **chỉ khi** cùng đường dẫn, PID, phiên và revision trước/sau toàn lượt đọc. Không lưu token. Thiếu trang, thay phiên, thiếu chứng cứ hoặc tổng nhóm không khớp thì dừng. Giữ `summary.sample_line_group_count` của toàn DWG trên từng trang; script từ chối thiếu nhóm. Với quyền chỉ đọc một tuyến, không mở rộng phạm vi: lập phiếu riêng theo dữ liệu được phép, không dùng chế độ kiểm kê toàn DWG.

Kết quả: `tong_hop.json`, `04_Phieu_duyet_coc.csv` (mọi cọc CHỜ), `05_Kiem_tra_sau_ve.csv` (chỉ tiêu đề). `tables=null` trong chế độ inspect là chưa biết, không phải 0. Lý trình MCP đã làm tròn 3 chữ số; `number` không phải handle. Không chép mã mẫu sang bản đích. Chỉ dùng kết quả khi mã thoát bằng 0. Không ghi đè phiếu đã duyệt.

## Common Mistakes — dấu hiệu phải dừng

- Nhiều nhóm hoặc chỉ in một phần: `CTS_Ve_Trac_Ngang_Thiet_Ke` lấy nhóm đầu tiên, chạy toàn tuyến và có thể tắt nguồn không chọn. Không dùng lệnh đó trong trường hợp này.
- Không xóa cọc G, cọc chung lý trình hoặc bảng thứ hai vì chênh số lượng. Không lấy bề mặt có chữ EG trong tên địa chất làm TN.
- Không thay bảng QTO liên kết bằng `CTS_Them_Bang_KL_Cat_Ngang` hoặc chữ `0.00`. Không lấy khảo sát điền hai hàng thiết kế.
