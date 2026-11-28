using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>Phạm vi lấy đối tượng để kiểm tra.</summary>
    public enum PropertyScopeMode
    {
        ModelSpace = 0,
        SelectedObjects = 1
    }

    /// <summary>Chế độ kiểm tra Property Set.</summary>
    public enum PropertyCheckMode
    {
        GroupBySimilarity = 0,
        CompareWithSample = 1
    }

    /// <summary>Mức độ so sánh Property Set.</summary>
    public enum PropertyCompareLevel
    {
        PropertySetAndValues = 0,
        PropertySetNamesOnly = 1
    }

    /// <summary>Bộ lọc hiển thị bảng nhóm kết quả.</summary>
    public enum ResultGroupFilterMode
    {
        All = 0,
        DuplicatesOnly = 1,
        UniqueOnly = 2,
        NoPropertySetOnly = 3,
        MatchesSampleOnly = 4,
        DiffersSampleOnly = 5
    }

    /// <summary>
    /// Thông số người dùng chọn trên Form, truyền từ Form sang Service.
    /// Dùng luôn làm mô hình GHI NHỚ giữa các lần chạy (xem KiemTraPropertySetForm.Settings.cs).
    /// </summary>
    public sealed class KiemTraPropertySetOptions
    {
        public PropertyScopeMode ScopeMode { get; set; } = PropertyScopeMode.ModelSpace;

        /// <summary>Đối tượng nguồn đã chọn trên bản vẽ khi dùng chế độ SelectedObjects.</summary>
        public List<ObjectId> SourceIds { get; set; } = new List<ObjectId>();

        /// <summary>Chuỗi rỗng = tất cả Layer.</summary>
        public string LayerFilter { get; set; } = "";

        /// <summary>Chuỗi rỗng = tất cả loại đối tượng.</summary>
        public string EntityTypeFilter { get; set; } = "";

        public PropertyCheckMode CheckMode { get; set; } = PropertyCheckMode.GroupBySimilarity;

        /// <summary>Đối tượng mẫu khi dùng chế độ CompareWithSample.</summary>
        public ObjectId SampleObjectId { get; set; } = ObjectId.Null;

        public PropertyCompareLevel CompareLevel { get; set; } = PropertyCompareLevel.PropertySetAndValues;

        public List<string> SelectedPropertySetNames { get; set; } = new List<string>();

        public bool FilterBySelectedPropertySets { get; set; } = false;

        /// <summary>Khóa thuộc tính định dạng bởi PropertyKey.Format(ps, prop).</summary>
        public List<string> SelectedPropertyKeys { get; set; } = new List<string>();

        public bool FilterBySelectedProperties { get; set; } = false;

        public bool IgnoreCase { get; set; } = true;

        public bool TrimWhitespace { get; set; } = true;

        public bool IgnoreAutomaticProperties { get; set; } = false;

        /// <summary>Chỉ áp dụng ở ModelSpace; chế độ SelectedObjects luôn giữ đủ đối tượng đã chọn.</summary>
        public bool IncludeObjectsWithoutPropertySet { get; set; } = false;

        public double NumericTolerance { get; set; } = 0.001;

        public ResultGroupFilterMode ResultFilter { get; set; } = ResultGroupFilterMode.All;

        public bool ZoomOnSelectAndClose { get; set; } = true;
    }
}
