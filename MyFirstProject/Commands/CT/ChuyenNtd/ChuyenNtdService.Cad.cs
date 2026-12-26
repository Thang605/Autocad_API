using System.Globalization;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class NtdDrawing
{
    // Chỉ đọc Model của axis.dwg trong tiến trình con. Không lấy đối tượng trong khối hoặc Xref.
    private static void ReadCadAxis(Database source, string folder)
    {
        var request = JsonSerializer.Deserialize<NtdCadRequest>(File.ReadAllText(Path.Combine(folder, "request.json")))
            ?? throw new InvalidDataException("Thiếu yêu cầu chọn tim CAD.");
        using var tx = source.TransactionManager.StartTransaction();
        var table = (BlockTable)tx.GetObject(source.BlockTableId, OpenMode.ForRead);
        var space = (BlockTableRecord)tx.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        ObjectId id;
        if (request.Handle.Length != 0)
        {
            if (!long.TryParse(request.Handle, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long number)
                || number <= 0 || !source.TryGetObjectId(new Handle(number), out id) || id.IsNull || id.IsErased)
                throw new InvalidDataException($"Không có đối tượng #{request.Handle} trong DWG tim.");
        }
        else
        {
            var ids = space.Cast<ObjectId>().Where(o => o.ObjectClass.DxfName is "LINE" or "LWPOLYLINE" or "POLYLINE" or "AECC_ALIGNMENT").Take(2).ToArray();
            Require(ids.Length == 1, "Không xác định duy nhất tim trong Model. Nhập Handle của đối tượng lấy từ lệnh LIST.");
            id = ids[0];
        }
        if (tx.GetObject(id, OpenMode.ForRead) is not Autodesk.AutoCAD.DatabaseServices.Entity e || e.OwnerId != space.ObjectId)
            throw new InvalidDataException("Handle không thuộc Model hoặc nằm trong khối/tham chiếu.");
        RoadVertex[] vertices = ReadVertices(source, tx, e, request.FullAxis);
        string zone = CivilDocument.GetCivilDocument(source).Settings.DrawingSettings.UnitZoneSettings.CoordinateSystemCode?.Trim() ?? "";
        var cad = new NtdCadAxis(e.Handle.ToString(), e.Layer, (int)source.Insunits, vertices, zone);
        _ = cad.Azimuth;
        tx.Abort();
        File.WriteAllText(Path.Combine(folder, "axis.json"), JsonSerializer.Serialize(cad));
    }

    private static RoadVertex[] ReadVertices(Database source, Transaction tx, Autodesk.AutoCAD.DatabaseServices.Entity e, bool full)
    {
        static RoadVertex V(Point3d p) => new(p.X, p.Y);
        switch (e)
        {
            case Line line:
                return [V(line.StartPoint), V(line.EndPoint)];
            case Polyline pl when !pl.Closed && pl.NumberOfVertices >= 2 && Math.Abs(pl.Normal.Z) > 1 - 1e-12:
                int n = full ? pl.NumberOfVertices : 2;
                var v = new RoadVertex[n];
                for (int i = 0; i < n; i++)
                {
                    if (i + 1 < n) Require(pl.GetSegmentType(i) == SegmentType.Line && pl.GetBulgeAt(i) == 0,
                        $"Cạnh {i + 1} không thẳng. Không thay cung bằng dây; dùng Alignment.");
                    v[i] = V(pl.GetPoint3dAt(i));
                }
                return v;
            case Polyline3d p3 when !p3.Closed && p3.PolyType == Poly3dType.SimplePoly:
                return p3.Cast<ObjectId>().Take(full ? int.MaxValue : 2)
                    .Select(o => V(((PolylineVertex3d)tx.GetObject(o, OpenMode.ForRead)).Position)).ToArray();
            case Alignment al when !al.IsReferenceObject && al.StationEquations.Count == 0:
                if (full) return RoadAlignmentReader.ReadVertices(source, tx, e.ObjectId);
                RoadAlignmentReader.RequireMeters(source);
                if (al.Entities.Count == 0 || al.Entities.GetEntityByOrder(0) is not AlignmentLine first)
                    throw new InvalidDataException("Alignment phải bắt đầu bằng đoạn thẳng.");
                return [new(first.StartPoint.X, first.StartPoint.Y), new(first.EndPoint.X, first.EndPoint.Y)];
            default:
                throw new InvalidDataException("Cần LINE, đa tuyến mở (2D nhẹ/3D đơn) hoặc Alignment cục bộ không có phương trình cọc.");
        }
    }
}
