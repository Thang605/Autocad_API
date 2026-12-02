using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    public enum CutFillSolidMergeMode
    {
        /// <summary>Ghép các khối cùng loại liền nhau bằng 3D Boolean Union có kiểm tra tiếp xúc thực.</summary>
        UnionAdjacent = 0,
        /// <summary>Gộp toàn bộ khối Đào thành 1 Solid và toàn bộ khối Đắp thành 1 Solid.</summary>
        UnionAllByType = 1,
        /// <summary>Giữ theo từng mảnh lớn (không Boolean Union).</summary>
        Chunked = 2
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
        public bool ClearExistingSolidsOnTargetLayers { get; set; } = false;

        public CutFillSolidMergeMode MergeMode { get; set; } = CutFillSolidMergeMode.UnionAdjacent;
        public double MinHeightTolerance { get; set; } = 0.001;
        public double MinVolumeTolerance { get; set; } = 0.01;
        public int MaxTrianglesPerChunk { get; set; } = 1500;
        public int MaxTrianglesPerMergedSolid { get; set; } = 25000;
        public int MaxMergeSeconds { get; set; } = 45;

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
        public int FilteredMicroZoneCount { get; init; }
        public double FilteredMicroVolume { get; init; }
    }

    public sealed class CutFillExecutionResult
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;
        public List<ObjectId> CreatedCutSolidIds { get; init; } = new List<ObjectId>();
        public List<ObjectId> CreatedFillSolidIds { get; init; } = new List<ObjectId>();
        public int PreMergeCutSolidCount { get; init; }
        public int PreMergeFillSolidCount { get; init; }
        public double AnalyticalCutVolume { get; init; }
        public double AnalyticalFillVolume { get; init; }
        public double ActualSolidCutVolume { get; init; }
        public double ActualSolidFillVolume { get; init; }
        public double CutArea { get; init; }
        public double FillArea { get; init; }
        public int CutZoneCount { get; init; }
        public int FillZoneCount { get; init; }
        public int FilteredMicroZoneCount { get; init; }
        public double FilteredMicroVolume { get; init; }
        public int ClearedOldSolidCount { get; init; }
        public ObjectId SummaryTableId { get; init; } = ObjectId.Null;
        public int FailedChunkCount { get; init; }
        public bool CancelledByUser { get; init; }
        public bool MergeTimeLimitReached { get; init; }
        public List<string> Warnings { get; init; } = new List<string>();
        public double ElapsedSeconds { get; init; }
        public double LoadSeconds { get; init; }
        public double OverlaySeconds { get; init; }
        public double BuildMeshSeconds { get; init; }
        public double ConvertSolidSeconds { get; init; }
        public double MergeSeconds { get; init; }
        public double AppendSeconds { get; init; }
        public int ConvertCallCount { get; init; }
        public int ConvertFallbackSplitCount { get; init; }
        public double MaxSingleConvertSeconds { get; init; }
        public int MergeSuccessCount { get; init; }
        public int MergeDisjointFastCount { get; init; }
        public int MergeSkippedByGuardCount { get; init; }
        public double MaxSingleMergeSeconds { get; init; }
    }
}
