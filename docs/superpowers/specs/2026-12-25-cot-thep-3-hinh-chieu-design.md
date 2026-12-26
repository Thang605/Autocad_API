# Thiết kế bộ lệnh vẽ cốt thép bám cạnh & rải cốt thép 3 hình chiếu (Bằng – Đứng – Cạnh)

**Ngày:** 2026-12-25  
**Phạm vi:** `MyFirstProject` (`Shared/Cad/Rebar2D`, `Shared/UI`, `Commands/AT/*`, `Menu form/ToolPalette*`), `tests/RebarChecks`

---

## 1. Mục tiêu và bối cảnh

Người dùng cần bộ công cụ vẽ và rải cốt thép 2D cho cấu kiện bê tông cốt thép đáp ứng trọn vẹn **2 trường hợp thực tế**:

1. **Trường hợp 1 — Vẽ thanh cốt thép bám cạnh mặt cắt:** chọn các điểm dọc theo các cạnh của mặt cắt bê tông đã vẽ sẵn trên bản vẽ, khai báo khoảng an toàn (lớp bê tông bảo vệ `c`), để lệnh tự dịch vào trong và vẽ thanh cốt thép.
2. **Trường hợp 2 — Rải cốt thép lên cấu kiện bê tông ở 3 hình chiếu (chiếu bằng, chiếu đứng, chiếu cạnh):** nhập thông số cấu kiện và cốt thép trên Form (Cách 2 đã chọn) để sinh đồng bộ 3 hình chiếu khớp kích thước hoặc gọi nhanh từng hình chiếu riêng lẻ.

Toàn bộ lệnh mới phải:
- Tích hợp liền mạch với hệ `Rebar2D` hiện có (`MyFirstProject/Shared/Cad/Rebar2D/`), dùng chung quy chuẩn Layer T27 (`04_BAO_BT`, `05_BAO_COT_THEP`, `06_THEP`, `08_KHUAT`, `03_DIM`, `01_TEXT`, `02_TEXT_TO`, `12_KY_HIEU_BLOCK`), không làm thay đổi `INSUNITS` hay style sẵn có của DWG.
- Gắn dữ liệu thống kê Xrecord (`AT_THEP_2D_V1`) tương thích với `AT_Thong_Ke_Thep`, đảm bảo chọn 1, 2 hay cả 3 hình chiếu của cùng 1 cấu kiện **không bị tính trùng khối lượng**.
- Không làm gãy hoặc thay đổi hành vi của các lệnh hiện có (`AT_Bo_Tri_Thep_2D`, `AT_Rai_Thep_2D`, `AT_Thong_Ke_Thep`, `AT_Ve_Cot_Thep`).
- Tuân thủ kiến trúc lệnh trong `AGENTS.md`: mỗi lệnh 1 thư mục riêng dưới `MyFirstProject/Commands/AT/`, đúng 1 `[CommandMethod]`, có Form WinForms dùng `FormBuilder` / `FieldGroup` / `RebarFields`, lưu trạng thái giữa các lần chạy (`PersistentState`), đăng ký đồng bộ vào `ToolPaletteDataReader.cs` và `ToolPalette.json`.

### Ngoài phạm vi (Non-goals)
- Không tính toán kết cấu (nội lực, hàm lượng thép, kiểm tra tiêu chuẩn chịu lực, chiều dài neo/nối theo TCVN).
- Không tự thay đổi đơn vị bản vẽ (`INSUNITS`) hoặc ép chạy chuẩn hóa toàn bộ DWG.
- Không sinh khối 3D Solid cốt thép; phạm vi là bản vẽ triển khai 2D.

### Điều cần tránh (Anti-goals)
- Không tính trùng khối lượng khi người dùng quét cả 3 block (Bằng, Đứng, Cạnh) trong `AT_Thong_Ke_Thep`.
- Không tạo hình học sai khi lớp bảo vệ quá lớn hoặc đa giác cạnh tự cắt — phải kiểm tra và báo lỗi rõ ràng bằng tiếng Việt trước khi vẽ.
- Không trùng tên `[CommandMethod]` hoặc lệch đồng bộ giữa `ToolPaletteDataReader.cs` và `ToolPalette.json` (bắt buộc qua `CommandCatalogChecks` và `WinFormsUiChecks`).

---

## 2. Phương án đã cân nhắc & lựa chọn

1. **Cách 1 — Vẽ & rải bám trực tiếp lên hình bao bê tông có sẵn ở từng hình chiếu:** linh hoạt cho tiết diện bất kỳ nhưng người dùng phải tự vẽ trước cả 3 biên bê tông và tự khớp kích thước giữa 3 hình chiếu.
2. **Cách 2 (Đã chọn) — Tạo đồng bộ 3 hình chiếu từ thông số trên Form cho Trường hợp 2, kết hợp lệnh vẽ thanh bám cạnh riêng cho Trường hợp 1:**
   - Giữ trọn Trường hợp 1 cho mọi mặt cắt bê tông bất kỳ bằng lệnh `AT_Ve_Thep_Bam_Canh`.
   - Đáp ứng đúng Cách 2 cho Trường hợp 2 với bộ lệnh rải cốt thép 3 hình chiếu (Bằng – Đứng – Cạnh) đồng bộ kích thước `B × H × L`, dùng chung mã thống kê `BarSet.Id`, vừa hỗ trợ sinh cả 3 hình chiếu cùng lúc vừa có lệnh riêng cho từng mặt chiếu.

---

## 3. Danh sách lệnh và tổ chức thư mục

Đặt tất cả lệnh mới vào nhóm **`A4` (`AutoCAD — 4. 3D Solid & Hình học`)** trong `ToolPaletteDataReader.cs` và `ToolPalette.json`, ngay sau `AT_Bo_Tri_Thep_2D` và `AT_Rai_Thep_2D`.

| Tên lệnh (`[CommandMethod]`) | Thư mục dưới `MyFirstProject/Commands/AT/` | Vai trò |
|---|---|---|
| `AT_Ve_Thep_Bam_Canh` | `VeThepBamCanh/` | **TH1:** Chọn các điểm trên các cạnh mặt cắt bê tông + điểm định hướng phía trong + khai báo khoảng an toàn `c` → vẽ thanh thép bám cạnh (mở hoặc kín) kèm ghi chú và dữ liệu thống kê. |
| `AT_Rai_Thep_Ba_Chieu` | `RaiThepBaChieu/` | **TH2 (Tổng hợp):** Sinh đồng bộ cả 3 hình chiếu **Chiếu đứng – Chiếu bằng – Chiếu cạnh** (cho phép bật/tắt từng mặt chiếu trên Form), xếp tự động chuẩn góc chiếu thứ nhất hoặc chọn điểm từng hình, dùng chung 1 `BarSet.Id`. |
| `AT_Rai_Thep_Chieu_Bang` | `RaiThepChieuBang/` | **TH2 (Chiếu bằng):** Gọi nhanh hộp thoại rải thép cấu kiện ở chế độ **Mặt chiếu bằng (`L × B`)**, dùng chung thông số cấu kiện đã lưu gần nhất. |
| `AT_Rai_Thep_Chieu_Dung` | `RaiThepChieuDung/` | **TH2 (Chiếu đứng):** Gọi nhanh hộp thoại rải thép cấu kiện ở chế độ **Mặt chiếu đứng (`L × H`)**, dùng chung thông số cấu kiện đã lưu gần nhất. |
| `AT_Rai_Thep_Chieu_Canh` | `RaiThepChieuCanh/` | **TH2 (Chiếu cạnh):** Gọi nhanh hộp thoại rải thép cấu kiện ở chế độ **Mặt chiếu cạnh (`B × H`)**, dùng chung thông số cấu kiện đã lưu gần nhất. |

> **Quyết định thiết kế (chia sẻ tránh trùng lặp code):** Cả 4 lệnh TH2 chia sẻ lõi tính toán trong `Shared/Cad/Rebar2D/Core/Member3ViewSpec.cs`, bộ vẽ CAD trong `Shared/Cad/Rebar2D/Rebar3ViewRenderer.cs` và lớp cơ sở Form/trạng thái chung trong `Shared/UI/Rebar3ViewFormBase.cs`. Mỗi thư mục lệnh vẫn có đầy đủ `<Name>.Command.cs`, `<Base>Options.cs`, `<Base>Service.cs`, `<Base>Form.cs`, `<Base>Form.Layout.cs`, `<Base>Form.Settings.cs` đúng chuẩn `AGENTS.md` và nhỏ gọn (≤ 200 dòng/tệp).

---

## 4. Thiết kế chi tiết Trường hợp 1 — `AT_Ve_Thep_Bam_Canh`

### 4.1. Đầu vào trên Form (`VeThepBamCanhForm`)
- **Nhóm 1 — Thông tin thanh thép:**
  - Ký hiệu cấu kiện (`Name`, tối đa 24 ký tự, mặc định `"CK1"`).
  - Số hiệu thanh (`Mark`, mặc định `"01"`).
  - Số cấu kiện giống nhau (`Members`, mặc định `1`).
  - Đường kính `Ø` (`Diameter`, mm, `1..100`, mặc định `16`).
  - Số thanh / cấu kiện (`Count`, mặc định `1`).
- **Nhóm 2 — Khoảng an toàn & hình dạng:**
  - Khoảng an toàn / bê tông bảo vệ `c` (`CoverMm`, mm, `> 0`, mặc định `25`).
  - Checkbox **"Tính khoảng an toàn tới mép ngoài thanh"** (mặc định bật):
    - Bật: khoảng dịch tim thanh `d = c + Ø / 2`.
    - Tắt: khoảng dịch tim thanh `d = c`.
  - Kiểu thanh (`ComboBox`): **"Thanh hở (thép dọc / thép uốn)"** hoặc **"Khung kín (thép đai)"**.
  - Checkbox **"Thụt lớp bảo vệ ở 2 đầu thanh hở"** (mặc định bật; vô hiệu hóa khi chọn Khung kín).
  - Chiều dài móc bẻ vuông góc vào trong ở 2 đầu (`HookMm`, mm, `>= 0`, mặc định `0` — chỉ áp dụng cho thanh hở).
  - Cộng dài thống kê (`ExtraMm`, mm, `>= 0`, mặc định `0` — chỉ cộng vào thống kê, không vẽ).
- **Nhóm 3 — Trình bày:** dùng `RebarFields` (Đơn vị DWG: mm/cm/m; Tỷ lệ in `1:N`).
- **Thao tác chọn trên bản vẽ (`ed.StartUserInteraction`):**
  1. Chọn lần lượt các điểm nằm trên các cạnh mặt cắt bê tông (tối thiểu 2 điểm cho thanh hở, tối thiểu 3 điểm không thẳng hàng cho khung kín; Enter để kết thúc; các điểm phải cùng cao độ Z trong mặt phẳng XY WCS, chấp nhận sai số `1e-6`).
  2. Chọn 1 điểm nằm về **phía bên trong cấu kiện** (phía an toàn để lùi lớp bảo vệ).

### 4.2. Thuật toán hình học thuần (`Shared/Cad/Rebar2D/Core/EdgeRebar.cs`)
- Làm việc hoàn toàn bằng đơn vị **mm** trong mặt phẳng 2D `(X, Y)`.
- Loại bỏ điểm trùng liên tiếp (khoảng cách `< 1e-6` mm); từ chối nếu còn `< 2` điểm (thanh hở) hoặc `< 3` điểm (khung kín) hoặc có hai đoạn liên tiếp ngược chiều nhau (`180°`).
- **Xác định hướng vào trong (`inwardSign ∈ {+1, -1}`):**
  - Với mỗi đoạn `Pi -> Pi+1`, tính pháp tuyến trái `N = (-dy, dx) / len`.
  - Tìm đoạn gần điểm định hướng `Pin` nhất (theo khoảng cách vuông góc tới đoạn thẳng). Dùng tích có hướng `(Pi+1 - Pi) × (Pin - Pi)` (nếu bằng 0 thì kiểm tra đoạn kế tiếp hoặc diện tích có dấu với đa giác kín). Nếu vẫn bằng 0 (điểm `Pin` nằm đúng trên cạnh), báo lỗi rõ yêu cầu chọn điểm nằm hẳn về phía trong bê tông.
- **Dịch song song từng đoạn (Offset & Miter Join):**
  - Mỗi đoạn `i` dịch theo `inwardSign * N_i * d`.
  - Tại mỗi đỉnh nối giữa đoạn `i` và `i+1`:
    - Nếu hai đoạn gần song song cùng chiều (`|cross| < 1e-6`), lấy điểm cuối đoạn `i` đã dịch.
    - Ngược lại, giải giao điểm đường thẳng 2D (miter join). Giới hạn an toàn: nếu khoảng cách từ đỉnh gốc tới giao điểm `> 10 * d` (góc quá nhọn) thì báo lỗi rõ để tránh phóng đỉnh vô hạn.
  - Với **thanh hở**: nếu bật "Thụt lớp bảo vệ ở 2 đầu", cắt ngắn điểm đầu theo hướng tiếp tuyến `+T_first * trim` và điểm cuối theo `-T_last * trim`, trong đó:
    - Nếu `HookMm == 0` (đầu cắt thẳng): `trim = CoverMm`.
    - Nếu `HookMm > 0` (bẻ móc vuông góc vào trong): `trim = d` (`CoverMm + Diameter / 2` khi tính tới mép ngoài thanh, hoặc `CoverMm` khi tính theo tim) để mép ngoài đoạn móc vẫn cách mặt đầu bê tông đúng lớp bảo vệ `c` và khớp hình học với thanh chữ U vẽ từ 3 cạnh.
    - Kiểm tra mọi đoạn sau khi dịch/thụt phải giữ nguyên chiều dương (`dot(P'_i+1 - P'_i, T_i) > 1e-3`); nếu bị đảo chiều (mặt cắt quá nhỏ so với khoảng an toàn) → báo lỗi rõ.
  - Nếu `HookMm > 0` (thanh hở): thêm 1 đỉnh ở đầu `P'_0 + inwardSign * N_first * HookMm` và 1 đỉnh ở cuối `P'_n + inwardSign * N_last * HookMm`.
  - Với **khung kín**: nối miter giữa đoạn cuối và đoạn đầu, kiểm tra tất cả cạnh giữ chiều dương và chu vi dương.
- **Tính chiều dài thống kê:** `LengthMm = tổng độ dài các đoạn đã vẽ (mm) + ExtraMm`.

### 4.3. Hiển thị CAD & Metadata
- Vẽ thành Block `AT_THEP_BAM_<Guid>` tại điểm chèn `P0` (toàn bộ tọa độ trong block quy về gốc `(0, 0)` theo hệ `RebarDrawing`).
- Layer nét thép: `06_THEP` cho thanh hở, `05_BAO_COT_THEP` cho khung kín.
- Ghi chú Callout trên layer `03_DIM` + `01_TEXT` dẫn từ trung điểm đoạn dài nhất hướng ra phía ngoài (ngược `inwardSign`): `({Mark}) {Count}%%c{Diameter}  L={LengthMm:0.##}` (kèm `SL: {Members}` nếu `Members > 1`).
- Gắn Xrecord `AT_THEP_2D_V1` với `BarSet(id, [new Bar(Name, Mark, "Bám cạnh", Diameter, Count, Members, LengthMm)])`.

---

## 5. Thiết kế chi tiết Trường hợp 2 — Bộ lệnh rải cốt thép 3 hình chiếu (Bằng – Đứng – Cạnh)

### 5.1. Thông số đầu vào (`Member3ViewSpec` trong `Shared/Cad/Rebar2D/Core/Member3ViewSpec.cs`)
- **Nhóm 1 — Cấu kiện bê tông (mm):**
  - Ký hiệu cấu kiện (`Name`, mặc định `"D1"`), Số cấu kiện giống nhau (`Members`, mặc định `1`).
  - Rộng `B` (`Width`, mặc định `300`), Cao `H` (`Height`, mặc định `500`), Dài `L` (`Length`, mặc định `6000`).
  - Khoảng an toàn / bảo vệ đến mép ngoài đai (`Cover`, mặc định `25`, áp dụng cả hai đầu theo chiều `L`).
- **Nhóm 2 — Thép chủ dọc (rải theo bề rộng `B`):**
  - `01` Lớp trên: chế độ rải (**Theo số thanh** hoặc **Theo bước tối đa `a`**), số thanh (`TopCount`, mặc định `2`) / bước tối đa (`TopStep`, mặc định `150`), đường kính `Ø` (`TopDia`, mặc định `16`), cộng dài neo/nối (`TopExtra`, mặc định `0`).
  - `02` Lớp dưới: chế độ rải (**Theo số thanh** hoặc **Theo bước tối đa `a`**), số thanh (`BottomCount`, mặc định `3`) / bước tối đa (`BottomStep`, mặc định `150`), đường kính `Ø` (`BottomDia`, mặc định `20`), cộng dài neo/nối (`BottomExtra`, mặc định `0`).
- **Nhóm 3 — Thép đai / thép rải ngang (rải dọc chiều dài `L`):**
  - `03` Đường kính đai (`TieDia`, mặc định `8`), chế độ rải (**Theo bước tối đa `a`** hoặc **Theo số thanh**), bước tối đa (`TieStep`, mặc định `150`) / số thanh (`TieCount`, mặc định `41`), cộng móc đai (`TieExtra`, mặc định `160`).
- **Nhóm 4 — Hình chiếu & Bố trí:**
  - 3 Checkbox chọn hình chiếu cần vẽ: **Chiếu đứng (`L × H`)**, **Chiếu bằng (`L × B`)**, **Chiếu cạnh (`B × H`)**.
    - `AT_Rai_Thep_Ba_Chieu`: mặc định bật cả 3.
    - `AT_Rai_Thep_Chieu_Bang`: mặc định chỉ bật Chiếu bằng.
    - `AT_Rai_Thep_Chieu_Dung`: mặc định chỉ bật Chiếu đứng.
    - `AT_Rai_Thep_Chieu_Canh`: mặc định chỉ bật Chiếu cạnh.
  - Checkbox **"Tự động xếp theo chuẩn 3 hình chiếu thẳng góc"** (mặc định bật khi chọn ≥ 2 hình chiếu; tắt thì cho chọn từng điểm chèn).
  - Checkbox **"Dùng chung mã thống kê với lần vẽ gần nhất cùng thông số"** (mặc định bật):
    - Lưu bộ nhớ đệm `Guid` theo khóa `(Database, Name, Members, Member3ViewSpec, DraftUnits)`. Khi người dùng vẽ lần lượt các vai trò khác nhau (`DUNG`, `BANG`, `CANH`) với cùng khóa trên cùng DWG, các block mang tên khác nhau (`AT_THEP_DUNG_<Guid>`, `AT_THEP_BANG_<Guid>`, `AT_THEP_CANH_<Guid>`) nên cùng chia sẻ 1 `BarSet.Id` để `AT_Thong_Ke_Thep` không tính trùng.
    - Nếu `BlockTable` của DWG đã tồn tại bất kỳ tên block nào trong danh sách vai trò sắp vẽ (ví dụ vẽ lặp lại `AT_Rai_Thep_Chieu_Dung` lần thứ 2) hoặc thay đổi khóa thông số / đổi DWG / tắt checkbox, lệnh tự động cấp `Guid` mới (tránh `eDuplicateRecordName` và không ghi đè block cũ).
- **Nhóm 5 — Trình bày:** `RebarFields` (Đơn vị DWG, Tỷ lệ in `1:N`) + nhãn tóm tắt nhanh số thanh & tổng khối lượng (kg) cập nhật theo thời gian thực khi gõ số.

### 5.2. Hình học 3 hình chiếu (sơ đồ chuẩn chiếu góc thứ nhất)

```text
  [ MẶT CHIẾU ĐỨNG (L × H) ]                  [ MẶT CHIẾU CẠNH (B × H) ]
  ┌─────────────────────────────┐             ┌──────────┐
  │ ═══(01)═══ lớp trên ═══════ │  ← y=H-o1   │ ┌──────┐ │  ← đai kín (lùi t)
  │ │  │  │  │ (03) đai a │  │  │             │ │ ○  ○ │ │  ← chấm tròn (01)
  │ │  │  │  │            │  │  │             │ │      │ │
  │ ═══(02)═══ lớp dưới ═══════ │  ← y=o2     │ │ ○ ○ ○│ │  ← chấm tròn (02)
  └─────────────────────────────┘             └──────────┘
        ↑ thẳng hàng dọc theo L
  [ MẶT CHIẾU BẰNG (L × B) ]
  ┌─────────────────────────────┐
  │ ═══ (01) lớp trên (nét liền)│  ← nhìn từ trên xuống: 06_THEP
  │ ─ ─ (02) lớp dưới (nét khuất)│ ← khuất bên dưới: 08_KHUAT
  │ │  │  │  │ (03) đai a │  │  │  ← vạch ngang chạy từ y=t đến B-t
  └─────────────────────────────┘
```

Chi tiết từng hình chiếu (tọa độ cục bộ mm trong block, gốc `(0, 0)` ở góc trái dưới biên bê tông):
1. **Mặt chiếu đứng — Block `AT_THEP_DUNG_<Guid>` (`L × H`):**
   - Biên bê tông `0..L × 0..H` (`04_BAO_BT`).
   - Các thanh đai `(03)` tại `x_i = t + i * pitch_tie` từ `y = t` đến `y = H - t` (`05_BAO_COT_THEP`).
   - Thép chủ lớp trên `(01)` tại `y = H - offset_top`, lớp dưới `(02)` tại `y = offset_bot`, chạy từ `x = Cover` đến `x = L - Cover` (`06_THEP`).
   - Callout `(01)`, `(02)`, `(03)` đặt phía bên phải hình, tiêu đề `MẶT CHIẾU ĐỨNG  {Name}`, chú thích `{L} x {H} mm  c={Cover}  SL: {Members}`.
2. **Mặt chiếu bằng — Block `AT_THEP_BANG_<Guid>` (`L × B`):**
   - Biên bê tông `0..L × 0..B` (`04_BAO_BT`).
   - Các thanh đai / thép ngang `(03)` tại `x_i = t + i * pitch_tie` từ `y = t` đến `y = B - t` (`05_BAO_COT_THEP`).
   - Theo quy ước hình chiếu bằng nhìn từ trên xuống:
     - Thép chủ lớp trên `(01)` tại `y_k = offset_top + k * pitch_top`, chạy từ `x = Cover` đến `x = L - Cover`: luôn vẽ trên `06_THEP` (nét liền).
     - Thép chủ lớp dưới `(02)` tại `y_j = offset_bot + j * pitch_bot`, chạy từ `x = Cover` đến `x = L - Cover`: luôn vẽ trên `08_KHUAT` (nét đứt khuất). Giữ đúng tọa độ hình học thật theo mm, không dịch giả tạo tọa độ.
   - Callout `(01)`, `(02)`, `(03)` đặt phía bên phải hình, tiêu đề `MẶT CHIẾU BẰNG  {Name}`, chú thích `{L} x {B} mm  c={Cover}  SL: {Members}`.
3. **Mặt chiếu cạnh — Block `AT_THEP_CANH_<Guid>` (`B × H`):**
   - Biên bê tông `0..B × 0..H` (`04_BAO_BT`).
   - Khung đai kín `(03)` lùi vào `t = Cover + TieDia / 2` (`05_BAO_COT_THEP`).
   - Chấm tròn mặt cắt thép chủ lớp trên `(01)` tại `(offset_top + k * pitch_top, H - offset_top)` và lớp dưới `(02)` tại `(offset_bot + j * pitch_bot, offset_bot)` (`06_THEP`).
   - Callout `(01)`, `(02)`, `(03)` đặt phía bên phải hình, tiêu đề `MẶT CHIẾU CẠNH  {Name}`, chú thích `{B} x {H} mm  c={Cover}  SL: {Members}`.

**Tự động xếp vị trí khi chọn nhiều hình chiếu (gốc chèn `P0`):**
- Nếu có Chiếu đứng: đặt tại `P0 = (x0, y0)`.
- Chiếu cạnh: đặt bên phải Chiếu đứng tại `(x0 + L + gapX, y0)` (với `gapX = max(18 * textHeight, 0.35 * B)` để không đè callout bên phải Chiếu đứng).
- Chiếu bằng: đặt ngay dưới Chiếu đứng tại `(x0, y0 - B - gapY)` (với `gapY = max(10 * textHeight, 0.35 * H)` để không đè tiêu đề và chú thích dưới Chiếu đứng).
- Nếu chỉ chọn Chiếu bằng + Chiếu cạnh (không chọn Chiếu đứng): Chiếu bằng tại `P0`, Chiếu cạnh tại `(x0 + L + gapX, y0)`.

---

## 6. Cập nhật tương thích `Schedule.cs` & `RebarDrawing.cs`

1. **`Schedule.cs` (`BarSet`):**
   - Mở rộng regex tên block trong `BarSet.ReadView`:
     `\AAT_THEP_(NGANG|DOC|RAI|BANG|DUNG|CANH|BAM)_([0-9a-f]{32})\z`
   - Khớp loại hình chiếu:
     - `RAI` hoặc `BAM` ↔ `set.Bars.Length == 1` (`Kind` là `"Mẫu"` hoặc `"Bám cạnh"`).
     - `NGANG`, `DOC`, `BANG`, `DUNG`, `CANH` ↔ `set.Bars.Length == 3` (`01/Trên`, `02/Dưới`, `03/Đai`).
   - Toàn bộ validation và khử trùng lặp theo `Guid` trong `Schedule.Collect` giữ nguyên — tự động khử trùng cho cả 3 hình chiếu `BANG + DUNG + CANH` và tương thích hoàn toàn với `AT_Thong_Ke_Thep`.
2. **`RebarDrawing.cs`:**
   - Bổ sung tạo mặc định layer `08_KHUAT` đúng chuẩn T27 (`ColorIndex = 25`, `LineWeight013`, nạp linetype `HIDDEN2` từ `acadiso.lin` nếu chưa có trong `LinetypeTable`, fallback an toàn về `Continuous` nếu không tìm thấy file `.lin`) khi DWG chưa có layer này.
   - Giữ nguyên nguyên tắc không sửa layer/style sẵn có của người dùng.
3. **Thông báo trong `ThongKeThepService.cs`:**
   - Cập nhật câu nhắc khi không tìm thấy block để liệt kê thêm các lệnh mới (`AT_Ve_Thep_Bam_Canh`, `AT_Rai_Thep_Ba_Chieu`, `AT_Rai_Thep_Chieu_Bang/Dung/Canh`).

---

## 7. Kế hoạch kiểm thử & nghiệm thu

1. **Kiểm thử tự động không cần CAD (`tests/RebarChecks`):**
   - Bổ sung kiểm thử `EdgeRebar`: cạnh thẳng 2 điểm, góc L, chữ U, đa giác kín chữ nhật & hình thang; kiểm tra offset tới mép ngoài vs tim thanh, thụt 2 đầu, móc bẻ 2 đầu, chọn phía trái/phải, và tất cả trường hợp từ chối (quá hẹp, điểm trùng, điểm định hướng nằm trên cạnh, góc quá nhọn).
   - Bổ sung kiểm thử `Member3ViewSpec`: rải theo bước và theo số thanh cho lớp trên/dưới/đai; tọa độ 3 hình chiếu Bằng – Đứng – Cạnh; khử trùng lặp `Schedule.Collect` khi gộp `BANG + DUNG + CANH` cùng `Guid` và kết hợp với `BAM`; xác nhận 100% kiểm thử cũ không hồi quy.
2. **Kiểm thử hệ thống kho lệnh & UI:**
   - Chạy `BuildProject.ps1` xác nhận `0 Error(s)`.
   - Chạy `tests/RebarChecks`, `tests/CommandCatalogChecks`, `tests/WinFormsUiChecks`, `tests/SourceEncodingChecks`.
3. **Nghiệm thu hướng dẫn sử dụng:** cập nhật ghi chú lệnh mới khi bàn giao.
