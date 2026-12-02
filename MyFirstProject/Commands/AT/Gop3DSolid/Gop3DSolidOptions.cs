using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    public enum SolidSourceScope
    {
        /// <summary>Quét toàn bộ 3D Solid (và Body) trong ModelSpace.</summary>
        AllInModelSpace = 0,
        /// <summary>Chỉ gộp các đối tượng người dùng đã chọn trên bản vẽ.</summary>
        SelectedEntities = 1,
        /// <summary>Lọc theo 1 Layer nguồn cụ thể trong ModelSpace.</summary>
        BySelectedLayer = 2
    }

    public enum SolidMergeGroupingMode
    {
        /// <summary>Gộp tất cả thành 1 khối 3D Solid duy nhất (kể cả khối rời nhau).</summary>
        AllIntoOne = 0,
        /// <summary>Gộp thành 1 khối 3D Solid cho mỗi Layer (ví dụ 1 khối Đào, 1 khối Đắp).</summary>
        ByLayer = 1,
        /// <summary>Chỉ ghép các khối chạm / chồng lên nhau thành từng khối liền mạch.</summary>
        AdjacentOnly = 2
    }

    public enum TargetLayerMode
    {
        /// <summary>Giữ theo Layer của khối có thể tích lớn nhất trong nhóm.</summary>
        KeepPrimaryLayer = 0,
        /// <summary>Gán toàn bộ khối kết quả sang 1 Layer đích chỉ định.</summary>
        CustomLayer = 1
    }

    public enum TargetColorMode
    {
        /// <summary>Đặt màu ByLayer cho khối 3D Solid kết quả.</summary>
        ByLayer = 0,
        /// <summary>Giữ màu của khối nguồn có thể tích lớn nhất.</summary>
        KeepPrimaryColor = 1
    }

    /// <summary>
    /// Thông số người dùng chọn cho lệnh AT_Gop_3D_Solid.
    /// </summary>
    public sealed class Gop3DSolidOptions
    {
        public SolidSourceScope SourceScope { get; set; } = SolidSourceScope.AllInModelSpace;
        public List<ObjectId> SourceIds { get; set; } = new List<ObjectId>();
        public string SourceFilterLayerName { get; set; } = string.Empty;

        public bool IncludeBodies { get; set; } = true;
        public bool SkipHiddenLayers { get; set; } = true;
        public bool UnlockLockedLayers { get; set; } = false;

        public SolidMergeGroupingMode GroupingMode { get; set; } = SolidMergeGroupingMode.AllIntoOne;
        public TargetLayerMode OutputLayerMode { get; set; } = TargetLayerMode.KeepPrimaryLayer;
        public string TargetLayerName { get; set; } = "0";
        public TargetColorMode OutputColorMode { get; set; } = TargetColorMode.ByLayer;

        public bool DeleteOriginals { get; set; } = true;
        public bool CopyPropertySets { get; set; } = true;
        public bool ShiftToLocalOrigin { get; set; } = true;

        public double TouchTolerance { get; set; } = 0.01;
        public int MaxMergeSeconds { get; set; } = 180;

        public bool SelectAfterRun { get; set; } = true;
        public bool ZoomAfterRun { get; set; } = false;
    }

    public sealed class Gop3DSolidPreviewStats
    {
        public int SolidCount { get; init; }
        public int BodyCount { get; init; }
        public int LayerCount { get; init; }
        public double TotalVolume { get; init; }
        public string SummaryText { get; init; } = string.Empty;
        public int TotalCount => SolidCount + BodyCount;
    }

    public sealed class Gop3DSolidGroupSummary
    {
        public string GroupName { get; init; } = string.Empty;
        public int InputCount { get; init; }
        public int OutputCount { get; init; }
        public double InputVolume { get; init; }
        public double OutputVolume { get; init; }
        public int TouchingMerges { get; init; }
        public int DisjointMerges { get; init; }
        public int FallbackMerges { get; init; }
        public int FailedPairs { get; init; }
        public double ElapsedSeconds { get; init; }
    }

    public sealed class Gop3DSolidResult
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;
        public int InputSolidCount { get; init; }
        public int ConvertedBodyCount { get; init; }
        public int SkippedBodyCount { get; init; }
        public int SkippedLockedCount { get; init; }
        public int OutputSolidCount { get; init; }
        public int ErasedOriginalCount { get; init; }
        public int PreservedOriginalCount { get; init; }
        public double TotalInputVolume { get; init; }
        public double TotalOutputVolume { get; init; }
        public bool CancelledByUser { get; init; }
        public bool TimeLimitReached { get; init; }
        public double ElapsedSeconds { get; init; }
        public List<ObjectId> CreatedSolidIds { get; init; } = new List<ObjectId>();
        public List<ObjectId> PreservedUnmergedIds { get; init; } = new List<ObjectId>();
        public List<Gop3DSolidGroupSummary> GroupSummaries { get; init; } = new List<Gop3DSolidGroupSummary>();
        public List<string> Warnings { get; init; } = new List<string>();
    }
}
