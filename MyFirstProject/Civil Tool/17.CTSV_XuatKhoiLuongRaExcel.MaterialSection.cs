using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        private static List<MaterialVolumeInfo> CollectMaterialVolumeInformation(SampleLineGroup sampleLineGroup, Transaction tr)
        {
            List<MaterialVolumeInfo> materialInfoList = new();

            try
            {
                // ===== Lấy thứ tự materials từ QTOMaterialList =====
                _currentQTOMaterialOrder = GetMaterialOrderFromQTO(sampleLineGroup);
                if (_currentQTOMaterialOrder.Count > 0)
                {
                    A.Ed.WriteMessage($"\n  📋 Thứ tự vật liệu từ Material List: {string.Join(", ", _currentQTOMaterialOrder)}");
                }
                // ===================================


                // Lấy tất cả sample lines trong group
                ObjectIdCollection sampleLineIds = sampleLineGroup.GetSampleLineIds();
                A.Ed.WriteMessage($"\n  - Tìm thấy {sampleLineIds.Count} sample lines trong group.");

                // Duyệt qua từng SampleLine
                foreach (ObjectId sampleLineId in sampleLineIds)
                {
                    try
                    {
                        SampleLine? sampleLine = tr.GetObject(sampleLineId, OpenMode.ForRead) as SampleLine;
                        if (sampleLine == null) continue;

                        double station = sampleLine.Station;
                        string stakeName = sampleLine.Name ?? FormatStation(station);

                        A.Ed.WriteMessage($"\n  📍 Xử lý cọc: {stakeName} (Station: {FormatStation(station)})");

                        // Lấy tất cả Section IDs từ SampleLine
                        ObjectIdCollection sectionIds = sampleLine.GetSectionIds();
                        A.Ed.WriteMessage($"\n     - Tìm thấy {sectionIds.Count} sections");

                        // Dictionary để lưu MaterialSection duy nhất cho mỗi material name
                        Dictionary<string, (double Area, string SourceName)> uniqueMaterials = new();

                        // Duyệt qua từng Section để tìm MaterialSection
                        foreach (ObjectId sectionId in sectionIds)
                        {
                            try
                            {
                                Autodesk.AutoCAD.DatabaseServices.DBObject dbObj = tr.GetObject(sectionId, OpenMode.ForRead);

                                // Kiểm tra nếu là MaterialSection
                                if (dbObj is MaterialSection materialSection)
                                {
                                    string sourceName = materialSection.SourceName ?? "Không có tên";
                                    string materialName = ExtractMaterialNameFromSource(sourceName);
                                    double area = GetMaterialSectionArea(materialSection, useShoelace: true);

                                    // Chỉ thêm hoặc cập nhật nếu chưa có hoặc diện tích lớn hơn
                                    if (!uniqueMaterials.ContainsKey(materialName))
                                    {
                                        uniqueMaterials[materialName] = (area, sourceName);
                                        A.Ed.WriteMessage($"\n     ✓ {materialName}: {area:F3} m²");
                                    }
                                    else if (area > uniqueMaterials[materialName].Area)
                                    {
                                        A.Ed.WriteMessage($"\n     ⚠️  Cập nhật {materialName}: {uniqueMaterials[materialName].Area:F3} → {area:F3} m²");
                                        uniqueMaterials[materialName] = (area, sourceName);
                                    }
                                    else
                                    {
                                        A.Ed.WriteMessage($"\n     ℹ️  Bỏ qua duplicate {materialName}: {area:F3} m² (đã có {uniqueMaterials[materialName].Area:F3} m²)");
                                    }
                                }
                            }
                            catch (System.Exception ex)
                            {
                                A.Ed.WriteMessage($"\n     ⚠️  Lỗi xử lý section: {ex.Message}");
                                continue;
                            }
                        }

                        // Thêm tất cả material duy nhất vào list
                        foreach (var kvp in uniqueMaterials)
                        {
                            MaterialVolumeInfo info = new()
                            {
                                StakeName = stakeName,
                                Station = FormatStation(station),
                                StationValue = station,
                                MaterialName = kvp.Key,
                                Area = kvp.Value.Area,
                                SourceName = kvp.Value.SourceName
                            };
                            materialInfoList.Add(info);
                        }

                        A.Ed.WriteMessage($"\n     → Tổng: {uniqueMaterials.Count} loại vật liệu duy nhất");
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n  ❌ Lỗi xử lý sample line: {ex.Message}");
                        continue;
                    }
                }

                // Sắp xếp theo lý trình
                materialInfoList = materialInfoList.OrderBy(x => x.StationValue).ToList();

                A.Ed.WriteMessage($"\n\n  ✅ Tổng cộng: {materialInfoList.Count} mục khối lượng vật liệu đã được thu thập.");

                // Hiển thị thống kê
                var materialStats = materialInfoList
                    .GroupBy(x => x.MaterialName)
                    .Select(g => new { Material = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count);

                A.Ed.WriteMessage("\n  📊 Thống kê vật liệu:");
                foreach (var stat in materialStats)
                {
                    A.Ed.WriteMessage($"\n     - {stat.Material}: {stat.Count} cọc");
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi thu thập thông tin material: {ex.Message}");
            }

            return materialInfoList;
        }

        private static string ExtractMaterialNameFromSource(string sourceName)
        {
            try
            {
                if (string.IsNullOrEmpty(sourceName))
                    return "Không xác định";

                int dashIndex = sourceName.LastIndexOf('-');
                if (dashIndex >= 0 && dashIndex < sourceName.Length - 1)
                {
                    string materialName = sourceName.Substring(dashIndex + 1).Trim();
                    return string.IsNullOrEmpty(materialName) ? "Không xác định" : materialName;
                }

                return sourceName.Trim();
            }
            catch
            {
                return "Không xác định";
            }
        }

        /// <summary>
        /// Lấy diện tích từ MaterialSection bằng Double Explode → Block → Hatch → Hatch.Area
        /// Nếu thất bại và useShoelace=true thì dùng công thức Shoelace với SectionPoints
        /// </summary>
        private static double GetMaterialSectionArea(MaterialSection materialSection, bool useShoelace)
        {
            try
            {
                // Double Explode: MaterialSection → Block → Hatch
                DBObjectCollection firstExplode = new DBObjectCollection();
                materialSection.Explode(firstExplode);

                foreach (Autodesk.AutoCAD.DatabaseServices.DBObject obj1 in firstExplode)
                {
                    try
                    {
                        // Nếu là BlockReference, explode tiếp để lấy Hatch
                        if (obj1 is BlockReference blockRef)
                        {
                            DBObjectCollection secondExplode = new DBObjectCollection();
                            blockRef.Explode(secondExplode);

                            foreach (Autodesk.AutoCAD.DatabaseServices.DBObject obj2 in secondExplode)
                            {
                                try
                                {
                                    if (obj2 is Hatch hatch)
                                    {
                                        double hatchArea = hatch.Area;
                                        if (hatchArea > 0.001)
                                        {
                                            // Dispose tất cả objects
                                            foreach (var remaining in secondExplode)
                                                ((Autodesk.AutoCAD.DatabaseServices.DBObject)remaining).Dispose();
                                            foreach (var remaining in firstExplode)
                                                ((Autodesk.AutoCAD.DatabaseServices.DBObject)remaining).Dispose();

                                            return hatchArea;
                                        }
                                    }
                                }
                                catch { }
                            }

                            // Dispose secondExplode nếu không tìm thấy Hatch
                            foreach (var obj in secondExplode)
                                ((Autodesk.AutoCAD.DatabaseServices.DBObject)obj).Dispose();
                        }
                        // Nếu trực tiếp là Hatch
                        else if (obj1 is Hatch hatchDirect)
                        {
                            double hatchArea = hatchDirect.Area;
                            if (hatchArea > 0.001)
                            {
                                foreach (var remaining in firstExplode)
                                    ((Autodesk.AutoCAD.DatabaseServices.DBObject)remaining).Dispose();
                                return hatchArea;
                            }
                        }
                    }
                    catch { }
                }

                // Dispose firstExplode nếu không tìm thấy
                foreach (var obj in firstExplode)
                    ((Autodesk.AutoCAD.DatabaseServices.DBObject)obj).Dispose();

                if (useShoelace)
                {
                    return CalculateShoelaceArea(materialSection);
                }

                return 0.0;
            }
            catch
            {
                return 0.0;
            }

        }

        private static double CalculateShoelaceArea(MaterialSection materialSection)
        {
            try
            {
                // Thử lấy SectionPoints
                // Note: Cần kiểm tra kỹ xem SectionPoints có phải là Offset/Elevation không.
                // Đối với SectionView, các exploded entities có tọa độ bản vẽ.
                // Đối với SectionPoints của MaterialSection, thường là Offset/Elevation.

                var points = materialSection.SectionPoints;
                if (points == null || points.Count < 3) return 0.0;

                double area = 0.0;
                int n = points.Count;

                for (int i = 0; i < n; i++)
                {
                    var p1 = points[i].Location;
                    var p2 = points[(i + 1) % n].Location;

                    // Giả sử Location.X là Offset và Location.Y là Elevation
                    area += (p1.X * p2.Y) - (p2.X * p1.Y);
                }

                return Math.Abs(area) / 2.0;
            }
            catch
            {
                return 0.0;
            }
        }

        /// <summary>
        /// Lấy thứ tự materials từ QTOMaterialList của SampleLineGroup
        /// </summary>
        private static List<string> GetMaterialOrderFromQTO(SampleLineGroup sampleLineGroup)
        {
            List<string> materialOrder = new();

            try
            {
                var materialLists = sampleLineGroup.MaterialLists;
                if (materialLists == null || materialLists.Count == 0)
                    return materialOrder;

                // Lấy Material List đầu tiên (thường là list chính)
                foreach (Autodesk.Civil.DatabaseServices.QTOMaterialList qtoList in materialLists)
                {
                    try
                    {
                        // Duyệt qua từng material trong list theo thứ tự
                        for (int i = 0; i < qtoList.Count; i++)
                        {
                            var material = qtoList[i];
                            if (material != null && !string.IsNullOrEmpty(material.Name))
                            {
                                materialOrder.Add(material.Name);
                            }
                        }

                        // Chỉ lấy từ list đầu tiên
                        if (materialOrder.Count > 0)
                            break;
                    }
                    catch { }
                }
            }
            catch { }

            return materialOrder;
        }
    }
}
