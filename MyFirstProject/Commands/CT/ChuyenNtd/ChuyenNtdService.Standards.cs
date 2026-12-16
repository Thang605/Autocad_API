using Autodesk.AutoCAD.DatabaseServices;
using AcColor = Autodesk.AutoCAD.Colors.Color;
using ColorMethod = Autodesk.AutoCAD.Colors.ColorMethod;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class NtdDrawing
{
    private ObjectId Layer(string name, short color)
    {
        var layers = Open<LayerTable>(db.LayerTableId);
        if (layers.Has(name)) return layers[name];
        using var layer = new LayerTableRecord { Name = name, Color = AcColor.FromColorIndex(ColorMethod.ByAci, color) };
        var id = layers.Add(layer);
        tr.AddNewlyCreatedDBObject(layer, true);
        return id;
    }

    private void Standards()
    {
        _civil.Settings.DrawingSettings.UnitZoneSettings.DrawingScale = 1; // 1 mm giấy = 1 m mô hình
        db.Insunits = UnitsValue.Meters;
        db.Ltscale = db.Celtscale = 1;
        string[] names = ["TEXT", "TEXT_TO", "DIM", "BAO_BT", "BAO_COT_THEP", "THEP", "TRUC", "KHUAT", "HATCH",
            "RANH_GIOI", "VIEWPORT", "KY_HIEU_BLOCK", "MAT_DAT_TN", "HA_TANG_TALUY", "KHUNG_BANG"];
        short[] colors = [7, 2, 7, 7, 4, 1, 1, 8, 8, 5, 8, 3, 3, 4, 7];
        for (int i = 0; i < names.Length; i++) Layer($"{i + 1:00}_{names[i]}", colors[i]);
        _text = ((TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead))["Standard"];
        var text = Open<TextStyleTableRecord>(_text);
        text.FileName = "tahoma.ttf";
        text.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Tahoma", false, false, 0, 34);
        text.XScale = .9;
        text.TextSize = 0;
        db.Textstyle = _text;
        SetDimensions();
        var dictionary = Open<DBDictionary>(db.MLeaderStyleDictionaryId);
        foreach (string name in new[] { "Standard", "T27-LEADER" })
        {
            using var leader = dictionary.Contains(name) ? Open<MLeaderStyle>(dictionary.GetAt(name)) : new MLeaderStyle();
            if (leader.ObjectId.IsNull)
            {
                leader.PostMLeaderStyleToDb(db, name);
                tr.AddNewlyCreatedDBObject(leader, true);
            }
            leader.TextStyleId = _text;
            leader.TextHeight = 2;
            leader.ArrowSize = 1.8;
            leader.Scale = 1;
            db.MLeaderstyle = leader.ObjectId;
        }
    }

    private void SetDimensions()
    {
        var table = Open<DimStyleTable>(db.DimStyleTableId);
        foreach (int value in new[] { 1000, 10, 20, 25, 50, 75, 100, 150, 200, 250, 500, 750, 2000, 5000, 10000 })
        {
            string key = "1-" + value;
            using var dim = table.Has(key) ? Open<DimStyleTableRecord>(table[key]) : new DimStyleTableRecord();
            if (dim.ObjectId.IsNull)
            {
                dim.CopyFrom(tr.GetObject(table[value == 1000 ? "Standard" : "1-1000"], OpenMode.ForRead));
                dim.Name = key;
                table.Add(dim);
                tr.AddNewlyCreatedDBObject(dim, true);
            }
            dim.Dimtxt = 2;
            dim.Dimasz = 1.8;
            dim.Dimscale = value / 1000.0;
            dim.Dimlfac = 1;
            dim.Dimdec = 2;
            dim.Dimtxsty = _text;
            dim.Dimlunit = 2;
            dim.Dimzin = 0;
            if (value != 1000) continue;
            db.Dimstyle = dim.ObjectId;
            db.SetDimstyleData(dim);
        }
    }
}
