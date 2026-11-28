using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Một dòng bất biến trong bảng xem trước.</summary>
internal sealed record MoveRow(ObjectId Id, string Name, double OldStation, double NewStation);

/// <summary>Ảnh chụp chỉ đọc của đầu vào và kết quả, gắn với đúng database.</summary>
internal sealed record MovePreview(Database Database, ObjectId AlignmentId, double Start, double End,
    double First, double Second, IReadOnlyList<MoveRow> Rows, MoveInputs Inputs);

/// <summary>Immutable identities and scalar inputs associated with the displayed preview.</summary>
internal sealed record MoveInputs(ObjectId DatabaseIdentity, MoveMode Mode, double Value,
    ObjectId Reference1, ObjectId Reference2, Autodesk.AutoCAD.Geometry.Point3d Point1,
    Autodesk.AutoCAD.Geometry.Point3d Point2, bool HasPoints);

/// <summary>Đọc preview và ghi nguyên tử, không hiển thị UI bên trong transaction.</summary>
internal static class DichChuyenCocService
{
    /// <summary>Rejects closed or switched drawings before reading or writing.</summary>
    internal static void EnsureActiveDrawing(Database db, ObjectId expectedIdentity)
    {
        var active = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        if (active == null || expectedIdentity.IsNull || !PersistentState.IsAlive(expectedIdentity)
            || db.BlockTableId != expectedIdentity || active.Database.BlockTableId != expectedIdentity)
            throw new InvalidOperationException("Bản vẽ hiện hành đã thay đổi. Hãy mở lại lệnh.");
    }

    /// <summary>Reads a snapshot only in the original active drawing.</summary>
    public static MovePreview Preview(Database db, DichChuyenCocOptions options)
    {
        EnsureActiveDrawing(db, options.DatabaseIdentity);
        using var tr = db.TransactionManager.StartTransaction();
        var preview = Read(db, tr, options);
        tr.Commit();
        return preview;
    }

    /// <summary>Tính lại, so sánh ảnh chụp rồi dịch toàn bộ cọc trong một transaction.</summary>
    public static int Execute(Database db, DichChuyenCocOptions options, MovePreview shown)
    {
        EnsureActiveDrawing(db, options.DatabaseIdentity);
        using var tr = db.TransactionManager.StartTransaction();
        var current = Read(db, tr, options);
        if (!Matches(shown, current))
            throw new InvalidOperationException("Bản vẽ đã thay đổi. Hãy xem trước lại trước khi thực hiện.");
        EnsureActiveDrawing(db, options.DatabaseIdentity);
        foreach (var row in current.Rows)
        {
            var line = (SampleLine)tr.GetObject(row.Id, OpenMode.ForWrite);
            line.Station = row.NewStation;
        }
        tr.Commit();
        return current.Rows.Count;
    }

    /// <summary>Kiểm tra identity, thứ tự, tên, miền tuyến và tất cả lý trình đã hiển thị.</summary>
    private static bool Matches(MovePreview a, MovePreview b)
    {
        if (a.Inputs != b.Inputs || !ReferenceEquals(a.Database, b.Database) || a.AlignmentId != b.AlignmentId || a.Rows.Count != b.Rows.Count
            || !DichChuyenCocCore.Same(a.Start, b.Start) || !DichChuyenCocCore.Same(a.End, b.End)
            || !DichChuyenCocCore.Same(a.First, b.First) || !DichChuyenCocCore.Same(a.Second, b.Second)) return false;
        for (int i = 0; i < a.Rows.Count; i++)
        {
            var x = a.Rows[i]; var y = b.Rows[i];
            if (x.Id != y.Id || x.Name != y.Name || !DichChuyenCocCore.Same(x.OldStation, y.OldStation)
                || !DichChuyenCocCore.Same(x.NewStation, y.NewStation)) return false;
        }
        return true;
    }

    /// <summary>Kiểm tra toàn bộ lựa chọn cùng tuyến, không âm thầm bỏ cọc lỗi.</summary>
    private static MovePreview Read(Database db, Transaction tr, DichChuyenCocOptions options)
    {
        if (options.SourceIds.Length == 0 || options.SourceIds.Distinct().Count() != options.SourceIds.Length)
            throw new ArgumentException("Chọn ít nhất một cọc đích; không được trùng cọc.");
        var lines = options.SourceIds.Select(id => ReadLine(db, tr, id)).ToArray();
        ObjectId alignmentId = lines[0].GetParentAlignmentId();
        if (lines.Any(line => line.GetParentAlignmentId() != alignmentId))
            throw new ArgumentException("Tất cả cọc đích phải thuộc cùng một tuyến.");
        if (!PersistentState.IsAlive(alignmentId, db)) throw new ArgumentException("Tuyến không còn hợp lệ.");
        var alignment = (Alignment)tr.GetObject(alignmentId, OpenMode.ForRead);
        double first = 0, second = 0;
        if (options.Mode == MoveMode.RelativeTwoPoints)
        {
            if (!options.HasPoints) throw new ArgumentException("Chưa chọn đủ hai điểm.");
            double offset = 0;
            alignment.StationOffset(options.Point1.X, options.Point1.Y, ref first, ref offset);
            alignment.StationOffset(options.Point2.X, options.Point2.Y, ref second, ref offset);
        }
        else if (options.Mode is MoveMode.RelativeReferenceDistance or MoveMode.Anchor20 or MoveMode.Anchor40)
        {
            first = ReadReference(db, tr, options.Reference1, alignmentId);
            if (options.Mode == MoveMode.RelativeReferenceDistance)
                second = ReadReference(db, tr, options.Reference2, alignmentId);
        }
        double[] stations = lines.Select(line => line.Station).ToArray();
        double[] moved = DichChuyenCocCore.Calculate(options.Mode, stations, options.Value, first, second,
            alignment.StartingStation, alignment.EndingStation);
        var rows = lines.Select((line, i) => new MoveRow(options.SourceIds[i], line.Name, stations[i], moved[i])).ToArray();
        return new MovePreview(db, alignmentId, alignment.StartingStation, alignment.EndingStation,
            first, second, Array.AsReadOnly(rows), new MoveInputs(options.DatabaseIdentity, options.Mode,
                options.Value, options.Reference1, options.Reference2, options.Point1, options.Point2, options.HasPoints));
    }

    /// <summary>Đọc đúng SampleLine còn sống trong database hiện hành.</summary>
    private static SampleLine ReadLine(Database db, Transaction tr, ObjectId id)
    {
        if (!PersistentState.IsAlive(id, db) || tr.GetObject(id, OpenMode.ForRead) is not SampleLine line)
            throw new ArgumentException("Lựa chọn chứa cọc không hợp lệ hoặc thuộc bản vẽ khác.");
        return line;
    }

    /// <summary>Đọc lý trình cọc tham chiếu cùng tuyến; không tự thêm vào cọc đích.</summary>
    private static double ReadReference(Database db, Transaction tr, ObjectId id, ObjectId alignmentId)
    {
        var line = ReadLine(db, tr, id);
        if (line.GetParentAlignmentId() != alignmentId) throw new ArgumentException("Cọc tham chiếu phải cùng tuyến với cọc đích.");
        return line.Station;
    }
}

