using System.Globalization;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Shared.Civil;

/// <summary>Exact-handle profile operations shared by UI/bridge callers; caller owns document lock.</summary>
public static class AssistantProfileService
{
    public static object Read(Database db, string handle)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        Profile profile = Open(db, tr, handle, OpenMode.ForRead);
        var result = Snapshot(profile);
        tr.Commit();
        return result;
    }

    public static object Shift(Database db, JsonElement request)
    {
        string handle = request.GetProperty("handle").GetString() ?? "";
        double delta = request.GetProperty("delta").GetDouble();
        double? start = OptionalNumber(request, "start"), end = OptionalNumber(request, "end");
        if (!double.IsFinite(delta) || Math.Abs(delta) < 0.00001 ||
            start.HasValue && !double.IsFinite(start.Value) || end.HasValue && !double.IsFinite(end.Value) ||
            start.HasValue && end.HasValue && start > end)
            throw new ArgumentException("Delta hoặc khoảng lý trình không hợp lệ.");

        using Transaction tr = db.TransactionManager.StartTransaction();
        Profile profile = Open(db, tr, handle, OpenMode.ForRead);
        if (profile.ProfileType != ProfileType.FG || profile.IsReferenceObject)
            throw new ArgumentException("Chỉ sửa Profile thiết kế FG nội bộ; không sửa Data Reference.");
        var indices = new List<int>();
        for (int i = 0; i < profile.PVIs.Count; i++)
        {
            ProfilePVI pvi = profile.PVIs[i];
            if ((!start.HasValue || pvi.RawStation >= start) && (!end.HasValue || pvi.RawStation <= end))
            {
                if (!double.IsFinite(pvi.Elevation + delta)) throw new ArgumentException("Cao độ không hữu hạn.");
                indices.Add(i);
            }
        }
        if (indices.Count == 0) throw new ArgumentException("Không có PVI trong khoảng đã chọn.");
        profile.UpgradeOpen();
        foreach (int i in indices) profile.PVIs[i].Elevation += delta;
        object after = Snapshot(profile);
        tr.Commit();
        return new { status = "success", changed_pvis = indices.Count, profile = after,
            corridor_rebuilt = false, message = "Đã dịch PVI. Corridor phụ thuộc có thể cần Rebuild." };
    }

    private static Profile Open(Database db, Transaction tr, string handle, OpenMode mode)
    {
        if (!long.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long value) || value <= 0)
            throw new ArgumentException("Handle không hợp lệ.");
        ObjectId id;
        try { id = db.GetObjectId(false, new Handle(value), 0); }
        catch (Autodesk.AutoCAD.Runtime.Exception) { throw new ArgumentException("Không tìm thấy Handle trong bản vẽ."); }
        if (id.IsNull || !id.IsValid || id.IsErased || tr.GetObject(id, mode) is not Profile profile)
            throw new ArgumentException("Handle không phải Profile còn tồn tại.");
        if (profile.PVIs.Count > 10000) throw new ArgumentException("Profile vượt giới hạn 10.000 PVI cho trợ lý.");
        return profile;
    }

    private static object Snapshot(Profile profile)
    {
        var pvis = new List<object>();
        for (int i = 0; i < profile.PVIs.Count; i++)
        {
            ProfilePVI pvi = profile.PVIs[i];
            double curveLen = 0, gIn = 0, gOut = 0;
            try { curveLen = pvi.VerticalCurve?.Length ?? 0; } catch { }
            if (i > 0) try { gIn = Math.Round(pvi.GradeIn * 100.0, 4); } catch { }
            if (i < profile.PVIs.Count - 1) try { gOut = Math.Round(pvi.GradeOut * 100.0, 4); } catch { }
            pvis.Add(new { index = i, station = pvi.RawStation, elevation = pvi.Elevation, curve_length = curveLen, grade_in_pct = gIn, grade_out_pct = gOut });
        }
        string styleName = "";
        try { styleName = profile.StyleName ?? ""; } catch { }
        return new { status = "ok", handle = profile.Handle.ToString(), name = profile.Name,
            profile_type = profile.ProfileType.ToString(), is_reference = profile.IsReferenceObject,
            style = styleName, layer = profile.Layer, starting_station = profile.StartingStation, ending_station = profile.EndingStation,
            alignment_handle = profile.AlignmentId.Handle.ToString(), pvis };
    }

    private static double? OptionalNumber(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetDouble() : null;
}
