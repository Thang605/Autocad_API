using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

/// <summary>Kích thước theo mét. Dốc là tỷ số, từ tim ra ngoài. Các lớp từ trên xuống.</summary>
public sealed record TaoMatCatDienHinhOptions(
    string Name, Point3d Location, ObjectId AssemblyStyleId, ObjectId CodeSetStyleId,
    string LanePath, string ShoulderPath, string SlopePath,
    AssemblySideSpec Left, double[] LeftLayers, AssemblySideSpec Right, double[] RightLayers,
    bool Confirmed = false)
{
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name != Name.Trim() || Name.Any(char.IsControl) ||
            Name.IndexOfAny("<>/\\\":;?*|=,".ToCharArray()) >= 0)
            throw new ArgumentException("Nhập tên Assembly hợp lệ, không có ký tự đặc biệt.");
        if (!double.IsFinite(Location.X) || !double.IsFinite(Location.Y) || !double.IsFinite(Location.Z))
            throw new ArgumentException("Điểm đặt không hợp lệ.");
        ValidateSide("Trái", Left, LeftLayers);
        ValidateSide("Phải", Right, RightLayers);
        if (!Confirmed) throw new ArgumentException("Chưa xác nhận nguồn tin cậy của cả ba PKT cho lần nạp này.");
    }

    private static void ValidateSide(string label, AssemblySideSpec side, double[] layers)
    {
        if (side == null || !(side.LaneWidth > 0 && side.ShoulderWidth > 0 && side.CutSlope > 0 && side.FillSlope > 0) ||
            !double.IsFinite(side.LaneWidth + side.ShoulderWidth) || !double.IsFinite(side.CutSlope + side.FillSlope) ||
            !double.IsFinite(side.LaneSlope * side.LaneWidth) || !double.IsFinite(side.ShoulderSlope * side.ShoulderWidth))
            throw new ArgumentException($"{label}: nhập số hữu hạn, bề rộng và dốc taluy phải dương.");
        if (layers == null || layers.Length is < 1 or > 5 || layers.Any(h => !double.IsFinite(h) || h <= 0))
            throw new ArgumentException($"{label}: cần 1–5 chiều dày lớp dương (m), cách nhau bằng dấu ;.");
    }
}
