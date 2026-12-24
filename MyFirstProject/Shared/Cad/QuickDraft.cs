using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Shared.Cad;

/// <summary>Không thay đổi CLAYER, DIMSTYLE, UCS hoặc thông số toàn bản vẽ.</summary>
internal sealed class QuickDraft
{
    readonly Database _db;
    readonly Transaction _tr;
    readonly BlockTableRecord _space;
    readonly QuickDraftOptions _options;
    readonly Dictionary<string, ObjectId> _layers = new(StringComparer.OrdinalIgnoreCase);
    int _count;
    public double K => _options.Scale / 1000.0;
    public ObjectId DimStyle => ((DimStyleTable)Read(_db.DimStyleTableId))[_options.Style];
    public ObjectId TextStyle => ((TextStyleTable)Read(_db.TextStyleTableId))[_options.Style];
    public ObjectId LeaderStyle
    {
        get
        {
            var dict = (DBDictionary)Read(_db.MLeaderStyleDictionaryId);
            return dict.Contains("T27-LEADER") ? dict.GetAt("T27-LEADER") : _db.MLeaderstyle;
        }
    }

    private QuickDraft(Database db, Transaction tr, QuickDraftOptions options)
    {
        _db = db;
        _options = options;
        _tr = tr;
        _space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
    }

    public static int Run(Database db, Editor ed, QuickDraftOptions options, Action<QuickDraft> action)
    {
        if (db.CurrentSpaceId != options.SpaceId) throw new ArgumentException("Không gian vẽ đã thay đổi. Chọn lại dữ liệu.");
        using var tr = db.TransactionManager.StartTransaction();
        var draft = new QuickDraft(db, tr, options);
        action(draft);
        if (draft._count == 0) throw new ArgumentException("Không có kết quả. Kiểm tra lại dữ liệu đã chọn.");
        tr.Commit();
        return draft._count;
    }

    public DBObject Read(ObjectId id) => _tr.GetObject(id, OpenMode.ForRead);

    public T Source<T>(ObjectId id) where T : Entity
    {
        if (!PersistentState.IsAlive(id, _db) || Read(id) is not T e || e.OwnerId != _space.ObjectId)
            throw new ArgumentException("Đối tượng không phù hợp hoặc không còn trong không gian hiện hành. Vui lòng chọn lại.");
        return e;
    }

    public Curve Path(ObjectId id)
    {
        var c = Source<Curve>(id);
        if (c is not (Line or Polyline or Arc or Circle) ||
            c is Polyline p && !p.Normal.IsEqualTo(Vector3d.ZAxis) ||
            c is Arc a && !a.Normal.IsEqualTo(Vector3d.ZAxis) ||
            c is Circle circle && !circle.Normal.IsEqualTo(Vector3d.ZAxis) ||
            Math.Abs(c.StartPoint.Z - c.EndPoint.Z) > QuickDraftMath.Eps || Length(c) <= QuickDraftMath.Eps)
            throw new ArgumentException("Chọn đường 2D không suy biến, pháp tuyến +Z, song song mặt phẳng XY.");
        return c;
    }

    public static double Length(Curve c) => c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam);

    public static void SamePlane(Point3d a, Point3d b)
    {
        if (Math.Abs(a.Z - b.Z) > QuickDraftMath.Eps) throw new ArgumentException("Các điểm cần cùng cao độ Z.");
    }

    public static Vector3d Left(Vector3d v)
    {
        if (Math.Abs(v.Z) > QuickDraftMath.Eps || v.Length <= QuickDraftMath.Eps)
            throw new ArgumentException("Hai điểm cần khác nhau và cùng cao độ Z.");
        return new Vector3d(-v.Y, v.X, 0).GetNormal();
    }

    private ObjectId Layer(string name)
    {
        if (_layers.TryGetValue(name, out var id)) return id;
        var table = (LayerTable)Read(_db.LayerTableId);
        if (!table.Has(name)) throw new ArgumentException($"Không có layer {name}.");
        var layer = (LayerTableRecord)Read(table[name]);
        if (layer.IsLocked || layer.IsFrozen || layer.IsOff || layer.IsDependent)
            throw new ArgumentException($"Layer {name} đang khóa, ẩn hoặc phụ thuộc Xref. Hãy chọn layer khác.");
        return _layers[name] = layer.ObjectId;
    }

    // Quyền sở hữu được chuyển cho Transaction sau khi append; bên gọi dùng using cho đối tượng tạm.
    public ObjectId Add(Entity entity, string? layer = null, bool preserve = false)
    {
        if (_count >= 10000) throw new ArgumentException("Mỗi lần tạo tối đa 10.000 đối tượng.");
        if (!preserve)
        {
            entity.LayerId = Layer(layer ?? _options.Layer);
            entity.ColorIndex = 256;
            entity.Linetype = "ByLayer";
            entity.LineWeight = LineWeight.ByLayer;
            if (entity is Curve) entity.LinetypeScale = K;
            if (entity is Polyline p) p.ConstantWidth = 0;
        }
        else Layer(entity.Layer);
        var id = _space.AppendEntity(entity);
        _tr.AddNewlyCreatedDBObject(entity, true);
        _count++;
        return id;
    }

    public void PathThrough(IReadOnlyList<Point3d> points, bool close = false)
    {
        using var pl = new Polyline(points.Count) { Elevation = points[0].Z };
        foreach (var p in points)
        {
            SamePlane(points[0], p);
            if (pl.NumberOfVertices > 0 && pl.GetPoint3dAt(pl.NumberOfVertices - 1).DistanceTo(p) <= QuickDraftMath.Eps) continue;
            pl.AddVertexAt(pl.NumberOfVertices, new Point2d(p.X, p.Y), 0, 0, 0);
        }
        if (pl.NumberOfVertices < (close ? 3 : 2)) throw new ArgumentException("Không đủ đỉnh phân biệt để tạo đường.");
        pl.Closed = close;
        Add(pl);
    }

    public void Rectangle(Point3d corner, double width, double height)
    {
        Vector3d x = Vector3d.XAxis * width, y = Vector3d.YAxis * height;
        PathThrough([corner, corner + x, corner + x + y, corner + y], true);
    }

    public void Dim(Dimension dim)
    {
        dim.DimensionStyle = DimStyle;
        dim.Dimscale = K;
        dim.Dimtxt = 2;
        dim.Dimasz = 1.8;
        dim.Dimlfac = 1;
        dim.Dimdec = 2;
        Add(dim, string.IsNullOrEmpty(_options.DimensionLayer) ? null : _options.DimensionLayer);
    }

    public void Aligned(Point3d a, Point3d b, Point3d position)
    {
        SamePlane(a, b);
        SamePlane(a, position);
        if (Math.Abs((position - a).DotProduct(Left(b - a))) <= QuickDraftMath.Eps)
            throw new ArgumentException("Đặt đường kích thước ra ngoài đoạn đo.");
        using var dim = new AlignedDimension(a, b, position, "", DimStyle);
        Dim(dim);
    }


}
