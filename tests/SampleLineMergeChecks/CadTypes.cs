// Chỉ thay các kiểu dữ liệu của snapshot để kiểm tra lập kế hoạch mà không cần CAD.
namespace Autodesk.AutoCAD.DatabaseServices
{
    public readonly record struct ObjectId(int Value)
    {
        public static ObjectId Null => default;
    }
}

namespace Autodesk.AutoCAD.Geometry
{
    internal readonly struct Point2d
    {
        public double GetDistanceTo(Point2d other) => throw new NotSupportedException();
    }
}

namespace Autodesk.Civil.DatabaseServices
{
    internal enum SectionSourceType { }
    internal enum SectionUpdateType { }
}
