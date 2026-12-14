// (C) Copyright 2024 by  
//
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject.Civil_Tool;

// This line is not mandatory, but improves loading performances
[assembly: CommandClass(typeof(Civil3DCsharp.CTSV_XuatKhoiLuongRaExcel_Commands))]

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        private static string? _lastExportDirectory;
        private static List<string> _currentQTOMaterialOrder = new();

        [CommandMethod("CTS_Xuat_Khoi_Luong_Ra_Excel")]
        public static void CTSVXuatKhoiLuongRaExcel()
        {
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                A.Ed.WriteMessage("\n📊 Lệnh xuất bảng khối lượng vật liệu ra Excel...");

                // Step 1: Lấy tất cả Alignments có SampleLineGroup
                A.Ed.WriteMessage("\n\n🎯 BƯỚC 1: Tìm tất cả Alignment có SampleLineGroup");
                List<AlignmentInfo> alignmentsWithSLG = GetAllAlignmentsWithSampleLineGroups(tr);

                if (alignmentsWithSLG.Count == 0)
                {
                    A.Ed.WriteMessage("\n❌ Không tìm thấy Alignment nào có SampleLineGroup.");
                    tr.Abort();
                    return;
                }

                A.Ed.WriteMessage($"\n✓ Tìm thấy {alignmentsWithSLG.Count} alignment(s) có SampleLineGroup");

                // Step 2: Hiển thị form để chọn alignments
                A.Ed.WriteMessage("\n\n🎯 BƯỚC 2: Chọn Alignment để xuất khối lượng");
                var selectionForm = new AlignmentSelectionForm(alignmentsWithSLG);
                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(selectionForm);

                if (!selectionForm.DialogResult_OK || selectionForm.SelectedAlignments.Count == 0)
                {
                    A.Ed.WriteMessage("\n❌ Đã hủy lệnh.");
                    tr.Abort();
                    return;
                }

                A.Ed.WriteMessage($"\n✓ Đã chọn {selectionForm.SelectedAlignments.Count} alignment(s)");
                bool useTextMethod = selectionForm.UseTextMethod;

                // Step 3: Thu thập thông tin từ tất cả các SampleLineGroups
                A.Ed.WriteMessage("\n\n🎯 BƯỚC 3: Thu thập thông tin khối lượng vật liệu");
                A.Ed.WriteMessage($"\n  📐 Phương pháp: {(useTextMethod ? "Text (QTO Table + Text vàng)" : "MaterialSection (Explode → Hatch.Area)")}");
                List<SheetData> allSheetData = new();

                foreach (var alignmentInfo in selectionForm.SelectedAlignments)
                {
                    A.Ed.WriteMessage($"\n\n📍 Xử lý Alignment: {alignmentInfo.AlignmentName}");

                    foreach (var slgInfo in alignmentInfo.SampleLineGroups)
                    {
                        A.Ed.WriteMessage($"\n  - SampleLineGroup: {slgInfo.SampleLineGroupName}");

                        SampleLineGroup? sampleLineGroup = tr.GetObject(slgInfo.SampleLineGroupId, OpenMode.ForRead) as SampleLineGroup;
                        if (sampleLineGroup == null) continue;

                        List<MaterialVolumeInfo> materialInfoList;
                        if (useTextMethod)
                        {
                            materialInfoList = CollectMaterialVolumeFromText(sampleLineGroup, tr, selectionForm.OffsetX, selectionForm.OffsetY, selectionForm.DrawRangePolyline);
                        }
                        else
                        {
                            materialInfoList = CollectMaterialVolumeInformation(sampleLineGroup, tr);
                        }

                        if (materialInfoList.Count > 0)
                        {
                            var sheetData = new SheetData
                            {
                                SheetName = GenerateSheetName(alignmentInfo.AlignmentName, slgInfo.SampleLineGroupName),
                                AlignmentName = alignmentInfo.AlignmentName,
                                SampleLineGroupName = slgInfo.SampleLineGroupName,
                                SampleLineGroupCount = alignmentInfo.SampleLineGroupCount,
                                MaterialInfoList = materialInfoList,
                                QTOMaterialOrder = new List<string>(_currentQTOMaterialOrder) // Lưu copy của order hiện tại
                            };
                            allSheetData.Add(sheetData);
                            A.Ed.WriteMessage($"\n  ✓ Thu thập được {materialInfoList.Count} mục khối lượng");
                        }
                    }
                }

                if (allSheetData.Count == 0)
                {
                    A.Ed.WriteMessage("\n❌ Không tìm thấy thông tin khối lượng vật liệu nào.");
                    tr.Abort();
                    return;
                }

                A.Ed.WriteMessage($"\n\n✓ Tổng cộng: {allSheetData.Count} sheet sẽ được tạo");

                // Step 4: Chọn vị trí lưu file Excel
                A.Ed.WriteMessage("\n\n🎯 BƯỚC 4: Chọn vị trí lưu file Excel");
                string suggestedName = $"KhoiLuong_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
                string initialDir = _lastExportDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

                using SaveFileDialog sfd = new()
                {
                    Title = "Chọn nơi lưu file Excel",
                    Filter = "Excel Files (*.xlsx)|*.xlsx",
                    FileName = suggestedName,
                    InitialDirectory = initialDir,
                    AddExtension = true,
                    DefaultExt = "xlsx",
                    OverwritePrompt = true
                };

                if (sfd.ShowDialog() != DialogResult.OK)
                {
                    A.Ed.WriteMessage("\n❌ Đã hủy lưu file.");
                    tr.Abort();
                    return;
                }

                string exportPath = sfd.FileName;
                _lastExportDirectory = Path.GetDirectoryName(exportPath);

                // Step 5: Xuất ra Excel với nhiều sheet
                A.Ed.WriteMessage("\n\n🎯 BƯỚC 5: Xuất dữ liệu ra Excel");
                ExportMultipleSheetsToExcel(allSheetData, exportPath, selectionForm.UseDefaultSorting, selectionForm.DecimalPlaces);

                A.Ed.WriteMessage($"\n\n✅ ===== HOÀN THÀNH =====");
                A.Ed.WriteMessage($"\n📁 File đã được lưu tại: {exportPath}");
                A.Ed.WriteMessage($"\n📊 Đã tạo {allSheetData.Count} sheet(s) trong file Excel");

                // Tự động mở file Excel
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exportPath,
                    UseShellExecute = true
                });

                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi AutoCAD: {e.Message}");
                A.Ed.WriteMessage($"\nError Code: {e.ErrorStatus}");
                tr.Abort();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi hệ thống: {ex.Message}");
                A.Ed.WriteMessage($"\nStack Trace: {ex.StackTrace}");
                tr.Abort();
            }
        }

        private static List<AlignmentInfo> GetAllAlignmentsWithSampleLineGroups(Transaction tr)
        {
            List<AlignmentInfo> result = new();

            try
            {
                CivilDocument cdoc = CivilDocument.GetCivilDocument(A.Db);
                foreach (ObjectId entityId in cdoc.GetAlignmentIds())
                {
                    try
                    {
                        if (entityId.IsNull || entityId.IsErased) continue;
                        if (tr.GetObject(entityId, OpenMode.ForRead) is Alignment alignment)
                        {
                            ObjectIdCollection sampleLineGroupIds = alignment.GetSampleLineGroupIds();

                            if (sampleLineGroupIds.Count > 0)
                            {
                                var alignmentInfo = new AlignmentInfo
                                {
                                    AlignmentId = entityId,
                                    AlignmentName = alignment.Name ?? "Unknown",
                                    SampleLineGroupCount = sampleLineGroupIds.Count
                                };

                                // Lấy thông tin từng SampleLineGroup
                                foreach (ObjectId slgId in sampleLineGroupIds)
                                {
                                    try
                                    {
                                        SampleLineGroup? slg = tr.GetObject(slgId, OpenMode.ForRead) as SampleLineGroup;
                                        if (slg != null)
                                        {
                                            alignmentInfo.SampleLineGroups.Add(new SampleLineGroupInfo
                                            {
                                                SampleLineGroupId = slgId,
                                                SampleLineGroupName = slg.Name ?? "Unknown",
                                                AlignmentName = alignmentInfo.AlignmentName
                                            });
                                        }
                                    }
                                    catch
                                    {
                                        continue;
                                    }
                                }

                                result.Add(alignmentInfo);
                                A.Ed.WriteMessage($"\n  - {alignmentInfo.AlignmentName}: {sampleLineGroupIds.Count} SampleLineGroup(s)");
                            }
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n⚠️  Lỗi khi tìm alignment: {ex.Message}");
            }

            return result;
        }

        private static string GenerateSheetName(string alignmentName, string sampleLineGroupName)
        {
            // Excel sheet name có giới hạn 31 ký tự
            string sheetName = $"{alignmentName}_{sampleLineGroupName}";

            // Loại bỏ các ký tự không hợp lệ
            char[] invalidChars = { '\\', '/', '*', '?', ':', '[', ']' };
            foreach (char c in invalidChars)
            {
                sheetName = sheetName.Replace(c, '_');
            }

            // Cắt ngắn nếu quá dài
            if (sheetName.Length > 31)
            {
                sheetName = sheetName.Substring(0, 31);
            }

            return sheetName;
        }

        private static string FormatStation(double station)
        {
            int km = (int)(station / 1000);
            double meters = station % 1000;
            return $"Km{km}+{meters:F3}";
        }
    }
}
