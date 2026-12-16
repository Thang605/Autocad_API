# Quy tắc dự án AutoCAD/Civil 3D — bản tinh gọn

**Nguồn chuẩn:** tuân thủ đầy đủ `AGENTS.md` cho UI, Persistent State, transaction, naming, kiến trúc lệnh và worktree Antigravity/Codex. File này chỉ giữ các quy tắc độc nhất để giảm trùng lặp token.

## Báo tiến độ
- Khi chưa bắt đầu, nói “sẽ làm”, không nói “đang chạy”. Khi đã thực hiện, nêu thao tác hoặc kết quả cụ thể. Nếu chỉ đang thử trên bản sao, nói rõ bản bàn giao chưa đổi. Nếu bị chặn hoặc lệnh lỗi, nêu bước chưa xong và cách xử lý tiếp theo. Chỉ báo hoàn tất khi đã xác nhận kết quả tại đúng nơi người dùng yêu cầu.

## Build và MCP
- Khi kiểm tra kết nối hoặc nghiệm thu MCP Civil 3D, mặc định chỉ đọc và bảo toàn DWG gốc. Nếu chưa xác định duy nhất phiên và bản vẽ người dùng muốn kiểm tra, hỏi trước khi đọc chi tiết; không tự chọn bản hiện hành chỉ vì người dùng gọi là “TEST”. Xác nhận đọc không cho phép ghi, lưu, đổi quyền hoặc reload DLL.
- Khi nghiệm thu trực tiếp, làm theo [quy trình MCP Civil 3D](docs/MCP_CIVIL3D_2027.md). Báo riêng kết quả giả lập, kết quả trên CAD thật và các thao tác chưa thử; không suy từ số công cụ được liệt kê ra số công cụ đã kiểm thử.
- Sau mọi sửa/tạo/refactor code, chạy và xác nhận `0 Error(s)`:
  `powershell -ExecutionPolicy Bypass -NoProfile -File "c:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\BuildProject.ps1"`.
- Với yêu cầu tạo rãnh, mương, bó vỉa hoặc cấu kiện cho Assembly/Corridor, ưu tiên tạo **Subassembly PKT/SAC** bằng quy trình `civil3d-subassembly-pkt`; không thay thế bằng polyline 2D nếu người dùng chưa yêu cầu bản vẽ phác thảo.
- Giữ đúng điểm gốc và hướng người dùng chỉ định; mặc định của quy trình rãnh đã duyệt là gốc mép ngoài trái, triển khai sang phải.
- Không báo Subassembly đã hoàn thành nếu PKT/SAC chưa được mở và kiểm tra hình học, điểm/link/shape và lỗi SAC.
- Trong worktree Codex chạy `.\BuildProject.ps1`. Khi gọi `autocad_execute_lisp`, không viết comment `;` trong chuỗi `lisp_code` nhiều dòng.

## Hạ tầng build/reload
- Output ngoài Dropbox: `C:\Dropbox\0.AI AGENT\6.C#\Autocad 2026_API\{ProjectName}\bin\{Config}\`; `AppendTargetFrameworkToOutputPath=false`, không có thư mục TFM.
- SDK ưu tiên `$env:USERPROFILE\.dotnet`; khi gọi dotnet trực tiếp đặt `DOTNET_ROOT` và thêm vào `PATH`.
- Nếu `CAD_Reloader.dll` bị AutoCAD khóa, build tạm bằng `/p:OutputPath="C:\CadBuild\...\Debug_new"`. `CAD_Reloader` dùng `NETRELOAD`/`RELOAD`/`NETRELOADUI`; `NetReload` dùng `NRL`; không đăng ký lệnh trùng.
- PowerShell nối lệnh bằng `;`, không dùng `&&`.

## Git và Jules
- Cuối yêu cầu, sau build thành công, chỉ `git add` + `git commit` cục bộ; không tự `git push`. Commit tiếng Việt không dấu theo conventional commits. Không commit output build hoặc `last_dll.txt`, `last_reload.lsp`.
- Jules AutoCAD: 00:00 quét; 08:00 automation `daily-jules-autocad-review` kiểm tra/phê duyệt.

## Quy chuẩn bản vẽ mẫu
- Khi dựng hoặc chỉnh bản vẽ Civil 3D theo mẫu của người dùng, dùng bản sao của mẫu được chỉ định và đối chiếu style, nhãn, bảng dữ liệu đang gán cho các đối tượng cùng chức năng. Không coi việc có sẵn style trong thư viện là đã áp dụng đúng mẫu. Nếu chưa xác định được mẫu hoặc thiếu style tương ứng, nêu rõ và hỏi trước khi thay thế.
- Với hồ sơ chỉ có địa hình tự nhiên, không dùng số đo khảo sát để điền các hàng thiết kế. Trước khi báo đạt, lưu và mở lại bản kết quả trong Civil 3D để kiểm tra style, nhãn, nguồn dữ liệu và hình học theo hướng dẫn Civil 3D Command Patterns. Nếu chưa kiểm tra được, nói rõ phần còn thiếu.
- Không Annotative: `ANNOTATIVEDWG=0`; gốc 1:1000: `INSUNITS=6`, `DIMLFAC=1.0`, `DIMDEC=2`; `k=N/1000.0`.
- `TextStyle Standard`: `tahoma.ttf`, `WidthFactor=0.9`, `Height=0`; text thường `2.0*k`, tiêu đề `3.5*k`.
- 15 DimStyle `1-10`…`1-10000` nhân bản từ `1-1000`; `DIMTXT=2.0`, `DIMASZ=1.8`, `DIMSCALE=k`.
- MLeader `T27-LEADER`/`Standard`, `TextStyle=Standard`, `TextHeight=2.0`, `ArrowSize=1.8`, `ScaleFactor=k`.
- 15 layer chuẩn: `01_TEXT`, `02_TEXT_TO`, `03_DIM`, `04_BAO_BT`, `05_BAO_COT_THEP`, `06_THEP`, `07_TRUC`, `08_KHUAT`, `09_HATCH`, `10_RANH_GIOI`, `11_VIEWPORT`, `12_KY_HIEU_BLOCK`, `13_MAT_DAT_TN`, `14_HA_TANG_TALUY`, `15_KHUNG_BANG`; dùng Lineweight ByLayer, Polyline giữ `Global width=0.0`.
- `LTSCALE=1.0`; `CELTSCALE=HPSCALE=MLEADERSCALE=k`; đổi tỷ lệ nhân `Hatch.PatternScale` và `Curve.LinetypeScale` theo `k_đích/k_nguồn` (`AR-CONC=0.02`, `BT-01,_O=0.05` ở 1:100); mặt cắt BTCT không Hatch đè vùng lõi có cốt đai/cốt chủ.
