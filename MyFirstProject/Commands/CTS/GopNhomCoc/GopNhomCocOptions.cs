using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Chế độ nhóm cọc đích khi gộp.</summary>
    public enum MergeTargetMode
    {
        ExistingGroup = 0,
        NewGroup = 1
    }

    /// <summary>Cách xử lý khi hai cọc trùng lý trình (trong sai số cho phép).</summary>
    public enum DuplicateStationPolicy
    {
        Skip = 0,
        Overwrite = 1,
        KeepBoth = 2
    }

    /// <summary>Trạng thái dự kiến / kết quả của từng dòng trong kế hoạch gộp.</summary>
    public enum MergeActionKind
    {
        KeepTarget = 0,
        AddNew = 1,
        AddRenamed = 2,
        Overwrite = 3,
        SkipDuplicate = 4
    }

    /// <summary>
    /// Thông số người dùng chọn trên Form, truyền từ Form sang Service.
    /// Dùng luôn làm mô hình GHI NHỚ giữa các lần chạy (xem GopNhomCocForm.Settings.cs).
    /// </summary>
    public sealed class GopNhomCocOptions
    {
        public ObjectId AlignmentId { get; set; } = ObjectId.Null;
        public string AlignmentName { get; set; } = string.Empty;

        public List<ObjectId> SourceGroupIds { get; set; } = new();
        public List<string> SourceGroupNames { get; set; } = new();

        public MergeTargetMode TargetMode { get; set; } = MergeTargetMode.ExistingGroup;
        public ObjectId TargetGroupId { get; set; } = ObjectId.Null;
        public string TargetGroupName { get; set; } = string.Empty;
        public string NewGroupName { get; set; } = string.Empty;

        public DuplicateStationPolicy DuplicatePolicy { get; set; } = DuplicateStationPolicy.Skip;
        public double StationTolerance { get; set; } = 0.01;

        public bool CopySectionSources { get; set; } = true;
        public bool CopyLabelGroups { get; set; } = true;
        public bool DeleteSourceGroups { get; set; } = false;
        public bool ZoomAfterRun { get; set; } = false;
    }
}
