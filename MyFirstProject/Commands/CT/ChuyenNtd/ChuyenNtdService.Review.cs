using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using CD = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class NtdDrawing
{
    private void Review(SurveyStyles spec)
    {
        var al = Open<Alignment>(_civil.GetAlignmentIds().Cast<ObjectId>().Single());
        var pf = Open<Profile>(al.GetProfileIds().Cast<ObjectId>().Single());
        var tin = Open<TinSurface>(_civil.GetSurfaceIds().Cast<ObjectId>().Single());
        var group = Open<SampleLineGroup>(al.GetSampleLineGroupIds().Cast<ObjectId>().Single());
        var ids = _space.Cast<ObjectId>().ToArray();
        var view = Open<ProfileView>(ids.Single(id => id.ObjectClass.DxfName == "AECC_PROFILE_VIEW"));
        Require(al.Name == _data.Name && al.StyleName == spec.Axis && pf.StyleName == spec.Profile &&
            view.StyleName == spec.ProfileView && tin.StyleName == spec.Ground && !tin.IsOutOfDate,
            "Sai tên, style hoặc TIN chưa cập nhật sau khi mở lại.");
        var bands = view.Bands.GetBottomBandItems();
        Require(bands.Count == spec.LongBands.Length, "Thiếu hàng bảng trắc dọc.");
        for (int i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            Require(StyleName(band.BandStyleId) == spec.LongBands[i] && band.ShowLabels &&
                (i == 4 || band.Profile1Id == pf.ObjectId && band.Profile2Id == pf.ObjectId && band.DataSourceId == group.ObjectId),
                $"Kiểm tra nhãn và nguồn hàng trắc dọc {i + 1}.");
        }
        CheckBandLabels(SectionalDataBandLabelGroup.GetAvailableLabelGroupIds(view.ObjectId), 4, "trắc dọc");
        CheckBandLabels(HorizontalGeometryBandLabelGroup.GetAvailableLabelGroupIds(view.ObjectId), 1, "sơ họa");
        CheckElevations(al, pf, tin);
        var labels = Open<SampleLineLabelGroup>(SampleLineLabelGroup.GetAvailableLabelGroupIds(group.ObjectId).Cast<ObjectId>().Single());
        var expected = _data.Sections.ToDictionary(r => r.Name);
        Require(labels.StyleName == spec.SampleLabel && labels.SubEntityCount == expected.Count &&
            group.GetSampleLineIds().Count == expected.Count, "Sai số cọc hoặc thiếu nhãn Civil.");
        foreach (var id in ids.Where(o => o.ObjectClass.DxfName == "AECC_GRAPH_SECTION_VIEW"))
        {
            var sv = Open<SectionView>(id);
            var line = Open<SampleLine>(sv.SampleLineId);
            if (!expected.Remove(line.Name, out var row)) throw new InvalidDataException($"Cọc lạ/trùng: {line.Name}");
            CheckSection(spec, al, sv, line, row);
        }
        Require(expected.Count == 0, "Thiếu khung trắc ngang: " + string.Join(", ", expected.Keys.Take(5)));
    }

    private void CheckBandLabels(ObjectIdCollection ids, int count, string location)
    {
        Require(ids.Count == count, $"Thiếu nhóm nhãn bảng {location}: {ids.Count}/{count}.");
        foreach (ObjectId id in ids)
        {
            var group = Open<CD.LabelGroup>(id);
            Require(group.SubEntityCount > 0, $"Hàng bảng {location} không phát sinh nhãn ({id.Handle}).");
        }
    }

    private void CheckElevations(Alignment al, Profile pf, TinSurface tin)
    {
        Require(pf.PVIs.Count == _data.Profile.Length && Math.Abs(al.Length - _data.Profile[^1][0]) <= .001,
            "Lệch số PVI hoặc chiều dài tim.");
        int i = 0;
        foreach (ProfilePVI p in pf.PVIs)
        {
            double x = 0, y = 0;
            al.PointLocation(p.RawStation, 0, ref x, ref y);
            var v = _data.Profile[i];
            Require(Math.Abs(p.RawStation - v[0]) <= .001 && Math.Abs(p.Elevation - v[1]) <= .001 &&
                new Point2d(x, y).GetDistanceTo(XY(_data.Centers[i])) <= .001, $"Lệch tim hoặc PVI tại {v[0]} m.");
            i++;
        }
        foreach (var pt in _data.Points)
        {
            double z;
            try { z = tin.FindElevationAtXY(pt[0], pt[1]); }
            catch (Exception ex) { throw new InvalidDataException($"Điểm ngoài TIN: {pt[0]:F3}, {pt[1]:F3}.", ex); }
            Require(Math.Abs(z - pt[2]) <= .001, $"Lệch cao độ TIN tại {pt[0]:F3}, {pt[1]:F3}.");
        }
    }

    private void CheckSection(SurveyStyles spec, Alignment al, SectionView sv, SampleLine line, NtdSection row)
    {
        var section = Open<CD.Section>(line.GetSectionIds().Cast<ObjectId>().Single());
        Require(line.StyleName == spec.Sample && sv.StyleName == spec.SectionView && section.StyleName == spec.Section &&
            Math.Abs(line.Station - row.Station) <= .001, "Sai style hoặc lý trình: " + row.Name);
        var guideId = SectionGradeBreakLabelGroup.GetAvailableLabelGroupIds(sv.ObjectId, section.ObjectId).Cast<ObjectId>().Single();
        var guide = Open<SectionGradeBreakLabelGroup>(guideId);
        Require(guide.StyleName == spec.Guide && guide.SubEntityCount > 0, "Sai hoặc thiếu đường gióng: " + row.Name);
        CheckBandLabels(SectionDataBandLabelGroup.GetAvailableLabelGroupIds(sv.ObjectId), 2, row.Name);
        var bands = sv.Bands.GetBottomBandItems();
        Require(bands.Count == spec.CrossBands.Length, "Thiếu hàng trắc ngang: " + row.Name);
        for (int i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            Require(band.ShowLabels && band.Section1Id == section.ObjectId && band.Section2Id == section.ObjectId &&
                StyleName(band.BandStyleId) == spec.CrossBands[i], $"Sai bảng ngang tại {row.Name}, hàng {i + 1}.");
        }
        double x = 0, y = 0;
        al.PointLocation(Math.Min(row.Station, al.EndingStation), 0, ref x, ref y);
        var start = XY(row.Points[0]);
        double left = start.GetDistanceTo(new Point2d(x, y));
        var vertices = section.SectionPoints.Cast<SectionPoint>().Select(p => p.Location).OrderBy(p => p.X).ToArray();
        int k = 0;
        foreach (var p in row.Points)
        {
            double offset = start.GetDistanceTo(XY(p)) - left;
            while (k < vertices.Length && vertices[k].X < offset - .002) k++;
            int j = k;
            while (j < vertices.Length && vertices[j].X <= offset + .002 && Math.Abs(vertices[j].Y - p[2]) > .001) j++;
            Require(j < vertices.Length && Math.Abs(vertices[j].X - offset) <= .002 && Math.Abs(vertices[j].Y - p[2]) <= .001,
                $"Thiếu hoặc lệch điểm ngang {row.Name}, offset {offset:F3} m.");
            k = j + 1;
        }
    }
}
