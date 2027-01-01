using System;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;

namespace Civil3DCsharp;

partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
{
    private sealed record SharedTargets(ObjectIdCollection Alignments, ObjectIdCollection Profiles,
        ObjectIdCollection Surfaces);

    private static SharedTargets GetSharedTargets(Transaction tr, CorridorFormData input)
    {
        var shared = new SharedTargets(new(), new(), new());
        if (input.Regions.All(c => c.Existing)) return shared;

        shared.Alignments.Add(input.TargetId1);
        shared.Alignments.Add(input.TargetId2);
        foreach (ObjectId id in shared.Alignments)
        {
            var profiles = ((Alignment)tr.GetObject(id, OpenMode.ForRead)).GetProfileIds();
            if (profiles.Count > 0) shared.Profiles.Add(profiles[0]);
        }
        var saved = SurfaceHelpers.FindSurfaceByName(A.Db, tr, _savedSurfaceName);
        if (PersistentState.IsAlive(saved, A.Db) && AskReuse($"Dùng Surface '{_savedSurfaceName}'?"))
            shared.Surfaces.Add(saved);
        else
        {
            var options = new PromptEntityOptions("\nChọn Surface cho các Region mới <Enter: bỏ qua>: ") { AllowNone = true };
            options.SetRejectMessage("\nChỉ nhận Surface Civil 3D.");
            options.AddAllowedClass(typeof(CivSurface), false);
            var result = A.Ed.GetEntity(options);
            if (result.Status == PromptStatus.OK)
            {
                shared.Surfaces.Add(result.ObjectId);
                _savedSurfaceName = ((CivSurface)tr.GetObject(result.ObjectId, OpenMode.ForRead)).Name;
            }
            else if (result.Status != PromptStatus.None) throw new OperationCanceledException();
        }
        return shared;
    }

    private static bool AskReuse(string message)
    {
        var options = new PromptKeywordOptions("\n" + message) { AllowNone = true };
        options.Keywords.Add("Yes");
        options.Keywords.Add("No");
        options.Keywords.Default = "Yes";
        var result = A.Ed.GetKeywords(options);
        if (result.Status == PromptStatus.None) return true;
        if (result.Status != PromptStatus.OK) throw new OperationCanceledException();
        return result.StringResult == "Yes";
    }

    private static string Signature(SubassemblyTargetInfoCollection items) =>
        string.Join("|", Enumerable.Range(0, items.Count).Select(i =>
            $"{items[i].AssemblyGroupName}:{items[i].SubassemblyName}:{items[i].LogicalName}:{items[i].TargetType}"));

    private static TargetMappingConfiguration ConfigureTargets(CorridorFormData input,
        SubassemblyTargetInfoCollection sample, SharedTargets shared)
    {
        if (!Enumerable.Range(0, sample.Count).Any(i => sample[i].TargetType == SubassemblyLogicalNameType.Offset))
            throw new InvalidOperationException("Assembly không có Target Offset để gán Polyline biên 2D.");
        string signature = Signature(sample);
        bool onlyExisting = input.Regions.All(c => c.Existing);
        var saved = _savedTargetMapping;
        if (saved != null && PersistentState.IsAlive(saved.AssemblyId, A.Db) && saved.AssemblyId == input.AssemblyId &&
            saved.Signature == signature && (onlyExisting || !saved.Groups.Contains(2) || shared.Surfaces.Count > 0) &&
            (onlyExisting || !saved.Groups.Contains(1) || shared.Profiles.Count > 0) &&
            saved.Groups.Length == sample.Count && (onlyExisting || !saved.BoundaryOnly) &&
            AskReuse("Dùng lại các dòng Target đã cấu hình với Polyline riêng vừa chọn cho từng Region?"))
            return saved;

        var edges = new ObjectIdCollection(input.Regions.Select(c => c.PolylineId).ToArray());
        using var form = new SubassemblyTargetConfigForm(sample, shared.Alignments, shared.Profiles,
            shared.Surfaces, edges, perRegion: true, boundaryOnly: onlyExisting);
        if (Application.ShowModalDialog(form) != DialogResult.OK || !form.ConfigurationApplied)
            throw new OperationCanceledException();
        var rows = form.TargetConnections.OrderBy(c => c.SubassemblyIndex).ToArray();
        if (rows.Length != sample.Count || rows.Where((row, i) => row.SubassemblyIndex != i).Any())
            throw new InvalidOperationException("Không đủ dòng Target. Không áp dụng cấu hình.");
        return new(input.AssemblyId, signature, rows.Select(c => c.TargetGroupId).ToArray(),
            rows.Select(c => (int)c.TargetOption).ToArray(), onlyExisting);
    }

    private static SubassemblyTargetInfoCollection ReadTargets(BaselineRegion region,
        RegionChoice choice, TargetMappingConfiguration mapping)
    {
        var items = region.GetTargets();
        if (items.Count != mapping.Groups.Length || Signature(items) != mapping.Signature)
            throw new InvalidOperationException($"Danh sách Target khác cấu hình: {choice.Label}.");
        return items;
    }

    private static void ApplyRegionTargets(BaselineRegion region, RegionChoice choice,
        TargetMappingConfiguration mapping, SharedTargets shared)
    {
        var items = ReadTargets(region, choice, mapping);
        foreach (int index in RegionTargetPlan.Rows(mapping.Groups, choice.Existing))
        {
            ObjectIdCollection ids = mapping.Groups[index] switch
            {
                0 => shared.Alignments,
                1 => shared.Profiles,
                2 => shared.Surfaces,
                RegionTargetPlan.PolylineGroup => new ObjectIdCollection { choice.PolylineId },
                _ => throw new InvalidOperationException("Nhóm Target không hợp lệ.")
            };
            var target = items[index];
            if (ids.Count == 0)
                throw new InvalidOperationException($"Thiếu đối tượng cho Target {target.LogicalName} ở {choice.Label}. Hãy cấu hình lại Target.");
            target.TargetIds = ids;
            if (ids.Count > 1) target.TargetToOption = (SubassemblyTargetToOption)mapping.Options[index];
        }
        region.SetTargets(items);
    }

    private static void VerifyRegionTargets(BaselineRegion region, RegionChoice choice, TargetMappingConfiguration mapping)
    {
        var items = ReadTargets(region, choice, mapping);
        foreach (int index in RegionTargetPlan.Rows(mapping.Groups, existing: true))
        {
            var ids = items[index].TargetIds.Cast<ObjectId>().ToArray();
            if (!RegionTargetPlan.Matches(ids, choice.PolylineId))
                throw new InvalidOperationException($"Sai Polyline tại {choice.Label} / {items[index].LogicalName}. Đã hủy cả lượt.");
        }
        A.Ed.WriteMessage($"\nĐối chiếu {choice.Label} → Polyline {choice.PolylineId.Handle}");
    }
}
