using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using C = Autodesk.Civil.DatabaseServices;
using BandStyle = Autodesk.Civil.DatabaseServices.Styles.SectionViewBandSetStyle;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static partial class ModelStage
{
    private static void Sections(Transaction tr, ModelSpec m, ObjectId groupId, C.Alignment axis, C.TinSurface eg,
        C.Profile profile, C.Corridor road, BankPoint[] samples, StyleIds styles, bool create)
    {
        if (create) groupId = C.SampleLineGroup.Create(m.SampleGroup, axis.ObjectId);
        var group = Read<C.SampleLineGroup>(tr, groupId, m.SampleGroup, create);
        if (create)
        {
            group.DefaultSamplineStyleId = styles.Line;
            group.DefaultSamplineLabelStyleId = styles.Label;
            for (int i = 0; i < samples.Length; i++)
            {
                double s = samples[i].Station;
                var ends = new Point2dCollection(new[] { XY(axis, s, -m.LeftSwath), XY(axis, s, m.RightSwath) });
                var id = C.SampleLine.Create($"{m.SampleGroup}-{i + 1}", groupId, ends);
                var line = Read<C.SampleLine>(tr, id, $"Cọc {s} m", true);
                line.StyleId = styles.Line;
                line.LockToStation = true;
            }
            if (group.GetAvailableSampleLineLabelGroupIds().Count == 0)
                C.SampleLineLabelGroup.Create(groupId, styles.Label);
        }
        if (group.ParentAlignmentId != axis.ObjectId || group.DefaultSamplineStyleId != styles.Line
            || group.DefaultSamplineLabelStyleId != styles.Label || !group.GetAvailableSampleLineLabelGroupIds()
                .Cast<ObjectId>().Any(id => Read<C.SampleLineLabelGroup>(tr, id, "Nhãn cọc").StyleId == styles.Label))
            throw new InvalidOperationException($"Sai tim, style hoặc nhãn cọc của {m.SampleGroup}.");
        var topId = road.CorridorSurfaces[m.TopSurface].SurfaceId;
        var datumId = road.CorridorSurfaces[m.DatumSurface].SurfaceId;
        var sources = Sources(group, eg.ObjectId, road.ObjectId, topId, datumId, styles, create);
        var lines = group.GetSampleLineIds().Cast<ObjectId>().Select(id => Read<C.SampleLine>(tr, id, m.SampleGroup))
            .OrderBy(l => l.Station).ToArray();
        if (lines.Length != samples.Length)
            throw new InvalidOperationException($"Nhóm {m.SampleGroup} có {lines.Length}/{samples.Length} cọc.");
        var template = Read<BandStyle>(tr, styles.Bands, m.BandSetStyle);
        for (int i = 0; i < lines.Length; i++)
        {
            var p = samples[i];
            try
            {
                var line = lines[i];
                CheckSample(m, axis, p, line, groupId, styles.Line);
                var sections = Sampled(tr, line, sources, p, m, road.ObjectId, profile);
                var location = new Point3d(m.ViewX!.Value, m.ViewY!.Value - i * m.ViewSpacing, 0);
                View(tr, line, location, template, sections, styles, create, m);
            }
            catch (System.Exception ex) { throw new InvalidOperationException($"Cọc {p.Station} m: {ex.Message}", ex); }
        }
    }

    // Thứ tự cố định: EG, Top, Datum, Corridor. Đối chiếu ID nguồn trong chính DWG đang đọc.
    private static C.SectionSource[] Sources(C.SampleLineGroup group, ObjectId eg, ObjectId road, ObjectId top,
        ObjectId datum, StyleIds styles, bool create)
    {
        var sources = group.GetSectionSources().Cast<C.SectionSource>().ToArray();
        C.SectionSource Need(ObjectId id, C.SectionSourceType kind, ObjectId style, string name)
        {
            var matches = sources.Where(s => s.SourceType == kind && s.SourceId == id).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException($"Thiếu hoặc trùng nguồn cắt {name}.");
            var src = matches[0];
            if (create)
            {
                src.IsSampled = true;
                src.UpdateMode = C.SectionUpdateType.Dynamic;
                src.StyleId = style;
            }
            if (!src.IsSampled || src.UpdateMode != C.SectionUpdateType.Dynamic || src.StyleId != style)
                throw new InvalidOperationException($"Nguồn {name} chưa lấy mẫu động hoặc sai style.");
            return src;
        }
        return [Need(eg, C.SectionSourceType.TinSurface, styles.EG, "EG"),
            Need(top, C.SectionSourceType.CorridorSurface, styles.Top, "Top"),
            Need(datum, C.SectionSourceType.CorridorSurface, styles.Datum, "Datum"),
            Need(road, C.SectionSourceType.Corridor, styles.Codes, "Corridor")];
    }

    private static void CheckSample(ModelSpec m, C.Alignment axis, BankPoint p, C.SampleLine line, ObjectId group, ObjectId style)
    {
        if (!Same(line.Station, p.Station) || line.GroupId != group || ((C.Entity)line).StyleId != style || !line.LockToStation)
            throw new InvalidOperationException("Sai lý trình, nhóm, khóa hoặc style cọc.");
        var pts = line.Vertices.Cast<C.SampleLineVertex>().Select(v => new Point2d(v.Location.X, v.Location.Y)).ToArray();
        if (pts.Length < 2 || !(pts[0].GetDistanceTo(XY(axis, p.Station, -m.LeftSwath)) <= m.XYTolerance)
            || !(pts[^1].GetDistanceTo(XY(axis, p.Station, m.RightSwath)) <= m.XYTolerance))
            throw new InvalidOperationException("Hai đầu cọc không đúng phạm vi lấy mẫu.");
    }

    private static C.Section[] Sampled(Transaction tr, C.SampleLine line, C.SectionSource[] sources,
        BankPoint p, ModelSpec m, ObjectId road, C.Profile profile)
    {
        var sections = line.GetSectionIds().Cast<ObjectId>().Select(id => Read<C.Section>(tr, id, line.Name)).ToArray();
        var result = new C.Section[sources.Length];
        for (int i = 0; i < sources.Length; i++)
        {
            var src = sources[i];
            var matched = sections.Where(s => s.SourceType == src.SourceType && (s.SourceId == src.SourceId ||
                (s.SourceType == C.SectionSourceType.CorridorSurface && s.CorridorSurfaceId == src.SourceId))).ToArray();
            if (matched.Length != 1) throw new InvalidOperationException($"Thiếu hoặc trùng Section của {src.SourceName}.");
            var section = result[i] = matched[0];
            if (section.SampleLineId != line.ObjectId || !Same(section.Station, p.Station)
                || section.UpdateMode != C.SectionUpdateType.Dynamic || section.StyleId != src.StyleId)
                throw new InvalidOperationException($"Sai liên kết hoặc style Section của {src.SourceName}.");
            if (section is C.CorridorSection cs)
            {
                if (cs.GetCorridor() != road) throw new InvalidOperationException("Sai nguồn CorridorSection.");
                ModelRules.CheckCodes(m, p.Station, cs.GetLinkCodes(), cs.GetShapeCodes());
                continue;
            }
            if (src.SourceType == C.SectionSourceType.Corridor) throw new InvalidOperationException("Thiếu CorridorSection.");
            var pts = section.SectionPoints.Cast<C.SectionPoint>().Select(pt => pt.Location).OrderBy(pt => pt.X).ToArray();
            if (pts.Length < 2 || pts.Any(pt => !double.IsFinite(pt.X) || !double.IsFinite(pt.Y))
                || pts[0].X > -p.LeftWidth + m.WidthTolerance || pts[^1].X < p.RightWidth - m.WidthTolerance)
                throw new InvalidOperationException($"Mặt cắt {src.SourceName} không phủ hai mép.");
            if (i == 1)
            {
                double z = profile.ElevationAt(p.Station);
                if (!pts.Any(q => Math.Abs(q.X) <= m.XYTolerance && Math.Abs(q.Y - z) <= m.ElevationTolerance))
                    throw new InvalidOperationException("Thiếu điểm tim Top đúng cao độ trong Section.");
                foreach (bool left in new[] { true, false })
                {
                    double offset = left ? -p.LeftWidth : p.RightWidth;
                    var edge = pts.MinBy(q => Math.Abs(q.X - offset));
                    ModelRules.CheckEdge(m, p, left, z, edge.X, edge.Y);
                }
            }
        }
        return result;
    }

    private static void View(Transaction tr, C.SampleLine line, Point3d location, BandStyle template,
        C.Section[] sections, StyleIds styles, bool create, ModelSpec m)
    {
        if (create)
        {
            var id = C.SectionView.Create($"TN-{line.Name}", line.ObjectId, location);
            var created = Read<C.SectionView>(tr, id, line.Name, true);
            created.StyleId = styles.View;
            created.Bands.ImportBandSetStyle(styles.Bands);
            foreach (C.SectionOverride row in created.GraphOverrides)
            {
                if (!sections.Any(s => s.ObjectId == row.SectionId)) continue;
                row.UseOverrideStyle = false;
                row.Draw = true;
            }
            BindBands(created, template, sections[0].ObjectId, sections[1].ObjectId, true);
        }
        var ids = line.GetSectionViewIds();
        if (ids.Count != 1) throw new InvalidOperationException("Cần đúng một khung ngang cho mỗi cọc.");
        var view = Read<C.SectionView>(tr, ids[0], line.Name);
        if (view.SampleLineId != line.ObjectId || ((C.Entity)view).StyleId != styles.View
            || !(view.Location.DistanceTo(location) <= m.XYTolerance))
            throw new InvalidOperationException("Sai vị trí, cọc hoặc style khung ngang.");
        var visible = view.GraphOverrides.Cast<C.SectionOverride>().Where(o => o.Draw && !o.UseOverrideStyle)
            .Select(o => o.SectionId).ToHashSet();
        if (sections.Any(s => !visible.Contains(s.ObjectId)))
            throw new InvalidOperationException("Khung ngang không hiện đủ EG, Top, Datum, Corridor đúng style.");
        BindBands(view, template, sections[0].ObjectId, sections[1].ObjectId, false);
    }

    private static void BindBands(C.SectionView view, BandStyle template, ObjectId eg, ObjectId top, bool write)
    {
        var bands = view.Bands;
        int total = 0;
        foreach (bool bottom in new[] { false, true })
        {
            var expected = bottom ? template.GetBottomBandSetItems() : template.GetTopBandSetItems();
            var items = bottom ? bands.GetBottomBandItems() : bands.GetTopBandItems();
            if (items.Count != expected.Count) throw new InvalidOperationException("Sai số hàng bảng ngang.");
            total += items.Count;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (write)
                {
                    item.Section1Id = eg;
                    item.Section2Id = top;
                    item.ShowLabels = expected[i].ShowLabels;
                }
                else if (item.Section1Id != eg || item.Section2Id != top || item.BandStyleId != expected[i].BandStyleId
                    || item.ShowLabels != expected[i].ShowLabels)
                    throw new InvalidOperationException($"Sai mẫu hoặc liên kết EG/Top ở hàng {i + 1}.");
            }
            if (!write || items.Count == 0) continue;
            if (bottom) bands.SetBottomBandItems(items);
            else bands.SetTopBandItems(items);
        }
        if (total == 0) throw new InvalidOperationException("Bộ bảng ngang không có hàng dữ liệu.");
    }
}
