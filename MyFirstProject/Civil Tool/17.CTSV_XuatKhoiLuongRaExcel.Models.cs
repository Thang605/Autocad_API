using System.Collections.Generic;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        // Helper class for summary data
        private class SummaryRowData
        {
            public string AlignmentName { get; set; } = "";
            public string SampleLineGroupName { get; set; } = "";
            public string SheetName { get; set; } = "";
            public int TotalRowNumber { get; set; }
            public Dictionary<string, int> MaterialColumnMapping { get; set; } = new();
        }

        // Helper classes
        private class SheetData
        {
            public string SheetName { get; set; } = "";
            public string AlignmentName { get; set; } = "";
            public string SampleLineGroupName { get; set; } = "";
            public int SampleLineGroupCount { get; set; } = 0;
            public List<MaterialVolumeInfo> MaterialInfoList { get; set; } = new();
            public List<string> QTOMaterialOrder { get; set; } = new();
        }

        private class MaterialVolumeInfo
        {
            public string StakeName { get; set; } = "";
            public string Station { get; set; } = "";
            public double StationValue { get; set; }
            public string MaterialName { get; set; } = "";
            public double Area { get; set; }
            public string SourceName { get; set; } = "";
            public int SourceType { get; set; } = 1; // 1 = Dạng 1 (QTO Table), 2 = Dạng 2 (Text vàng)
        }

        private class PivotTableData
        {
            public List<string> MaterialTypes { get; set; } = new();
            public List<StakeInfo> StakeInfos { get; set; } = new();
            public int DecimalPlaces { get; set; } = 3;
            public Dictionary<string, double> MaterialAdditionalValues { get; set; } = new();
        }

        private class StakeInfo
        {
            public string Station { get; set; } = "";
            public string StakeName { get; set; } = "";
            public double StationValue { get; set; }
            public double SpacingPrev { get; set; }
            public Dictionary<string, double> MaterialAreas { get; set; } = new();
        }
    }
}
