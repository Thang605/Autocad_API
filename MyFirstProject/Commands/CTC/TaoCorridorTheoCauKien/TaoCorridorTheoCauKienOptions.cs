using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    public enum BaselineSourceType
    {
        FeatureLine = 0,
        Alignment = 1
    }

    /// <summary>1 đường cơ sở (Baseline) của Corridor cấu kiện: FeatureLine hoặc Alignment + Profile.</summary>
    public sealed class BaselineItem
    {
        public BaselineSourceType SourceType { get; set; } = BaselineSourceType.FeatureLine;
        public ObjectId EntityId { get; set; } = ObjectId.Null;

        /// <summary>Chỉ dùng cho Alignment (Trắc dọc thiết kế).</summary>
        public ObjectId ProfileId { get; set; } = ObjectId.Null;

        public string DisplayName { get; set; } = "";

        /// <summary>Tên Baseline đang có trên Corridor (rỗng = dòng mới thêm).</summary>
        public string ExistingBaselineName { get; set; } = "";

        public bool IsExisting => !string.IsNullOrEmpty(ExistingBaselineName);
    }

    /// <summary>
    /// Thông số lệnh CTC_Tao_Corridor_Theo_Cau_Kien: 1 Corridor cấu kiện dùng CHUNG
    /// 1 Mặt cắt (Assembly) + Target cho toàn bộ Baseline.
    /// </summary>
    public sealed class TaoCorridorTheoCauKienOptions
    {
        /// <summary>Corridor có sẵn (Null = tạo Corridor mới theo <see cref="NewCorridorName"/>).</summary>
        public ObjectId ExistingCorridorId { get; set; } = ObjectId.Null;
        public string NewCorridorName { get; set; } = "COR_CauKien";

        public ObjectId AssemblyId { get; set; } = ObjectId.Null;
        public string AssemblyName { get; set; } = "";

        /// <summary>Bề mặt target chung (Null = không gán).</summary>
        public ObjectId TargetSurfaceId { get; set; } = ObjectId.Null;

        /// <summary>Target mở rộng (Offset/Width) và cao độ (Elevation) chung, nếu có.</summary>
        public List<ObjectId> OffsetTargetIds { get; set; } = new List<ObjectId>();

        public double FreqTangent { get; set; } = 10.0;
        public double FreqCurve { get; set; } = 5.0;

        public List<BaselineItem> Items { get; set; } = new List<BaselineItem>();
    }

    /// <summary>Thiết lập đọc được từ Corridor có sẵn để nạp lại lên Form.</summary>
    internal sealed class CorridorSnapshot
    {
        public List<BaselineItem> Items { get; } = new List<BaselineItem>();
        public bool HasRegionSettings { get; set; }
        public ObjectId AssemblyId { get; set; } = ObjectId.Null;
        public ObjectId SurfaceId { get; set; } = ObjectId.Null;
        public List<ObjectId> OffsetTargetIds { get; } = new List<ObjectId>();
        public double FreqTangent { get; set; } = 10.0;
        public double FreqCurve { get; set; } = 5.0;
    }
}
