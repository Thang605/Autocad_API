using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Colors;
using CadColor = Autodesk.AutoCAD.Colors.Color;

namespace MyFirstProject.Shared.Cad.Rebar2D;

// Không thay đổi đơn vị DWG hay kiểu nét/layer sẵn có của người dùng.
internal sealed record DraftUnits(int MmPerUnit, int Scale)
{
    public double U(double mm) => mm / MmPerUnit;
    public double TextHeight => U(2.0 * Scale);
    public static DraftUnits For(Database db) => new(db.Insunits switch
    {
        UnitsValue.Meters => 1000, UnitsValue.Centimeters => 10,
        UnitsValue.Millimeters => 1, _ => 0
    }, 20);
}

internal sealed class RebarDrawing
{
    private const string Key = "AT_THEP_2D_V1";
    private readonly Database _db;
    private readonly Transaction _tr;
    private readonly BlockTableRecord _space;
    private readonly Dictionary<string, ObjectId> _layers = new();
    public ObjectId Standard { get; }
    public DraftUnits Units { get; }

    public RebarDrawing(Database db, Transaction tr, DraftUnits units)
    {
        _db = db;
        _tr = tr;
        Units = units;
        if (units.MmPerUnit is not (1 or 10 or 1000) || units.Scale <= 0)
            throw new ArgumentException("Chọn đơn vị bản vẽ và tỷ lệ in.");
        _space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
        var styles = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
        Standard = styles["Standard"];
    }

    private ObjectId Layer(string name)
    {
        if (_layers.TryGetValue(name, out var id)) return id;
        var lt = (LayerTable)_tr.GetObject(_db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(name))
        {
            var layer = (LayerTableRecord)_tr.GetObject(lt[name], OpenMode.ForRead);
            if (layer.IsLocked || layer.IsFrozen || layer.IsOff)
                throw new InvalidOperationException($"Layer {name} đang khóa, đóng băng hoặc tắt. Hãy mở trước khi vẽ.");
            id = layer.ObjectId;
        }
        else
        {
            _tr.GetObject(lt.ObjectId, OpenMode.ForWrite);
            var (aci, weight) = name switch
            {
                "06_THEP" => (1, LineWeight.LineWeight035),
                "05_BAO_COT_THEP" => (3, LineWeight.LineWeight015),
                "04_BAO_BT" or "15_KHUNG_BANG" => (7, LineWeight.LineWeight025),
                _ => (7, LineWeight.LineWeight018)
            };
            using var record = new LayerTableRecord { Name = name, LineWeight = weight,
                Color = CadColor.FromColorIndex(ColorMethod.ByAci, (short)aci) };
            id = lt.Add(record);
            _tr.AddNewlyCreatedDBObject(record, true);
        }
        return _layers[name] = id;
    }

    public void Add(Entity entity, string layer, BlockTableRecord? block = null)
    {
        entity.LayerId = Layer(layer);
        entity.ColorIndex = 256;
        entity.LineWeight = LineWeight.ByLayer;
        entity.Linetype = "ByLayer";
        (block ?? _space).AppendEntity(entity);
        _tr.AddNewlyCreatedDBObject(entity, true);
    }

    public void View(Point3d insertion, string role, BarSet set, Action<BlockTableRecord> draw)
    {
        var blocks = (BlockTable)_tr.GetObject(_db.BlockTableId, OpenMode.ForWrite);
        using var definition = new BlockTableRecord { Name = $"AT_THEP_{role}_{set.Id:N}" };
        blocks.Add(definition);
        _tr.AddNewlyCreatedDBObject(definition, true);
        draw(definition);
        using var reference = new BlockReference(insertion, definition.ObjectId);
        Add(reference, "12_KY_HIEU_BLOCK");
        reference.CreateExtensionDictionary();
        var dict = (DBDictionary)_tr.GetObject(reference.ExtensionDictionary, OpenMode.ForWrite);
        using var data = new Xrecord();
        dict.SetAt(Key, data);
        _tr.AddNewlyCreatedDBObject(data, true);
        // JSON mặc định chỉ có ASCII; chia nhỏ để an toàn khi xuất DXF.
        using var values = new ResultBuffer(set.Encode().Chunk(200)
            .Select(c => new TypedValue((int)DxfCode.Text, new string(c))).ToArray());
        data.Data = values;
    }

    public static BarSet? Read(Transaction tr, BlockReference reference)
    {
        try
        {
            var dict = reference.ExtensionDictionary.IsNull ? null :
                (DBDictionary)tr.GetObject(reference.ExtensionDictionary, OpenMode.ForRead);
            if (dict == null || !dict.Contains(Key)) return BarSet.ReadView(reference.Name, null);
            if (tr.GetObject(dict.GetAt(Key), OpenMode.ForRead) is not Xrecord data)
                throw new ArgumentException("Sai kiểu dữ liệu thép.");
            using var values = data.Data;
            var parts = values?.AsArray();
            if (parts is not { Length: > 0 } || parts.Any(v => v.TypeCode != (int)DxfCode.Text || v.Value is not string))
                throw new ArgumentException("Bản ghi thép bị hỏng.");
            return BarSet.ReadView(reference.Name, string.Concat(parts.Select(v => (string)v.Value)));
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException($"Block {reference.Handle}: {ex.Message}", ex);
        }
    }

    public void Path(BlockTableRecord block, string layer, bool closed, params (double X, double Y)[] mm)
    {
        using var poly = new Polyline(mm.Length);
        for (int i = 0; i < mm.Length; ++i)
            poly.AddVertexAt(i, new Point2d(Units.U(mm[i].X), Units.U(mm[i].Y)), 0, 0, 0);
        poly.Closed = closed;
        Add(poly, layer, block);
    }

    public void Rectangle(BlockTableRecord block, string layer, double w, double h, double inset = 0) =>
        Path(block, layer, true, (inset, inset), (w - inset, inset), (w - inset, h - inset), (inset, h - inset));

    public void Dot(BlockTableRecord block, double x, double y, int diameter)
    {
        using var circle = new Circle(new Point3d(Units.U(x), Units.U(y), 0), Vector3d.ZAxis, Units.U(diameter / 2.0));
        Add(circle, "06_THEP", block);
    }

    public void Text(BlockTableRecord block, double x, double y, string text, bool title = false)
    {
        using var label = new DBText { TextStyleId = Standard, Height = Units.U((title ? 3.5 : 2.0) * Units.Scale),
            Position = new Point3d(Units.U(x), Units.U(y), 0), TextString = text };
        Add(label, title ? "02_TEXT_TO" : "01_TEXT", block);
    }
}
