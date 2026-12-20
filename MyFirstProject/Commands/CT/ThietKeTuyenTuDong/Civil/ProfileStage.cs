using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Shared.Civil;
using BandType = Autodesk.Civil.BandType;
using CD = Autodesk.Civil.DatabaseServices;
using Profile = Autodesk.Civil.DatabaseServices.Profile;
using ProfileView = Autodesk.Civil.DatabaseServices.ProfileView;
using static MyFirstProject.Commands.CT.ThietKeTuyenTuDong.ProfileAudit;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class ProfileStage
{
    // db: bản riêng đã khóa. points: lý trình thực và Z đỉnh PVI, Length là toàn chiều dài parabol (m).
    internal static void Build(Database db, RouteSpec r, GradePoint[] points) => Process(db, r, points, true);

    // Gọi lại sau khi bên điều phối lưu và mở lại; không dùng ObjectId của phiên trước.
    internal static void Verify(Database db, RouteSpec r, GradePoint[] points) => Process(db, r, points, false);

    private static void Process(Database db, RouteSpec r, GradePoint[] points, bool create)
    {
        try
        {
            using var tr = db.TransactionManager.StartTransaction();
            var axisId = SurfaceHelpers.FindAlignmentByName(db, tr, r.Axis.Alignment);
            var tinId = SurfaceHelpers.FindSurfaceByName(db, tr, r.Axis.Surface);
            if (axisId.IsNull || tr.GetObject(axisId, OpenMode.ForRead) is not CD.Alignment axis)
                throw new InvalidOperationException($"Không tìm thấy tim '{r.Axis.Alignment}'.");
            if (tinId.IsNull || tr.GetObject(tinId, OpenMode.ForRead) is not CD.TinSurface tin)
                throw new InvalidOperationException($"Không tìm thấy TIN '{r.Axis.Surface}'.");
            if (db.Insunits != UnitsValue.Meters || axis.StationEquations.Count != 0)
                throw new InvalidOperationException("Trắc dọc yêu cầu đơn vị mét và tim không có phương trình cọc.");
            var v = r.View;
            string name = r.Vertical.Profile;
            Validate(v, name, points, axis.StartingStation, axis.EndingStation);
            var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!layers.Has(v.Layer) || tr.GetObject(layers[v.Layer], OpenMode.ForRead) is not LayerTableRecord layer ||
                layer.IsLocked || layer.IsOff || layer.IsFrozen || layer.IsDependent)
                throw new InvalidOperationException($"Cần lớp cục bộ '{v.Layer}' có sẵn, bật, không khóa và không đóng băng.");
            var st = CivilDocument.GetCivilDocument(db).Styles;
            var labels = st.LabelSetStyles.ProfileLabelSetStyles;
            var egStyle = Style(v.GroundStyle, s => st.ProfileStyles[s], "đường tự nhiên");
            var fgStyle = Style(v.ProfileStyle, s => st.ProfileStyles[s], "đường đỏ");
            var egLabels = Style(v.GroundLabelSet, s => labels[s], "bộ nhãn tự nhiên");
            var fgLabels = Style(v.ProfileLabelSet, s => labels[s], "bộ nhãn đường đỏ");
            var grid = Style(v.ViewStyle, s => st.ProfileViewStyles[s], "khung trắc dọc");
            var bandId = Style(v.BandSet, s => st.ProfileViewBandSetStyles[s], "bộ bảng dọc");
            var bands = (ProfileViewBandSetStyle)tr.GetObject(bandId, OpenMode.ForRead);
            var ids = axis.GetProfileIds();
            var egId = Resolve<Profile>(tr, ids, v.GroundName, create);
            var fgId = Resolve<Profile>(tr, ids, name, create);
            var viewId = Resolve<ProfileView>(tr, axis.GetProfileViewIds(), v.Name, create);
            if (create)
            {
                egId = Profile.CreateFromSurface(v.GroundName, axisId, tinId, layer.ObjectId, egStyle, egLabels,
                    0, points[0].Station, points[^1].Station);
                fgId = Profile.CreateByLayout(name, axisId, layer.ObjectId, fgStyle, fgLabels);
                Draw((Profile)tr.GetObject(fgId, OpenMode.ForWrite), points);
                viewId = ProfileView.Create(axisId, new Point3d(v.X!.Value, v.Y!.Value, 0), v.Name, bandId, grid);
                var frame = (ProfileView)tr.GetObject(viewId, OpenMode.ForWrite);
                frame.LayerId = layer.ObjectId;
                frame.StationRangeMode = CD.StationRangeType.UserSpecified;
                frame.StationStart = points[0].Station;
                frame.StationEnd = points[^1].Station;
                Configure(frame, bands, v, egId, fgId, true);
            }
            var eg = (Profile)tr.GetObject(egId, OpenMode.ForRead);
            var fg = (Profile)tr.GetObject(fgId, OpenMode.ForRead);
            var view = (ProfileView)tr.GetObject(viewId, OpenMode.ForRead);
            if (eg.AlignmentId != axisId || fg.AlignmentId != axisId || view.AlignmentId != axisId ||
                eg.ProfileType != CD.ProfileType.EG || eg.DataSourceId != tinId || eg.UpdateMode != CD.ProfileUpdateType.Dynamic ||
                fg.ProfileType != CD.ProfileType.FG || eg.IsReferenceObject || fg.IsReferenceObject)
                throw new InvalidOperationException("Sai liên kết tim, TIN, đường tự nhiên động hoặc đường đỏ cục bộ.");
            if (eg.StyleId != egStyle || fg.StyleId != fgStyle || view.StyleId != grid ||
                eg.LayerId != layer.ObjectId || fg.LayerId != layer.ObjectId || view.LayerId != layer.ObjectId)
                throw new InvalidOperationException("Sai lớp hoặc kiểu đường tự nhiên, đường đỏ hay khung trắc dọc.");
            Configure(view, bands, v, egId, fgId, false);
            CheckGeometry(axis, tin, eg, fg, view, v, points);
            // Có thể ghép các khống chế thủy văn đã tính vào Vertical.Controls khi gọi bước này.
            foreach (var c in r.Vertical.Controls)
            {
                if (c is null || !double.IsFinite(c.Station) || c.Station < points[0].Station || c.Station > points[^1].Station)
                    throw new InvalidOperationException($"Khống chế '{c?.Name}' tại {c?.Station} m nằm ngoài đường đỏ.");
                try { CheckControl(points, c, fg.ElevationAt(c.Station), v.ElevationTolerance); }
                catch (Exception e) { throw new InvalidOperationException($"Khống chế '{c.Name}' tại {c.Station} m: {e.Message}", e); }
            }
            tr.Commit();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"{(create ? "Dựng" : "Kiểm tra")} trắc dọc '{r?.Code}': {ex.Message}", ex);
        }
    }

    private static ObjectId Style(string name, Func<string, ObjectId> lookup, string role)
    {
        try
        {
            ObjectId id = lookup(name);
            if (!id.IsNull && id.IsValid && !id.IsErased) return id;
        }
        catch (Exception e) { throw new InvalidOperationException($"Không đọc được kiểu {role} '{name}': {e.Message}", e); }
        throw new InvalidOperationException($"Thiếu kiểu {role} '{name}'.");
    }

    private static ObjectId Resolve<T>(Transaction tr, ObjectIdCollection ids, string name, bool create) where T : CD.Entity
    {
        ObjectId result = ObjectId.Null;
        foreach (ObjectId id in ids)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not T item ||
                !name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (create || !result.IsNull) throw new InvalidOperationException($"Trùng {typeof(T).Name} '{name}', không ghi đè.");
            result = id;
        }
        if (!create && result.IsNull) throw new InvalidOperationException($"Thiếu {typeof(T).Name} '{name}' trên tim đã chọn.");
        return result;
    }

    private static void Draw(Profile fg, GradePoint[] points)
    {
        foreach (var p in points)
        {
            try { fg.PVIs.AddPVI(p.Station, p.Z); }
            catch (Exception e) { throw new InvalidOperationException($"Không thêm được PVI tại {p.Station} m: {e.Message}", e); }
        }
        // Chỉ gắn parabol sau khi đã có tiếp tuyến hai phía. Không tự rút ngắn cong hoặc dịch PVI.
        for (int i = 1; i < points.Length - 1; i++)
        {
            var p = points[i];
            if (p.Length == 0) continue;
            try { fg.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(fg.PVIs[i], p.Length); }
            catch (Exception e) { throw new InvalidOperationException($"Không dựng được cong tại {p.Station} m, L={p.Length} m: {e.Message}", e); }
        }
    }

    private static void Configure(ProfileView view, ProfileViewBandSetStyle bands, ProfileViewSpec v,
        ObjectId eg, ObjectId fg, bool write)
    {
        int visible = 0;
        foreach (CD.ProfileOverride item in view.GraphOverrides)
        {
            bool show = item.ProfileId == eg || item.ProfileId == fg;
            if (write)
            {
                item.Draw = show;
                if (show && item.UseOverrideStyle) item.UseOverrideStyle = false;
            }
            if (item.Draw != show || (show && item.UseOverrideStyle))
                throw new InvalidOperationException($"Sai hiển thị đường '{item.ProfileName}' trên khung {v.Name}.");
            if (show) visible++;
        }
        if (visible != 2) throw new InvalidOperationException("Khung thiếu đường tự nhiên hoặc đường đỏ.");

        int data = 0;
        void Bind(CD.ProfileViewBandItemCollection rows, ProfileViewBandSetItemCollection expected, string side)
        {
            if (rows.Count != expected.Count) throw new InvalidOperationException($"Sai số hàng bảng {side} so với '{v.BandSet}'.");
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                string at = $"Bảng {side}, hàng {i + 1}";
                if (row.BandType != expected[i].BandType || row.BandStyleId != expected[i].BandStyleId ||
                    row.ShowLabels != expected[i].ShowLabels)
                    throw new InvalidOperationException($"{at}: sai kiểu hoặc trạng thái nhãn.");
                if (row.BandType == BandType.VerticalGeometry)
                {
                    if (write) row.Profile1Id = fg;
                    if (row.Profile1Id != fg) throw new InvalidOperationException($"{at}: sai nguồn hình học đứng.");
                }
                else if (row.BandType == BandType.ProfileData)
                {
                    if (data >= v.DataBands.Length) throw new InvalidOperationException($"{at}: thiếu View.DataBands[{data}].");
                    string pair = v.DataBands[data++];
                    var first = pair[0] == 'E' ? eg : fg;
                    var second = pair[3] == 'E' ? eg : fg;
                    if (write) { row.Profile1Id = first; row.Profile2Id = second; }
                    if (row.Profile1Id != first || row.Profile2Id != second)
                        throw new InvalidOperationException($"{at}: sai cặp nguồn {pair}.");
                }
                else if (row.BandType != BandType.HorizontalGeometry)
                    throw new InvalidOperationException($"{at}: chưa hỗ trợ nguồn {row.BandType}.");
            }
        }
        var top = view.Bands.GetTopBandItems();
        var bottom = view.Bands.GetBottomBandItems();
        Bind(top, bands.GetTopBandSetItems(), "trên");
        Bind(bottom, bands.GetBottomBandSetItems(), "dưới");
        if (data != v.DataBands.Length) throw new InvalidOperationException($"View.DataBands cần đúng {data} cặp nguồn.");
        if (write && top.Count != 0) view.Bands.SetTopBandItems(top);
        if (write && bottom.Count != 0) view.Bands.SetBottomBandItems(bottom);
    }

    private static void CheckGeometry(CD.Alignment axis, CD.TinSurface tin, Profile eg, Profile fg, ProfileView view,
        ProfileViewSpec v, GradePoint[] points)
    {
        double ds = v.PositionTolerance, dz = v.ElevationTolerance;
        Near(view.Location.X, v.X!.Value, ds, "X khung");
        Near(view.Location.Y, v.Y!.Value, ds, "Y khung");
        Near(view.Location.Z, 0, ds, "Z điểm chèn khung");
        Near(view.StationStart, points[0].Station, ds, "Đầu khung");
        Near(view.StationEnd, points[^1].Station, ds, "Cuối khung");
        Near(eg.Offset, 0, ds, "Độ lệch đường tự nhiên so với tim");
        foreach (var profile in new[] { eg, fg })
        {
            Near(profile.StartingStation, points[0].Station, ds, $"Đầu {profile.Name}");
            Near(profile.EndingStation, points[^1].Station, ds, $"Cuối {profile.Name}");
            if (!double.IsFinite(view.ElevationMin) || !double.IsFinite(view.ElevationMax) ||
                profile.ElevationMin < view.ElevationMin - dz || profile.ElevationMax > view.ElevationMax + dz)
                throw new InvalidOperationException($"Khung không bao đủ cao độ '{profile.Name}'.");
        }
        CheckPvis(fg, points, v);
        foreach (double s in Stations(points, v.CheckStations))
        {
            try
            {
                CheckElevation(points, s, fg.ElevationAt(s), dz);
                double x = 0, y = 0;
                axis.PointLocation(s, 0, ref x, ref y);
                Near(eg.ElevationAt(s), tin.FindElevationAtXY(x, y), dz, "Cao độ tự nhiên so với TIN");
            }
            catch (Exception e) { throw new InvalidOperationException($"Lý trình {s} m: {e.Message}", e); }
        }
    }

    private static void CheckPvis(Profile fg, GradePoint[] points, ProfileViewSpec v)
    {
        if (fg.PVIs.Count != points.Length || fg.Entities.Count != points.Length - 1 + points.Count(p => p.Length > 0))
            throw new InvalidOperationException("Sai số PVI, tiếp tuyến hoặc cong đứng của đường đỏ.");
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            var pvi = fg.PVIs[i];
            Near(pvi.RawStation, p.Station, v.PositionTolerance, $"Lý trình PVI {i + 1}");
            Near(pvi.Elevation, p.Z, v.ElevationTolerance, $"Cao độ đỉnh PVI {p.Station} m");
            if (p.Length > 0)
            {
                var curve = pvi.VerticalCurve;
                if (curve is null || curve.EntityType != CD.ProfileEntityType.ParabolaSymmetric)
                    throw new InvalidOperationException($"Thiếu parabol đối xứng tại {p.Station} m.");
                Near(curve.Length, p.Length, v.PositionTolerance, $"Chiều dài cong tại {p.Station} m");
                Near(curve.StartStation, p.Station - p.Length / 2, v.PositionTolerance, $"Đầu cong tại {p.Station} m");
                Near(curve.EndStation, p.Station + p.Length / 2, v.PositionTolerance, $"Cuối cong tại {p.Station} m");
            }
            if (i == 0) continue;
            var a = points[i - 1];
            double from = a.Station + a.Length / 2, to = p.Station - p.Length / 2;
            CheckGrade(a, p, fg.GradeAt(from + (to - from) / 2), v.GradeTolerancePercent);
        }
    }
}
