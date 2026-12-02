using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    public enum CutFillSolidMergeMode
    {
        /// <summary>Giữ theo từng mảnh (nhanh nhất, khuyến nghị cho mặt phẳng lớn).</summary>
        Chunked = 0,
        /// <summary>Gộp thành 1 khối 3D Solid cho mỗi vùng Đào/Đắp riêng biệt.</summary>
        UnionPerZone = 1,
        /// <summary>Gộp toàn bộ khối Đào thành 1 Solid và toàn bộ khối Đắp thành 1 Solid.</summary>
        UnionAllByType = 2
    }

    /// <summary>
    /// Thông số lệnh CTT_Tao_Khoi_Dao_Dap_3D_Solid - dùng đồng thời cho Form và ghi nhớ giữa các lần chạy.
    /// </summary>
    public sealed class TaoKhoiDaoDapOptions
    {
        public ObjectId BaseSurfaceId { get; set; } = ObjectId.Null;
        public string BaseSurfaceName { get; set; } = string.Empty;

        public ObjectId ComparisonSurfaceId { get; set; } = ObjectId.Null;
        public string ComparisonSurfaceName { get; set; } = string.Empty;

        public List<ObjectId> BoundaryIds { get; set; } = new List<ObjectId>();

        public bool CreateCutSolids { get; set; } = true;
        public string CutLayerName { get; set; } = "DAO_3D_SOLID";

        public bool CreateFillSolids { get; set; } = true;
        public string FillLayerName { get; set; } = "DAP_3D_SOLID";

        public bool EnsureLayerColor { get; set; } = true;

        public CutFillSolidMergeMode MergeMode { get; set; } = CutFillSolidMergeMode.Chunked;
        public double MinHeightTolerance { get; set; } = 0.001;
        public int MaxTrianglesPerChunk { get; set; } = 600;

        public bool InsertSummaryTable { get; set; } = false;
        public bool ZoomAndSelectAfterRun { get; set; } = true;
    }

    public sealed class CutFillPreviewStats
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;
        public double CutVolume { get; init; }
        public double FillVolume { get; init; }
        public double NetVolume => FillVolume - CutVolume;
        public double CutArea { get; init; }
        public double FillArea { get; init; }
        public int CutZoneCount { get; init; }
        public int FillZoneCount { get; init; }
    }

    public sealed class CutFillExecutionResult
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;
        public List<ObjectId> CreatedCutSolidIds { get; init; } = new List<ObjectId>();
        public List<ObjectId> CreatedFillSolidIds { get; init; } = new List<ObjectId>();
        public double AnalyticalCutVolume { get; init; }
        public double AnalyticalFillVolume { get; init; }
        public double ActualSolidCutVolume { get; init; }
        public double ActualSolidFillVolume { get; init; }
        public double CutArea { get; init; }
        public double FillArea { get; init; }
        public int CutZoneCount { get; init; }
        public int FillZoneCount { get; init; }
        public ObjectId SummaryTableId { get; init; } = ObjectId.Null;
        public int FailedChunkCount { get; init; }
        public List<string> Warnings { get; init; } = new List<string>();
        public double ElapsedSeconds { get; init; }
    }
}
