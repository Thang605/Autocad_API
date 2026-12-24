# THỐNG KÊ LỆNH `[CommandMethod]` TRONG DỰ ÁN

> **Bản kiểm kê lịch sử:** số lượng dưới đây phản ánh thời điểm kiểm kê, không phải bản hiện hành. Bản chuyển sang Antigravity trực tiếp đã bỏ lệnh cấu hình trợ lý AI. Dùng `AT_Khoi_Dong_Mcp_Bridge` để quản lý kết nối.

## Tổng quan (Đã kiểm kê từ mã nguồn)
- **Tổng số file `.cs` khai báo `[CommandMethod]`**: **138 file** (136 file trong `MyFirstProject`, 1 file trong `CAD_Reloader`, 1 file trong `NetReload`).
- **Tổng số lệnh `[CommandMethod]` thực thi**: **231 lệnh** (**0** trùng lặp):
  - **`MyFirstProject`**: **221 lệnh** (`AT`: 77, `CT`: 21, `CTA`: 9, `CTC`: 20, `CTP`: 15, `CTS`: 65, `CTT`: 10, `Legacy/Other`: 4)
  - **`CAD_Reloader`**: **9 lệnh** (`CAD_Reloader/NetReloadCommands.cs`)
  - **`NetReload`**: **1 lệnh** (`NetReload/Commands.cs`)
- **Đối chiếu ToolPalette**:
  - `ToolPaletteDataReader.GetDefaultCommands()`: **218 lệnh** (0 trùng lặp)
  - `ToolPalette.json`: **218 lệnh** (0 trùng lặp, đồng bộ 1:1 với `ToolPaletteDataReader.cs`)
  - 4 alias kế thừa của Palette trong `MyFirstProject/Menu form/ToolPaletteLoader.cs` không đưa lên bảng nút: `SHOW_PALETTE`, `HIDE_PALETTE`, `RELOAD_PALETTE`, `PALETTE_CONFIG`
  - 1 lệnh bước tiếp nội bộ trong `MyFirstProject/Acad Tool/16.AT_TextToSolid.TextStep2.cs`: `AT_Text_To_Solid_Step2` (gọi tự động sau `TXTEXP`)
  - 2 lệnh của `CAD_Reloader` có nút trên ToolPalette: `RELOAD`, `RELOADUI`
  - Toàn bộ 218 lệnh trong `ToolPaletteDataReader` / `ToolPalette.json` khớp 100% với `[CommandMethod]` thực tế.
- **Ghi chú loại trừ XML doc**: `MyFirstProject/Shared/Cad/CommandGuard.cs` có chứa chuỗi ví dụ `[CommandMethod("CTT_Ten_Lenh")]` bên trong thẻ comment `/// <code>...</code>`; không phải lệnh đăng ký thật nên không tính vào tổng số **221** của `MyFirstProject`.
- **Cập nhật tách file cấu trúc (Workstream 3 & 5)**: đã phản ánh các cụm file tách mới (`07.Sampleline*.cs`, `Commands/CTS/DieuChinhDuongTuNhien/*`, `17.CTSV_XuatKhoiLuongRaExcel*.cs`, `28.CTC_TaoCooridor_DuongDoThi_RePhai*.cs`, `34.AT_Clip3dSolid*.cs`, `16.AT_TextToSolid*.cs`, `38.AT_KhoiDongMcpBridge.cs` + `38.AT_McpBridge_*.cs`).

---

## `MyFirstProject/Acad Tool` (65 lệnh — 39 file có `[CommandMethod]`)

### `01.CAD.cs` (14 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 1 | `AT_Text_Link` |
| 2 | `AT_Danh_So_Thu_Tu_Legacy` |
| 3 | `AT_Xoay_Doi_Tuong_Theo_2_Diem` |
| 4 | `AT_Text_Layout` |
| 5 | `AT_Tao_Moi_Text_Layout` |
| 6 | `AT_Dim_Layout_2` |
| 7 | `AT_Dim_Layout` |
| 8 | `AT_Block_Layout` |
| 9 | `AT_Label_From_Text` |
| 10 | `AT_Xoa_Doi_Tuong_Cung_Layer` |
| 11 | `AT_Xoa_Doi_Tuong_3d_Solid_Body` |
| 12 | `AT_Update_Layout` |
| 13 | `AT_Offset_2_Ben` |
| 14 | `AT_Annotative_Scale_Current_Only` |

### `02.AT_Solid_frompolyline.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 15 | `AT_Surface_From_Polyline` |

### `03.Command_XUATBANG_ToaDoPolyline.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 16 | `AT_Xuat_Bang_Toa_Do_Polyline` |

### `05.AT_TaoOutline.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 17 | `AT_Tao_Outline` |

### `07.CA_CopyVaDichTiengAnh.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 18 | `AT_Copy_Va_Dich_Tieng_Anh` |

### `08.AT_DocNgang.cs` (3 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 19 | `AT_Do_Doc` |
| 20 | `AT_Do_Doc_Simple` |
| 21 | `AT_Do_Doc_Object` |

### `09.AT_Xref_all_file.cs` (4 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 22 | `AT_Xref_All` |
| 23 | `AT_Xref_All_Overlay` |
| 24 | `AT_Xref_Attach_To_Overlay` |
| 25 | `AT_Xref_Attach_To_Overlay_File` |

### `10.AT_XuatXref.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 26 | `AT_Xref_To_Block` |

### `11.AT_XoayDoiTuong_TheoViewport.cs` (2 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 27 | `AT_Xoay_Doi_Tuong_Theo_Viewport` |
| 28 | `AT_Xoay_Doi_Tuong_Theo_Viewport_V2` |

### `12.AT_BoTri_ViewPort_TheoHinh.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 29 | `AT_Bo_Tri_Viewport_Theo_Hinh` |

### `13.AT_Xoay_ViewPort_Theo2Diem.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 30 | `AT_Xoay_Viewport_Theo_2_Diem` |

### `14.AT_TaoBlock_TungDoiTuong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 31 | `AT_Tao_Block_Tung_Doi_Tuong` |

### `15.AT_InModel_HangLoat.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 32 | `AT_In_Model_Hang_Loat` |

### `16.AT_TextToSolid*.cs` (3 lệnh — đã tách thành `16.AT_TextToSolid.cs`, `.TextStep2.cs`, `.TextHelpers.cs`, `.PolysToSolid.cs`, `.PolysGeometry.cs` & `TextToSolidForm.cs`)
| STT | File khai báo | Lệnh CommandMethod |
|-----|---------------|--------------------|
| 33 | `16.AT_TextToSolid.cs` | `AT_Text_To_Solid` |
| 34 | `16.AT_TextToSolid.TextStep2.cs` | `AT_Text_To_Solid_Step2` |
| 35 | `16.AT_TextToSolid.PolysToSolid.cs` | `AT_Polys_To_Solid` |

### `17.AT_InBanVe_TheoBlock.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 36 | `AT_In_Ban_Ve_Theo_Block` |

### `18.AT_Danh_SoThuTu_ChoBlock.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 37 | `AT_Danh_So_Thu_Tu_Cho_Block` |

### `19.AT_DIM_DUONGCONG.CS` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 38 | `AT_Dim_Duong_Cong` |

### `20.AT_TXTEXP.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 39 | `AT_Explode_Text` |

### `21.AT_CanLe_cho_text.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 40 | `AT_Can_Le_Cho_Text` |

### `22.AT_Copy_Array.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 41 | `AT_Copy_Array` |

### `23.AT_TongKichThuoc_Replace.cs` (8 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 42 | `AT_Tong_Do_Dai_Replace` |
| 43 | `AT_Tong_Do_Dai_Full` |
| 44 | `AT_Tong_Do_Dai_Replace_2` |
| 45 | `AT_Tong_Do_Dai_Replace_Cong_Them` |
| 46 | `AT_Tong_Dien_Tich_Full` |
| 47 | `AT_Tong_Dien_Tich_Replace` |
| 48 | `AT_Tong_Dien_Tich_Replace_2` |
| 49 | `AT_Tong_Dien_Tich_Replace_Cong_Them` |

### `24.AT_ThemDoiTuongMau.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 50 | `AT_Them_Doi_Tuong_Mau` |

### `26.AT_ChuanHoaBang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 51 | `AT_Chuan_Hoa_Bang` |

### `26.AT_CN_CopyNoiDungText.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 52 | `AT_Copy_Noi_Dung_Text` |

### `27.AT_Danh_SoThuTu_Text.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 53 | `AT_Danh_So_Thu_Tu_Text` |

### `28.AT_XuatBang_CadRaExcel.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 54 | `AT_Xuat_Bang_Cad_Ra_Excel` |

### `29.AT_ChuanHoaBanVe.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 55 | `AT_Chuan_Hoa_Ban_Ve` |

### `30.AT_CapNhatMauLayer.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 56 | `AT_Cap_Nhat_Mau_Layer` |

### `31.AT_CapNhatMauVaPropertySet.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 57 | `AT_Cap_Nhat_Mau_Va_Property_Set` |

### `32.AT_TatVPFreezeLayer.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 58 | `AT_Tat_VP_Freeze_Layer` |

### `33.AT_CutSolidBodyToClipboard.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 59 | `AT_Cut_Solid_Body_To_Clipboard` |

### `34.AT_Clip3dSolid.cs` (1 lệnh — tách helper sang `34.AT_Clip3dSolid.Targets.cs`, `.SolidBoolean.cs`, `.SurfaceBoolean.cs`, `.Boundaries.cs`, `.Helpers.cs`)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 60 | `AT_Clip_3d_Solid` |

### `36.AT_ChonTheoLayer.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 61 | `AT_Chon_Theo_Layer` |

### `37.AT_ChuyenDoiLayer.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 62 | `AT_Chuyen_Doi_Layer` |

### `38.AT_KhoiDongMcpBridge.cs` (1 lệnh — tách endpoint sang 17 file `38.AT_McpBridge_*.cs`)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 63 | `AT_Khoi_Dong_Mcp_Bridge` |

### `39.AT_GanLenhLayer.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 64 | `AT_Gan_Lenh_Layer` |

### `40.AT_ChuyenDoiTyLeNhanh.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 65 | `AT_Chuyen_Doi_Ty_Le_Nhanh` |

---

## `MyFirstProject/Civil Tool 2` (30 lệnh — 27 file có `[CommandMethod]`)

### `1.CTS_Them_MaterialList.cs` (3 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 1 | `CTS_Them_Material_List` |
| 2 | `CTS_Xem_Material_List` |
| 3 | `CTS_Xoa_Material_List` |

### `2.CTSV_Them_BangKL_CatNgang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 4 | `CTS_Them_Bang_KL_Cat_Ngang` |

### `3.CTSV_Chon_section_static.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 5 | `CTS_Chon_Section_Static` |

### `5.AT_Botri_Viewport_theo2diem.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 6 | `AT_Bo_Tri_Viewport_Theo_2_Diem` |

### `6.CTS_Phatsinhcoc_thucong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 7 | `CTS_Phat_Sinh_Coc_Thu_Cong` |

### `7.CTP_Polyline_To_Profile.cs` (2 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 8 | `CTP_Polyline_To_Profile` |
| 9 | `CTP_Adjust_Profile_By_Polyline` |

### `8.CTP_Profile_To_Polyline.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 10 | `CTP_Profile_To_Polyline` |

### `8.CTSV_thaydoi_MSS.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 11 | `CTS_Thay_Doi_MSS` |

### `9.CTSV_SapXep_LayoutSectionview.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 12 | `CTS_Sap_Xep_Layout` |

### `10.CTP_Bosung_Coc_trenTracdoc.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 13 | `CTP_Bo_Sung_Coc_Tren_Trac_Doc` |

### `11.CTSV_TongChieuDai_CatNgang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 14 | `CTS_Tong_Chieu_Dai_Cat_Ngang` |

### `12.CTSV_Bosung_CatNgang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 15 | `CTS_Bo_Sung_Cat_Ngang` |

### `13.AT_ExportKmlCustom.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 16 | `AT_Export_Kml_Custom` |

### `14.CTC_ChonDoan_Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 17 | `CTC_Chon_Doan_Corridor` |

### `15.CTC_PhanChia_Corridor_TheoProfile.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 18 | `CTC_Phan_Chia_Corridor_Theo_Profile` |

### `16.CTC_ThemSection_TatCaRegion.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 19 | `CTC_Them_Section_Tat_Ca_Region` |

### `17.CTC_NhanBan_Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 20 | `CTC_Nhan_Ban_Corridor` |

### `19.CTC_Xuat_Solid_Tu_Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 21 | `CTC_Xuat_Solid_Tu_Corridor` |

### `20.CTC_Xoa_Region_BiTat.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 22 | `CTC_Xoa_Region_Bi_Tat` |

### `21.CT_Tao_3d_Solid_Tu_Feature_Line.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 23 | `CT_Tao_3d_Solid_Tu_Feature_Line` |

### `23.CTC_Trich_Xuat_Ranh_Gioi_Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 24 | `CTC_Trich_Xuat_Ranh_Gioi_Corridor` |

### `24.CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 25 | `CTT_Xuat_Solid_KCAD_Tu_Mat_Phang` |

### `25.CTC_Quan_Ly_Subassembly_DotNet.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 26 | `CTC_Quan_Ly_Subassembly_DotNet` |

### `26.CTC_Ngat_Lien_Ket_Solid_Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 27 | `CTC_Ngat_Lien_Ket_Solid_Corridor` |

### `CTA_GanNhan_DauCuoiTyten.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 28 | `CTA_Gan_Nhan_Dau_Cuoi_Tuyen` |

### `CTPA_BangThongKeParcel.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 29 | `CT_Bang_Thong_Ke_Parcel` |

### `CTPA_DoiTen_Parcel.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 30 | `CT_Doi_Ten_Parcel` |

---

## `MyFirstProject/Civil Tool` (103 lệnh — 54 file có `[CommandMethod]`)

### `01.Corridor.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 1 | `CTC_Add_All_Section` |

### `04.PipeAndStructures.cs` (4 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 2 | `CT_Thay_Doi_Duong_Kinh_Cong` |
| 3 | `CT_Thay_Doi_Do_Doc_Cong` |
| 4 | `CT_Bang_Cao_Do_Tu_Nhien_Ho_Thu` |
| 5 | `CT_Xoay_Ho_Thu_Theo_2_Diem` |

### `05.Point.cs` (5 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 6 | `CT_Tao_Cogo_Point_Cao_Do_Tu_Surface` |
| 7 | `CT_Tao_Cogo_Point_Tu_Elevation_Spot` |
| 8 | `CT_Update_All_Point_Group` |
| 9 | `CT_Tao_Cogo_Point_Tu_Text` |
| 10 | `CT_An_Cogo_Point` |

### `06.ProfileAndProfileView.cs` (5 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 11 | `CTP_Ve_Trac_Doc_Tu_Nhien` |
| 12 | `CTP_Ve_Trac_Doc_Tu_Nhien_Tat_Ca_Tuyen` |
| 13 | `CTP_Fix_Duong_Tu_Nhien_Theo_Coc` |
| 14 | `CTP_Gan_Nhan_Nut_Giao_Len_Trac_Doc` |
| 15 | `CTP_Tao_Cogo_Point_Tu_PVI` |

### `07.Sampleline*.cs` (23 lệnh — tách thành 5 file `07.Sampleline*.cs` & `SampleLineOffsetPolylineForm.cs`)
| STT | File khai báo | Lệnh CommandMethod |
|-----|---------------|--------------------|
| 16 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc` |
| 17 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc_3` |
| 18 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc_2` |
| 19 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc_Tu_Cogo_Point` |
| 20 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc_Theo_Thu_Tu` |
| 21 | `07.Sampleline.cs` | `CTS_Doi_Ten_Coc_H` |
| 22 | `07.Sampleline.Tables.cs` | `CTS_Tao_Bang_Toa_Do_Coc` |
| 23 | `07.Sampleline.Tables.cs` | `CTS_Tao_Bang_Toa_Do_Coc_2` |
| 24 | `07.Sampleline.Tables.cs` | `CTS_Tao_Bang_Toa_Do_Coc_3` |
| 25 | `07.Sampleline.Tables.cs` | `CTS_Cap_Nhat_2_Bang_Toa_Do_Coc` |
| 26 | `07.Sampleline.Generate.cs` | `CTS_Chen_Coc_Tren_Trac_Doc` |
| 27 | `07.Sampleline.Generate.cs` | `CTS_Chen_Coc_Tren_Trac_Ngang` |
| 28 | `07.Sampleline.Generate.cs` | `CTS_Phat_Sinh_Coc` |
| 29 | `07.Sampleline.Generate.cs` | `CTS_Phat_Sinh_Coc_Theo_Khoang_Delta` |
| 30 | `07.Sampleline.Generate.cs` | `CTS_Phat_Sinh_Coc_Tu_Cogo_Point` |
| 31 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Dich_Coc_Tinh_Tien` |
| 32 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Copy_Nhom_Coc` |
| 33 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Dong_Bo_2_Nhom_Coc` |
| 34 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Dong_Bo_2_Nhom_Coc_Theo_Doan` |
| 35 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Dich_Coc_Tinh_Tien_40` |
| 36 | `07.Sampleline.ShiftAndSync.cs` | `CTS_Dich_Coc_Tinh_Tien_20` |
| 37 | `07.Sampleline.WidthAndOffset.cs` | `CTS_Copy_Be_Rong_Sample_Line` |
| 38 | `07.Sampleline.WidthAndOffset.cs` | `CTS_Offset_Be_Rong_Sample_Line` |

### `08.CTSV_FitKhungIn.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 39 | `CTS_Fit_Khung_In` |

### `08.Sectionview.cs` (13 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 40 | `CTS_Chuyen_Doi_TNTK_TNTN` |
| 41 | `CTS_Danh_Cap` |
| 42 | `CTS_Danh_Cap_Xoa_Bo` |
| 43 | `CTS_Danh_Cap_Ve_Them` |
| 44 | `CTS_Danh_Cap_Ve_Them_2` |
| 45 | `CTS_Danh_Cap_Ve_Them_1` |
| 46 | `CTS_Danh_Cap_Cap_Nhat` |
| 47 | `CTS_Them_Vat_Lieu_Tren_Cat_Ngang` |
| 48 | `CTS_Thay_Doi_MSS_Min_Max` |
| 49 | `CTS_Thay_Doi_Gioi_Han_Trai_Phai` |
| 50 | `CTS_Thay_Doi_Khung_In` |
| 51 | `CTS_Khoa_Cat_Ngang_Add_Point` |
| 52 | `CTS_An_Duong_Dia_Chat` |

### `09.CTSV_HieuChinh.cs` (2 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 53 | `CTS_Hieu_Chinh_Section` |
| 54 | `CTS_Hieu_Chinh_Section_Dynamic` |

### `09.Surfaces.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 55 | `CTT_Tao_Spot_Elevation_Tai_Tim` |

### `10.Property Sets.cs` (3 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 56 | `AT_Solid_Set_Property_Set` |
| 57 | `AT_Solid_Show_Info` |
| 58 | `AT_Solid_Update_Property_Set` |

### `11.OffsetAlignment.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 59 | `CTA_Offset_Alignment` |

### `12.CTC_DieuChinh_PhanDoan.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 60 | `CTC_Dieu_Chinh_Phan_Doan` |

### `14.CTA_BangThongKeCacTuyenDuong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 61 | `CTA_Bang_Thong_Ke_Cac_Tuyen_Duong` |

### `15.CTPi_DieuChinh_BeMat_ThamChieu.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 62 | `CT_Dieu_Chinh_Be_Mat_Tham_Chieu` |

### `16.CTSV_KhoiLuongCatNgang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 63 | `CTS_Khoi_Luong_Cat_Ngang` |

### `17.CTPo_DoiTen_CogoPoint_fromAlignment.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 64 | `CT_Doi_Ten_Cogo_Point_Tu_Alignment` |

### `17.CTSV_XuatKhoiLuongRaExcel.cs` (1 lệnh — tách helper sang `.MaterialSection.cs`, `.TextCollection.cs`, `.TextParsing.cs`, `.ExcelExport.cs`, `.ExcelPivot.cs`, `.Models.cs`)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 65 | `CTS_Xuat_Khoi_Luong_Ra_Excel` |

### `19.AT_PolylineFromSection.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 66 | `CTS_Polyline_Tu_Section` |

### `20.CT_ThongTinDoiTuong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 67 | `CT_Thong_Tin_Doi_Tuong` |

### `21.CTSU_CaoDoMatPhang_TaiCogopoint.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 68 | `CTT_Cao_Do_Mat_Phang_Tai_Cogo_Point` |

### `22.CTP_ThayDoi_profile_Band.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 69 | `CTP_Thay_Doi_Profile_Band` |

### `23.CTSV_VeTracNgangThietKe.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 70 | `CTS_Ve_Trac_Ngang_Thiet_Ke` |

### `24.CTS_ThayDoi_BeRong_Sampleline.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 71 | `CTS_Thay_Doi_Be_Rong_Sample_Line` |

### `24.CTSV_TaoCorridorSurface.cs` (2 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 72 | `CTC_Tao_Corridor_Surface` |
| 73 | `CTC_Tao_Corridor_Surface_Don` |

### `25.CTPI_ThayDoi_CaoDo_DayCong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 74 | `CT_Thay_Doi_Cao_Do_Day_Cong` |

### `26.CTC_TaoCorridor_ChoTuyenDuong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 75 | `CTC_Tao_Corridor_Cho_Tuyen_Duong` |

### `28.CTC_TaoCooridor_DuongDoThi_RePhai.cs` (1 lệnh — tách helper sang `.Validation.cs`, `.CorridorBuild.cs`, `.Targets.cs`, `.Models.cs` & `CorridorRePhai_InputForm*.cs`)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 76 | `CTC_Tao_Corridor_Duong_Do_Thi_Re_Phai` |

### `29.CT_TaoCogoPoint_FromExcel.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 77 | `CT_Tao_Cogo_Point_Tu_Excel` |

### `30.CTPO_DoiTen_Cogopoint.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 78 | `CT_Doi_Ten_Cogo_Point` |

### `31.CTS_HieuChinh_KhoangCachCoc.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 79 | `CTS_Hieu_Chinh_Khoang_Cach_Coc` |

### `32.CTA_DieuChinh_BanKinh_ConnectedAlignemnt.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 80 | `CTA_Dieu_Chinh_Ban_Kinh_Connected_Alignment` |

### `33.CTA_BoTriCongNam.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 81 | `CTA_Bo_Tri_Cong_Nam` |

### `33.CTA_KiemTraTimTuyen.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 82 | `CTA_Kiem_Tra_Tim_Tuyen` |

### `34.CTA_DeXuatCatNgang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 83 | `CTA_De_Xuat_Cat_Ngang` |

### `35.CTP_KiemTraProfile.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 84 | `CTP_Kiem_Tra_Profile` |

### `36.CTP_DieuChinhDuongDo.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 85 | `CTP_Dieu_Chinh_Duong_Do` |

### `37.CTP_BoTri_CongDung.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 86 | `CTP_Bo_Tri_Cong_Dung` |

### `38.CTSV_HieuChinhTextChong.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 87 | `CTS_Hieu_Chinh_Text_Chong` |

### `39.CTSU_TaoMatPhang_EG_TK.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 88 | `CTT_Tao_Mat_Phang_EG_TK` |

### `40.CTSU_DieuChinh_EG_TK.cs` (4 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 89 | `CTT_Dieu_Chinh_EG_TK` |
| 90 | `CTT_Dieu_Chinh_EG_TK_Apply` |
| 91 | `CTT_Dieu_Chinh_EG_TK_Status` |
| 92 | `CTT_Dieu_Chinh_EG_TK_Cancel` |

### `41.CTS_DieuChinh_Orthogonal.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 93 | `CTS_Dieu_Chinh_Orthogonal` |

### `42.CTS_XuatToaDocCoc.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 94 | `CTS_Xuat_Toa_Do_Coc` |

### `43.CTPO_ThemMoTa_CogoPoint.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 95 | `CT_Them_Mo_Ta_Cogo_Point` |

### `44.CTS_BoSung_Coc_DataShortcut.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 96 | `CTS_Bo_Sung_Coc_Data_Shortcut` |

### `45.CTS_BoSung_Coc_DataShortcut_Ref.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 97 | `CTS_Bo_Sung_Coc_Data_Shortcut_Ref` |

### `46.CTS_PhatSinhCoc_TheoBang.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 98 | `CTS_Phat_Sinh_Coc_Theo_Bang` |

### `47.CTPO_TaoCogoPoint_TongHop.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 99 | `CT_Tao_Cogo_Point_Tong_Hop` |

### `47.CTS_DoiTenCoc_QuyTac.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 100 | `CTS_Doi_Ten_Coc_Quy_Tac` |

### `49.CTP_Dich_Chuyen_Label_Chan_Trong_Band.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 101 | `CTP_Dich_Chuyen_Label_Chan` |

### `TestSubassemblyTargetConfigForm.cs` (2 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 102 | `CTC_Cau_Hinh_Target_Corridor` |
| 103 | `CTC_Thong_Tin_Target_Corridor` |

---

## `MyFirstProject/Commands` (15 lệnh — 15 file có `[CommandMethod]`)

| STT | File khai báo | Lệnh CommandMethod |
|-----|---------------|--------------------|
| 1 | `Commands/AT/Gop3DSolid/AT_Gop_3D_Solid.Command.cs` | `AT_Gop_3D_Solid` |
| 2 | `Commands/AT/KiemTraPropertySet/AT_Kiem_Tra_Property_Set_Giong_Nhau.Command.cs` | `AT_Kiem_Tra_Property_Set_Giong_Nhau` |
| 3 | `Commands/AT/XuatSolidBodyRaIfc/AT_Xuat_Solid_Body_Ra_Ifc.Command.cs` | `AT_Xuat_Solid_Body_Ra_Ifc` |
| 4 | Đã gỡ khỏi plugin | Cấu hình trợ lý AI (không còn đăng ký) |
| 5 | `Commands/CTA/KiemTraTamNhin/CTA_Kiem_Tra_Tam_Nhin.Command.cs` | `CTA_Kiem_Tra_Tam_Nhin` |
| 6 | `Commands/CTA/ZoomVeProfileView/CTA_Zoom_Ve_ProfileView.Command.cs` | `CTA_Zoom_Ve_ProfileView` |
| 7 | `Commands/CTC/BatTatCorridorRegionPolyline/CTC_Bat_Tat_Corridor_Region_Polyline.Command.cs` | `CTC_Bat_Tat_Corridor_Region_Polyline` |
| 8 | `Commands/CTC/TaoCorridorTheoCauKien/CTC_Tao_Corridor_Theo_Cau_Kien.Command.cs` | `CTC_Tao_Corridor_Theo_Cau_Kien` |
| 9 | `Commands/CTC/ThuVienSubassembly/CTC_Thu_Vien_Subassembly.Command.cs` | `CTC_Thu_Vien_Subassembly` |
| 10 | `Commands/CTP/ZoomVeAlignment/CTP_Zoom_Ve_Alignment.Command.cs` | `CTP_Zoom_Ve_Alignment` |
| 11 | `Commands/CTS/DichChuyenCoc/CTS_Dich_Chuyen_Coc.Command.cs` | `CTS_Dich_Chuyen_Coc` |
| 12 | `Commands/CTS/DieuChinhDuongTuNhien/CTS_Dieu_Chinh_Duong_Tu_Nhien.Command.cs` *(di dời từ `13.CTSV_DieuChinh_DuongTuNhien.cs`)* | `CTS_Dieu_Chinh_Duong_Tu_Nhien` |
| 13 | `Commands/CTS/GopNhomCoc/CTS_Gop_Nhom_Coc.Command.cs` | `CTS_Gop_Nhom_Coc` |
| 14 | `Commands/CTT/TaoKhoiDaoDap/CTT_Tao_Khoi_Dao_Dap_3D_Solid.Command.cs` | `CTT_Tao_Khoi_Dao_Dap_3D_Solid` |
| 15 | `Commands/CTT/TaoMatPhangTuFeatureline/CTT_Tao_Mat_Phang_Tu_Feature_Line.Command.cs` | `CTT_Tao_Mat_Phang_Tu_Feature_Line` |

---

## `MyFirstProject/Menu form` (8 lệnh — 1 file có `[CommandMethod]`)

### `ToolPaletteLoader.cs` (8 lệnh)
| STT | Lệnh CommandMethod | Ghi chú |
|-----|--------------------|---------|
| 1 | `AT_Show_Palette` | Lệnh chính |
| 2 | `SHOW_PALETTE` | Alias kế thừa |
| 3 | `AT_Hide_Palette` | Lệnh chính |
| 4 | `HIDE_PALETTE` | Alias kế thừa |
| 5 | `AT_Reload_Palette` | Lệnh chính |
| 6 | `RELOAD_PALETTE` | Alias kế thừa |
| 7 | `AT_Palette_Config` | Lệnh chính |
| 8 | `PALETTE_CONFIG` | Alias kế thừa |

---

## `CAD_Reloader` (9 lệnh — 1 file)

### `CAD_Reloader/NetReloadCommands.cs` (9 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 1 | `NETRELOAD` |
| 2 | `RELOAD` |
| 3 | `CADRELOAD` |
| 4 | `NETRELOADFILE` |
| 5 | `RELOADFILE` |
| 6 | `CADRELOADFILE` |
| 7 | `NETRELOADUI` |
| 8 | `RELOADUI` |
| 9 | `CADRELOADUI` |

---

## `NetReload` (1 lệnh — 1 file)

### `NetReload/Commands.cs` (1 lệnh)
| STT | Lệnh CommandMethod |
|-----|--------------------|
| 1 | `NRL` |
