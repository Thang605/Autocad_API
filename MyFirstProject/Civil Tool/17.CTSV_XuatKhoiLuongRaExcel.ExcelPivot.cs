using System;
using System.Collections.Generic;
using System.Linq;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        private static PivotTableData CreatePivotTableData(List<MaterialVolumeInfo> materialInfoList, string alignmentName = "", string sampleLineGroupName = "", int sampleLineGroupCount = 0, List<string>? qtoOrder = null, bool useDefaultSorting = false)
        {
            var pivotData = new PivotTableData();

            var allMaterialTypes = materialInfoList
                .Select(x => x.MaterialName)
                .Distinct()
                .ToList();

            // Build sourceType map: material name -> SourceType (1 = Dạng 1, 2 = Dạng 2)
            var sourceTypeMap = new Dictionary<string, int>();
            foreach (var item in materialInfoList)
            {
                if (!sourceTypeMap.ContainsKey(item.MaterialName) || item.SourceType < sourceTypeMap[item.MaterialName])
                {
                    sourceTypeMap[item.MaterialName] = item.SourceType;
                }
            }

            // Sử dụng qtoOrder được truyền vào (của riêng sheet này), nếu null thì fallback về static (để an toàn)
            var orderToUse = qtoOrder ?? _currentQTOMaterialOrder;

            var (orderedMaterials, decimalPlaces, additionalValues) = GetUserOrderedMaterialsAndDecimalPlaces(allMaterialTypes, alignmentName, sampleLineGroupName, sampleLineGroupCount, orderToUse, useDefaultSorting, sourceTypeMap);
            pivotData.MaterialTypes = orderedMaterials;
            pivotData.DecimalPlaces = decimalPlaces;
            pivotData.MaterialAdditionalValues = additionalValues;

            var groupedByStation = materialInfoList
                .GroupBy(x => x.StationValue)
                .OrderBy(g => g.Key);

            foreach (var group in groupedByStation)
            {
                var firstItem = group.First();
                var stakeInfo = new StakeInfo
                {
                    Station = firstItem.Station,
                    StakeName = firstItem.StakeName,
                    StationValue = firstItem.StationValue,
                    MaterialAreas = new Dictionary<string, double>()
                };

                foreach (var item in group)
                {
                    if (stakeInfo.MaterialAreas.ContainsKey(item.MaterialName))
                    {
                        stakeInfo.MaterialAreas[item.MaterialName] += item.Area;
                    }
                    else
                    {
                        stakeInfo.MaterialAreas[item.MaterialName] = item.Area;
                    }
                }

                pivotData.StakeInfos.Add(stakeInfo);
            }

            for (int i = 0; i < pivotData.StakeInfos.Count; i++)
            {
                if (i == 0)
                {
                    pivotData.StakeInfos[i].SpacingPrev = 0.0;
                }
                else
                {
                    pivotData.StakeInfos[i].SpacingPrev = Math.Abs(pivotData.StakeInfos[i].StationValue - pivotData.StakeInfos[i - 1].StationValue);
                }
            }

            return pivotData;
        }

        private static (List<string> materials, int decimalPlaces, Dictionary<string, double> additionalValues) GetUserOrderedMaterialsAndDecimalPlaces(List<string> materialTypes, string alignmentName = "", string sampleLineGroupName = "", int sampleLineGroupCount = 0, List<string>? qtoOrder = null, bool useDefaultSorting = false, Dictionary<string, int>? sourceTypeMap = null)
        {
            try
            {
                var defaultOrderedMaterials = SortMaterialsByPriority(materialTypes, qtoOrder, sourceTypeMap);

                // Nếu người dùng chọn dùng default sorting, bỏ qua form
                if (useDefaultSorting)
                {
                    A.Ed.WriteMessage("\n  - Sử dụng tùy chọn Mặc định: Bỏ qua sắp xếp thủ công.");
                    var defaultAdditionalValues = new Dictionary<string, double>();
                    foreach (var material in defaultOrderedMaterials)
                    {
                        defaultAdditionalValues[material] = 0.0;
                    }
                    return (defaultOrderedMaterials, 2, defaultAdditionalValues);
                }

                A.Ed.WriteMessage($"\n  - Tìm thấy {materialTypes.Count} loại vật liệu. Hiển thị form sắp xếp...");

                // Tạo form với thông tin alignment, SampleLineGroup và số lượng SLG
                MaterialOrderForm orderForm;
                if (!string.IsNullOrEmpty(alignmentName) || !string.IsNullOrEmpty(sampleLineGroupName))
                {
                    orderForm = new MaterialOrderForm(defaultOrderedMaterials, alignmentName, sampleLineGroupName, sampleLineGroupCount);
                }
                else
                {
                    orderForm = new MaterialOrderForm(defaultOrderedMaterials);
                }

                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(orderForm);

                if (orderForm.DialogResult_OK && orderForm.OrderedMaterialTypes.Count > 0)
                {
                    A.Ed.WriteMessage($"\n  - Người dùng đã sắp xếp thứ tự: {string.Join(", ", orderForm.OrderedMaterialTypes)}");
                    A.Ed.WriteMessage($"\n  - Số chữ số thập phân: {orderForm.DecimalPlaces}");

                    return (orderForm.OrderedMaterialTypes, orderForm.DecimalPlaces, orderForm.MaterialAdditionalValues);
                }
                else
                {
                    A.Ed.WriteMessage("\n  - Sử dụng thứ tự mặc định.");
                    var defaultAdditionalValues = new Dictionary<string, double>();
                    foreach (var material in defaultOrderedMaterials)
                    {
                        defaultAdditionalValues[material] = 0.0;
                    }
                    return (defaultOrderedMaterials, 2, defaultAdditionalValues);
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n⚠️  Lỗi hiển thị form sắp xếp: {ex.Message}");
                var defaultOrderedMaterials = SortMaterialsByPriority(materialTypes, _currentQTOMaterialOrder, sourceTypeMap);
                var defaultAdditionalValues = new Dictionary<string, double>();
                foreach (var material in defaultOrderedMaterials)
                {
                    defaultAdditionalValues[material] = 0.0;
                }
                return (defaultOrderedMaterials, 2, defaultAdditionalValues);
            }
        }

        /// <summary>
        /// Sắp xếp materials: Dạng 1 trước, Dạng 2 sau, giữ nguyên thứ tự từ trên xuống dưới (Y position)
        /// </summary>
        private static List<string> SortMaterialsByPriority(List<string> materialTypes, List<string>? materialOrderFromQTO = null, Dictionary<string, int>? sourceTypeMap = null)
        {
            // Sắp xếp theo: SourceType (Dạng 1 trước, Dạng 2 sau) → giữ nguyên thứ tự gốc (visual Y position)
            // materialTypes đã có thứ tự đúng từ trên xuống dưới khi thu thập từ SectionView
            return materialTypes
                .OrderBy(material =>
                {
                    // Dạng 1 (QTO Table) trước, Dạng 2 (Text vàng) sau
                    if (sourceTypeMap != null && sourceTypeMap.ContainsKey(material))
                        return sourceTypeMap[material];
                    return 1; // Mặc định là Dạng 1
                })
                .ThenBy(material => materialTypes.IndexOf(material)) // Giữ thứ tự gốc từ trên xuống dưới
                .ToList();
        }
    }
}
