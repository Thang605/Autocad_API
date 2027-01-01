using System;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.UI;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal static partial class CorridorRePhaiV2Service
{
    private const string OwnerKey = "CTC_RP_V2";
    private const string GuideLayer = "CTC-RP-V2-CAODO";
    private static string NameOf(string key) => "RPV2-" + key;

    // Nhận diện bằng dấu sở hữu lưu trong DWG, không dựa vào tiền tố tên để sửa.
    private static string Stamp(string key, ObjectId corridor, Alignment line, Profile grade, Leg first, Leg last) =>
        $"2|{key}|{corridor.Handle}|{line.Handle}|{grade.Handle}|{first.Line.Handle}|{last.Line.Handle}";

    private static void Mark(Transaction tr, DBObject obj, string value)
    {
        if (!obj.IsWriteEnabled) obj = tr.GetObject(obj.ObjectId, OpenMode.ForWrite);
        if (obj.ExtensionDictionary.IsNull) obj.CreateExtensionDictionary();
        var dict = (DBDictionary)tr.GetObject(obj.ExtensionDictionary, OpenMode.ForWrite);
        using var xr = new Xrecord();
        using var data = new ResultBuffer(new TypedValue((int)DxfCode.Text, value));
        xr.Data = data;
        dict.SetAt(OwnerKey, xr);
        tr.AddNewlyCreatedDBObject(xr, true);
    }

    private static string? ReadMark(Transaction tr, DBObject obj)
    {
        if (obj.ExtensionDictionary.IsNull) return null;
        var dict = (DBDictionary)tr.GetObject(obj.ExtensionDictionary, OpenMode.ForRead);
        if (!dict.Contains(OwnerKey)) return null;
        var xr = (Xrecord)tr.GetObject(dict.GetAt(OwnerKey), OpenMode.ForRead);
        using var data = xr.Data;
        return data?.AsArray().SingleOrDefault().Value as string;
    }

    private static bool Matches(AlignmentArc entity, Bend bend, bool allowReverse = false)
    {
        if (Math.Abs(entity.Radius - bend.Radius) > .01 || entity.Length >= Math.PI * entity.Radius || (Flat(entity.CenterPoint) - bend.Center).Length > .01) return false;
        var start = Flat(entity.StartPoint);
        var end = Flat(entity.EndPoint);
        if (!entity.Clockwise && allowReverse) (start, end) = (end, start);
        return (entity.Clockwise || allowReverse) && (start - bend.Start).Length <= .01 && (end - bend.End).Length <= .01;
    }

    private static AlignmentArc ArcOf(Alignment line, Bend bend) => TurnRules.Unique(
        line.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Where(a => Matches(a, bend)),
        "cung đúng chiều, bán kính và hai tiếp điểm (sai số 1 cm)");

    private static Existing? FindExisting(Input ctx, string key, Bend bend, Leg first, Leg last)
    {
        string name = NameOf(key);
        var baselines = ctx.Road.Baselines.Cast<Baseline>().ToArray();
        var lines = ctx.Lines.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            a.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Any(e => Matches(e, bend, true))).ToArray();
        if (lines.Length == 0)
        {
            if (baselines.Any(b => string.Equals(b.Name, "BL-" + name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Tên Baseline đã tồn tại, không tạo trùng.");
            return null;
        }
        var line = TurnRules.Unique(lines, "Alignment trùng cung hoặc tên");
        if (!ctx.Options.AllowUpdate) throw new InvalidOperationException($"Đã có {line.Name}. Chỉ bật cập nhật nếu do V2 tạo.");
        if (line.Name != name || !line.IsConnectedAlignment || line.IsReferenceObject)
            throw new InvalidOperationException($"Đã có tuyến {line.Name} không thuộc V2. Không ghi đè.");
        var info = line.ConnectedAlignmentInfo;
        if (info == null || info.IncomingParentAlignmentId != first.Line.ObjectId || info.OutgoingParentAlignmentId != last.Line.ObjectId)
            throw new InvalidOperationException("Liên kết hai tim cha đã thay đổi.");
        var arc = ArcOf(line, bend);
        var bl = TurnRules.Unique(baselines.Where(b => !b.IsFeatureLineBased() && b.AlignmentId == line.ObjectId), "Baseline V2");
        if (bl.Name != "BL-" + name || bl.BaselineRegions.Count != 1) throw new InvalidOperationException("Cấu trúc Baseline đã thay đổi.");
        var region = bl.BaselineRegions[0];
        var profile = (Profile)ctx.Tr.GetObject(bl.ProfileId, OpenMode.ForRead);
        string stamp = Stamp(key, ctx.Road.ObjectId, line, profile, first, last);
        if (ReadMark(ctx.Tr, line) != stamp || ReadMark(ctx.Tr, profile) != stamp || profile.Name != "TK-" + name ||
            profile.IsReferenceObject || profile.PVIs.Count != 2 || profile.Entities.Count != 1 ||
            Math.Abs(profile.StartingStation - arc.StartStation) > .001 || Math.Abs(profile.EndingStation - arc.EndStation) > .001 ||
            region.Name != "RG-" + name || region.AssemblyId != ctx.Options.AssemblyId ||
            Math.Abs(region.StartStation - arc.StartStation) > .001 || Math.Abs(region.EndStation - arc.EndStation) > .001)
            throw new InvalidOperationException("Không đúng dấu V2, Assembly, trắc dọc hoặc giới hạn Region gốc. Không ghi đè.");
        var targets = region.GetTargets();
        var target = TurnRules.Unique(targets.Cast<SubassemblyTargetInfo>().Where(t =>
            t.TargetType == SubassemblyLogicalNameType.Elevation && string.Equals(t.LogicalName, ctx.Options.ElevationTarget, StringComparison.OrdinalIgnoreCase)),
            "target cao độ V2");
        if (target.TargetIds.Count != 1 || !PersistentState.IsAlive(target.TargetIds[0], ctx.Db) ||
            ctx.Tr.GetObject(target.TargetIds[0], OpenMode.ForRead) is not Polyline3d rail || rail.Layer != GuideLayer ||
            ReadMark(ctx.Tr, rail) != stamp + "|" + rail.Handle)
            throw new InvalidOperationException("Đường dẫn cao độ không thuộc góc rẽ V2 này.");
        if (ctx.Options.EdgeTarget.Length == 0 && targets.Cast<SubassemblyTargetInfo>().Any(t =>
            t.TargetType == SubassemblyLogicalNameType.Offset && t.TargetIds.Count > 0 &&
            !string.Equals(t.LogicalName, ctx.Options.WidthTarget, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Region có target mép hè. Hãy nhập tên và chọn lại ranh thay vì bỏ trống.");
        return new(line, profile, bl, region, rail);
    }

    private static Alignment Connect(Input ctx, Plan p)
    {
        var first = p.In;
        var last = p.Out;
        var styles = ctx.Civil.Styles.LabelSetStyles.AlignmentLabelSetStyles;
        double Overlap(Leg leg)
        {
            double available = leg.Station < leg.JoinStation ? leg.Station - leg.Line.StartingStation : leg.Line.EndingStation - leg.Station;
            if (available < .02) throw new InvalidOperationException($"Tim {leg.Line.Name} không đủ đoạn nối sau tiếp điểm.");
            if (leg.Extra == 0) return Math.Min(5, available * .8);
            if (available < leg.Extra + .001)
                throw new InvalidOperationException($"Tim {leg.Line.Name} không đủ đoạn chồng tới mặt cắt chung.");
            return Math.Max(Math.Min(5, available * .8), Math.Min(leg.Extra + .5, available - .001));
        }
        double overlapIn = Overlap(first), overlapOut = Overlap(last);
        string? error = null;
        // Offset của Connected Alignment phụ thuộc chiều hai tim. Mọi nghiệm sai đều rollback.
        foreach (double oi in new[] { first.Offset, -first.Offset })
        foreach (double oo in new[] { last.Offset, -last.Offset })
        {
            ObjectId id;
            using (var trial = ctx.Db.TransactionManager.StartTransaction())
            {
                try
                {
                    var args = new ConnectedAlignmentParams
                    {
                        IncomingParentAlignmentId = first.Line.ObjectId, OutgoingParentAlignmentId = last.Line.ObjectId,
                        IncomingParentAlignmentStation = first.Station, OutgoingParentAlignmentStation = last.Station,
                        OffsetIn = oi, OffsetOut = oo, CurveRadius = p.Arc.Radius,
                        ConnectionOverlapLengthIn = overlapIn, ConnectionOverlapLengthOut = overlapOut,
                        CurveGroupType = CurbReturnCurveGroupType.Arc
                    };
                    id = Alignment.CreateConnectedAlignment(NameOf(p.Key), ObjectId.Null, first.Line.LayerId, first.Line.StyleId, styles[0], args);
                    var line = (Alignment)trial.GetObject(id, OpenMode.ForRead);
                    if (!line.IsConnectedAlignment) throw new InvalidOperationException("Không phải Connected Alignment.");
                    ArcOf(line, p.Arc);
                }
                catch (System.Exception ex) { error = ex.Message; continue; }
                trial.Commit();
            }
            return (Alignment)ctx.Tr.GetObject(id, OpenMode.ForWrite);
        }
        throw new InvalidOperationException($"Không dựng được cung khớp bình đồ: {error}");
    }
}
