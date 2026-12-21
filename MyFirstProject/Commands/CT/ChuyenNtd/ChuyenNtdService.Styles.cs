using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using CD = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed record SurveyStyles(string Axis, string Ground, string Profile, string ProfileView,
    string Sample, string SampleLabel, string Section, string SectionView, string Guide,
    string[] LongBands, string[] CrossBands);

internal sealed partial class NtdDrawing
{
    // The approved survey sets contain just the natural rows of the example's design tables.
    private const string LongSet = "TRẮC DỌC DO THI KHAO SAT";
    private const string CrossSet = "TRAC NGANG KHAO SAT 1-1000";
    private const string SurveyPlot = "A3 SECTION FIT ALL";
    private const string NoLabels = "_No Labels";

    private string StyleName(ObjectId id) => ((StyleBase)tr.GetObject(id, OpenMode.ForRead)).Name;

    private SurveyStyles ReadTemplate()
    {
        var ids = _space.Cast<ObjectId>().ToArray();
        T Unique<T>(IEnumerable<T> values, string name)
        {
            var found = values.Take(2).ToList();
            Require(found.Count == 1, $"Cần đúng một {name} trong mẫu giao thông. Không tự thay style.");
            return found[0];
        }
        var al = Open<Alignment>(Unique(_civil.GetAlignmentIds().Cast<ObjectId>(), "tim minh họa"));
        var group = Open<SampleLineGroup>(Unique(al.GetSampleLineGroupIds().Cast<ObjectId>(), "nhóm cọc"));
        var label = Open<SampleLineLabelGroup>(Unique(SampleLineLabelGroup.GetAvailableLabelGroupIds(group.ObjectId).Cast<ObjectId>(), "nhóm nhãn cọc"));
        var pv = Open<ProfileView>(Unique(ids.Where(id => id.ObjectClass.DxfName == "AECC_PROFILE_VIEW"), "khung trắc dọc"));
        var sv = Open<SectionView>(ids.FirstOrDefault(id => id.ObjectClass.DxfName == "AECC_GRAPH_SECTION_VIEW"));
        var line = Open<SampleLine>(sv.SampleLineId);
        var ground = Unique(_civil.GetSurfaceIds().Cast<ObjectId>().Select(Open<TinSurface>)
            .Where(t => t.Name.Equals("EG", StringComparison.OrdinalIgnoreCase)), "mặt EG");
        var profile = Unique(al.GetProfileIds().Cast<ObjectId>().Select(Open<Profile>)
            .Where(p => p.ProfileType.ToString() == "EG"), "trắc dọc tự nhiên EG");
        var section = Unique(line.GetSectionIds().Cast<ObjectId>().Where(id => id.ObjectClass.DxfName == "AECC_SECTION")
            .Select(Open<CD.Section>).Where(s => s.SourceName == ground.Name), "trắc ngang EG");
        var guide = Open<SectionGradeBreakLabelGroup>(Unique(SectionGradeBreakLabelGroup
            .GetAvailableLabelGroupIds(sv.ObjectId, section.ObjectId).Cast<ObjectId>(), "nhóm đường gióng EG"));
        var styles = _civil.Styles;
        Require(styles.GroupPlotStyles.Contains(SurveyPlot), $"Mẫu thiếu kiểu xếp trắc ngang {SurveyPlot}.");
        Require(styles.ProfileViewBandSetStyles.Contains(LongSet) && styles.SectionViewBandSetStyles.Contains(CrossSet),
            $"Mẫu thiếu bộ bảng khảo sát {LongSet} hoặc {CrossSet}.");
        var pset = Open<ProfileViewBandSetStyle>(styles.ProfileViewBandSetStyles[LongSet]).GetBottomBandSetItems();
        var sset = Open<SectionViewBandSetStyle>(styles.SectionViewBandSetStyles[CrossSet]).GetBottomBandSetItems();
        var longNames = Enumerable.Range(0, pset.Count).Select(i => StyleName(pset[i].BandStyleId)).ToArray();
        var crossNames = Enumerable.Range(0, sset.Count).Select(i => StyleName(sset[i].BandStyleId)).ToArray();
        var pb = pv.Bands.GetBottomBandItems();
        var sb = sv.Bands.GetBottomBandItems();
        Require(pset.Count == 5 && sset.Count == 2 && pb.Count >= 5 && sb.Count >= 2,
            "Mẫu không có đủ 5 hàng dọc và 2 hàng ngang khảo sát.");
        for (int i = 0; i < 5; i++)
        {
            var band = pb[pb.Count - 5 + i];
            Require(StyleName(band.BandStyleId) == longNames[i] && (i == 4 ||
                (band.DataSourceId == group.ObjectId && band.Profile2Id == profile.ObjectId)),
                $"Hàng trắc dọc {longNames[i]} không khớp mẫu hoặc sai nguồn EG.");
        }
        for (int i = 0; i < 2; i++)
        {
            var band = sb[sb.Count - 2 + i];
            Require(StyleName(band.BandStyleId) == crossNames[i] && band.Section1Id == section.ObjectId &&
                band.Section2Id == section.ObjectId, $"Hàng trắc ngang {crossNames[i]} không khớp EG mẫu.");
        }
        return new(al.StyleName, ground.StyleName, profile.StyleName, pv.StyleName, line.StyleName,
            label.StyleName, section.StyleName, sv.StyleName, guide.StyleName, longNames, crossNames);
    }
}
