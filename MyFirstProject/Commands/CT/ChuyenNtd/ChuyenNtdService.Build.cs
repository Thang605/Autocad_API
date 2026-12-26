using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using Autodesk.Civil.DatabaseServices;
using CD = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class NtdDrawing
{
    private void Build(SurveyStyles spec)
    {
        Require(_civil.GetAlignmentIds().Count == 0 && _civil.GetSurfaceIds().Count == 0 &&
            _civil.CogoPoints.Count == 0 && _civil.CorridorCollection.Count == 0 &&
            _space.Cast<ObjectId>().All(id => tr.GetObject(id, OpenMode.ForRead) is Site),
            "Bản sao còn dữ liệu minh họa. Không trộn với tuyến mới.");
        Standards();
        var al = CreateAxis(spec);
        var pf = CreateGroundProfile(al, spec);
        var surface = CreateTerrain(spec);
        var group = CreateLines(al, surface, spec);
        double x = _data.Axis.Min(p => p[0]);
        double zRange = _data.Profile.Max(p => p[1]) - _data.Profile.Min(p => p[1]);
        double y = _data.Points.Min(p => p[1]) - Math.Max(450, 200 + 10 * zRange);
        DrawProfile(al, pf, group, spec, x, y);
        DrawSections(group, spec, x, y);
        Note($"BÌNH ĐỒ   /   {_data.Name}   /   CỌC KHẢO SÁT", x, _data.Points.Min(p => p[1]) - 70, 3.5);
        Note($"ĐỊA HÌNH TỰ NHIÊN   /   {_data.Name}   /   NTD 3.5", x, y - 114, 3.5);
        string origin = _local ? "HỆ CỤC BỘ • không dùng định vị" :
            _data.CadVertices != null ? "Tim theo DWG khảo sát" : _data.CadInfo != null ? "Gốc và phương từ DWG, góc theo NTD" : "Định vị theo điểm đầu và phương vị nhập";
        Note($"{origin} • Mét • TIN nội suy giữa các mặt cắt, không thay số đo.", x, y - 121, 2);
        db.UpdateExt(true);
    }

    private Alignment CreateAxis(SurveyStyles spec)
    {
        if (_data.CadVertices is { } vertices && vertices.Any(v => v.Radius > 0))
        {
            var plan = RoadCurves.Evaluate(vertices, new());
            var created = Open<Alignment>(RoadAlignmentWriter.Create(db, tr, plan, _data.Name, Layer("NTD-TIM", 2),
                _civil.Styles.AlignmentStyles[spec.Axis], _civil.Styles.LabelSetStyles.AlignmentLabelSetStyles[NoLabels]));
            created.ReferencePointStation = 0;
            Require(Math.Abs(created.EndingStation - _data.Profile[^1][0]) < .001, "Chiều dài cong khác NTD.");
            return created;
        }
        using var poly = new Polyline();
        poly.SetDatabaseDefaults(db);
        foreach (var vertex in _data.Axis) poly.AddVertexAt(poly.NumberOfVertices, XY(vertex), 0, 0, 0);
        var id = _space.AppendEntity(poly);
        tr.AddNewlyCreatedDBObject(poly, true);
        var options = new PolylineOptions { PlineId = id, EraseExistingEntities = true, AddCurvesBetweenTangents = false };
        var axis = Open<Alignment>(Alignment.Create(_civil, options, _data.Name, ObjectId.Null, Layer("NTD-TIM", 2),
            _civil.Styles.AlignmentStyles[spec.Axis], _civil.Styles.LabelSetStyles.AlignmentLabelSetStyles[NoLabels]));
        axis.ReferencePointStation = 0;
        Require(Math.Abs(axis.EndingStation - _data.Profile[^1][0]) < .001, "Chiều dài tim khác NTD.");
        return axis;
    }

    private Profile CreateGroundProfile(Alignment al, SurveyStyles spec)
    {
        var profile = Open<Profile>(Profile.CreateByLayout("TN-" + _data.Name, al.ObjectId, Layer("NTD-DOC", 3),
            _civil.Styles.ProfileStyles[spec.Profile], _civil.Styles.LabelSetStyles.ProfileLabelSetStyles[NoLabels]));
        var pvis = profile.PVIs;
        foreach (var p in _data.Profile) pvis.AddPVI(Math.Min(al.EndingStation, p[0]), p[1]);
        return profile;
    }

    private TinSurface CreateTerrain(SurveyStyles spec)
    {
        var terrain = Open<TinSurface>(TinSurface.Create("TN-" + _data.Name, _civil.Styles.SurfaceStyles[spec.Ground]));
        terrain.LayerId = Layer("NTD-TIN", 3);
        using var points = new Point3dCollection(_data.Points.Select(Pt).ToArray());
        terrain.AddVertices(points);
        foreach (var row in _data.Sections)
        {
            using var section = new Point3dCollection(row.Points.Select(Pt).ToArray());
            terrain.BreaklinesDefinition.AddStandardBreaklines(section, 1, 0, 0, 0);
        }
        using var center = new Point3dCollection(_data.Centers.Select((p, i) => new Point3d(p[0], p[1], _data.Profile[i][1])).ToArray());
        terrain.BreaklinesDefinition.AddStandardBreaklines(center, 1, 0, 0, 0);
        var boundary = new Point2dCollection(_data.Boundary.Select(XY).ToArray());
        terrain.BoundariesDefinition.AddBoundaries(boundary, 1, SurfaceBoundaryType.Outer, true);
        terrain.Rebuild();
        return terrain;
    }

    private SampleLineGroup CreateLines(Alignment al, TinSurface terrain, SurveyStyles spec)
    {
        var group = Open<SampleLineGroup>(SampleLineGroup.Create("NTD-" + _data.Name, al.ObjectId));
        var layer = Layer("NTD-COC", 4);
        var style = _civil.Styles.SampleLineStyles[spec.Sample];
        foreach (var row in _data.Sections)
        {
            var ends = new Point2dCollection(new[] { XY(row.Points[0]), XY(row.Points[^1]) });
            var line = Open<SampleLine>(SampleLine.Create(row.Name, group.ObjectId, ends));
            line.StyleId = style;
            line.LayerId = layer;
        }
        SampleLineLabelGroup.Create(group.ObjectId, _civil.Styles.LabelStyles.SampleLineLabelStyles.LabelStyles[spec.SampleLabel]);
        foreach (SectionSource src in group.GetSectionSources())
        {
            if (src.SourceId != terrain.ObjectId) continue;
            src.IsSampled = true;
            src.StyleId = _civil.Styles.SectionStyles[spec.Section];
            return group;
        }
        throw new InvalidDataException("Không lấy được nguồn mặt cắt từ TIN.");
    }

    private void DrawProfile(Alignment al, Profile pf, SampleLineGroup group, SurveyStyles spec, double x, double y)
    {
        var id = ProfileView.Create(al.ObjectId, new Point3d(x, y, 0), "TD-" + _data.Name,
            _civil.Styles.ProfileViewBandSetStyles[LongSet], _civil.Styles.ProfileViewStyles[spec.ProfileView]);
        var pv = Open<ProfileView>(id);
        var bands = pv.Bands.GetBottomBandItems();
        for (int i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            if (i < 4)
            {
                band.Profile1Id = pf.ObjectId;
                band.Profile2Id = pf.ObjectId;
                band.DataSourceId = group.ObjectId;
            }
            band.ShowLabels = true;
            band.Gap = 0;
        }
        pv.Bands.SetBottomBandItems(bands);
        // Civil treats a layout profile as FG. Remove only its newly generated engineering labels.
        foreach (var lid in _space.Cast<ObjectId>().Where(o => o.ObjectClass.DxfName.StartsWith("AECC_VALIGNMENT_") &&
            o.ObjectClass.DxfName.EndsWith("_LABEL_GROUP")).ToArray())
        {
            var label = Open<CD.LabelGroup>(lid);
            if (label.FeatureId == pf.ObjectId && label.ViewId == id && label.StyleName == "Standard") label.Erase();
        }
    }

    /// <summary>Tạo nhóm trắc ngang Civil 3D theo mẫu khảo sát, liên kết bảng vào mặt cắt của từng cọc.</summary>
    private void DrawSections(SampleLineGroup group, SurveyStyles spec, double x, double y)
    {
        var st = _civil.Styles;
        var viewStyle = st.SectionViewStyles[spec.SectionView];
        var set = st.SectionViewBandSetStyles[CrossSet];
        var guide = st.LabelStyles.SectionLabelStyles.GradeBreakLabelStyles[spec.Guide];
        Note($"TRẮC NGANG   /   {_data.Name}   /   {_data.Sections.Length} MẶT CẮT", x - 25, y - 156, 3.5);
        const double sectionAreaOffset = 300;
        var anchor = new Point3d(x, y - sectionAreaOffset, 0);
        var sources = group.GetSampleLineIds().Cast<ObjectId>().Select(Open<SampleLine>).ToArray();
        using var range = new SectionViewGroupCreationRangeOptions(group.ObjectId);
        var placement = new SectionViewGroupCreationPlacementOptions();
        placement.UseDraftPlacement();
        using var display = new SectionDisplayOptionCollection(group.ObjectId);
        group.SectionViewGroups.Add(anchor, sources.Min(l => l.Station), sources.Max(l => l.Station),
            range, placement, display, viewStyle, set);
        Require(group.SectionViewGroups.Count == 1, "Không tạo được một nhóm khung trắc ngang.");
        var multiple = group.SectionViewGroups[0];
        var views = multiple.GetSectionViewIds().Cast<ObjectId>().ToArray();
        Require(views.Length == sources.Length, $"Đã tạo {views.Length}/{sources.Length} khung trắc ngang.");
        foreach (ObjectId id in views)
            ApplySurveySection(id, st.SectionStyles[spec.Section], viewStyle, guide);
        // Chỉ tác động đến nhãn vừa sinh thuộc nhóm khung mới trên bản sao.
        var created = views.ToHashSet();
        foreach (var id in _space.Cast<ObjectId>().Where(IsExtraSectionLabel).ToArray())
        {
            var label = Open<CD.LabelGroup>(id);
            if (created.Contains(label.ViewId)) label.Erase();
        }
    }

    // Chỉ sau khi mở lại, Civil mới có đủ kích thước khung, bảng và nhãn để xếp nhóm.
    private void ArrangeSurveyViews()
    {
        var axis = Open<Alignment>(_civil.GetAlignmentIds().Cast<ObjectId>().Single());
        var group = Open<SampleLineGroup>(axis.GetSampleLineGroupIds().Cast<ObjectId>().Single());
        Require(axis.Name == _data.Name && group.SectionViewGroups.Count == 1,
            "Không xác định được nhóm trắc ngang của tuyến vừa dựng.");
        var multiple = group.SectionViewGroups[0];
        Require(!multiple.IsIndividual && multiple.GetSectionViewIds().Count == _data.Sections.Length,
            "Nhóm không đủ khung để xếp trắc ngang.");
        multiple.PlotStyleId = _civil.Styles.GroupPlotStyles[SurveyPlot];
        multiple.UpdateLayout();
        db.UpdateExt(true);
    }

    /// <summary>Gán style, nguồn EG và đường gióng cho một khung mới trong nhóm.</summary>
    private void ApplySurveySection(ObjectId id, ObjectId sectionStyle, ObjectId viewStyle, ObjectId guide)
    {
        var sv = Open<SectionView>(id);
        var line = Open<SampleLine>(sv.SampleLineId);
        var section = Open<CD.Section>(line.GetSectionIds().Cast<ObjectId>().Single());
        section.StyleId = sectionStyle;
        sv.Name = $"TN-{_data.Name}-{line.Name}";
        sv.StyleId = viewStyle;

        var bands = sv.Bands.GetBottomBandItems();
        for (int i = 0; i < bands.Count; i++)
        {
            var b = bands[i];
            b.Section1Id = section.ObjectId;
            b.Section2Id = section.ObjectId;
            b.ShowLabels = true;
            b.Gap = 0;
            b.Weeding = 1;
        }
        sv.Bands.SetBottomBandItems(bands);
        var labels = SectionGradeBreakLabelGroup.GetAvailableLabelGroupIds(id, section.ObjectId);
        var guideId = labels.Count == 0 ? SectionGradeBreakLabelGroup.Create(id, section.ObjectId, guide) : labels[0];
        var label = Open<SectionGradeBreakLabelGroup>(guideId);
        label.StyleId = guide;
        label.Weeding = .1;
#pragma warning disable CS0618
        label.DefaultDimensionAnchorOption = DimensionAnchorOptionType.ViewBottom;
        label.DefaultDimensionAnchorValue = 0;
#pragma warning restore CS0618
        label.Layer = "C-ROAD-SCTN-TEXT";
    }

    // Chỉ ba loại nhãn Civil tự sinh ngoài bộ gióng và bảng khảo sát.
    private static bool IsExtraSectionLabel(ObjectId id) => id.ObjectClass.DxfName is
        "AECC_SECTION_OFFSET_LABEL_GROUP" or "AECC_SECTION_MINOR_OFFSET_LABEL_GROUP" or
        "AECC_SECTION_SEGMENT_LABEL_GROUP";

    private void Note(string value, double x, double y, double height)
    {
        using var t = new DBText();
        t.SetDatabaseDefaults(db);
        t.Layer = height > 2 ? "02_TEXT_TO" : "01_TEXT";
        t.TextStyleId = _text;
        t.Height = height;
        t.WidthFactor = .9;
        t.Position = new Point3d(x, y, 0);
        t.TextString = value;
        _space.AppendEntity(t);
        tr.AddNewlyCreatedDBObject(t, true);
    }
}
