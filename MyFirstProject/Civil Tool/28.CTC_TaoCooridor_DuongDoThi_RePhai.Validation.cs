using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Civil_Tool;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DCsharp;

partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
{
    private static CorridorFormData GetUserInputFromForm(Transaction tr)
    {
        using var form = new CorridorRePhai_InputForm();
        if (Application.ShowModalDialog(form) != DialogResult.OK || !form.FormAccepted)
            throw new OperationCanceledException();

        var corridor = (Corridor)tr.GetObject(form.SelectedCorridorId, OpenMode.ForRead);
        var choices = new List<RegionChoice>();
        int count = form.NumberOfTurnAlignments;
        A.Ed.WriteMessage($"\nCorridor: {corridor.Name} | Assembly: {form.SelectedAssemblyName}. Chọn mỗi Alignment một lần.");
        for (int i = 0; i < count; i++)
        {
            ObjectId id = UserInput.GAlignmentId($"\nChọn Alignment rẽ phải {i + 1}/{count}: ");
            if (id.IsNull) throw new OperationCanceledException();
            var alignment = (Alignment)tr.GetObject(id, OpenMode.ForRead);
            var candidates = choices.Where(c => c.AlignmentId == id && !c.Existing).ToList();
            if (candidates.Count == 0)
                candidates = GetRegionChoices(tr, corridor, alignment, form.SelectedAssemblyId);
            foreach (var candidate in candidates)
            {
                int index = choices.FindIndex(c => c.AlignmentId == id && c.BaselineName == candidate.BaselineName
                    && c.RegionName == candidate.RegionName && c.Range.SameLimits(candidate.Range));
                ObjectId pl = PickBoundary(tr, candidate, index >= 0);
                if (pl.IsNull) continue;
                var choice = candidate with { PolylineId = pl };
                if (index >= 0) choices[index] = choice;
                else choices.Add(choice);
                A.Ed.WriteMessage($"\n  {choice.Label} → Polyline {pl.Handle}");
            }
        }
        if (choices.Count == 0) throw new OperationCanceledException();
        // Chỉ Region mới cần các tim chung. Khi đổi biên giữ nguyên toàn bộ Target còn lại.
        if (choices.Any(c => !c.Existing) &&
            (!PersistentState.IsAlive(form.TargetAlignment1Id, A.Db) ||
             !PersistentState.IsAlive(form.TargetAlignment2Id, A.Db) ||
             form.TargetAlignment1Id == form.TargetAlignment2Id))
            throw new InvalidOperationException("Cần chọn hai Target Alignment khác nhau khi tạo Region mới.");
        return new(form.SelectedCorridorId, form.TargetAlignment1Id, form.TargetAlignment2Id,
            form.SelectedAssemblyId, choices);
    }

    private static List<RegionChoice> GetRegionChoices(Transaction tr, Corridor corridor, Alignment alignment, ObjectId assemblyId)
    {
        var baselines = new List<Baseline>();
        var existing = new List<RegionChoice>();
        foreach (Baseline baseline in corridor.Baselines)
        {
            if (baseline.IsFeatureLineBased() || baseline.AlignmentId != alignment.Id) continue;
            baselines.Add(baseline);
            foreach (BaselineRegion region in baseline.BaselineRegions)
            {
                if (region.AssemblyId != assemblyId) continue;
                existing.Add(new(alignment.Id, baseline.ProfileId, baseline.Name, region.Name,
                    new(region.StartStation, region.EndStation), true, ObjectId.Null));
            }
        }
        if (existing.Count > 0)
        {
            A.Ed.WriteMessage($"\n{alignment.Name}: {existing.Count} Region đúng Assembly. Enter bỏ qua, Esc hủy cả lượt.");
            return existing.OrderBy(c => c.BaselineName).ThenBy(c => c.Range.Start).ToList();
        }

        if (baselines.Count > 1)
            throw new InvalidOperationException($"{alignment.Name}: có nhiều Baseline nhưng không có Region đúng Assembly. Hãy kiểm tra lại Assembly.");
        var baselineForNew = baselines.SingleOrDefault();
        var range = GetTurnRegionStations(alignment);
        var (start, end) = range;
        if (baselineForNew != null)
        {
            foreach (BaselineRegion region in baselineForNew.BaselineRegions)
                if (range.Overlaps(new(region.StartStation, region.EndStation)))
                    throw new InvalidOperationException($"{alignment.Name}: trùng Region '{region.Name}' khác Assembly. Chọn đúng Assembly để cập nhật.");
        }
        var profiles = alignment.GetProfileIds();
        if (profiles.Count == 0) throw new InvalidOperationException($"{alignment.Name} chưa có Profile.");
        var profileId = baselineForNew?.ProfileId ?? profiles[0];
        var profile = (Profile)tr.GetObject(profileId, OpenMode.ForRead);
        if (start < profile.StartingStation || end > profile.EndingStation)
            throw new InvalidOperationException($"Profile '{profile.Name}' ({profile.StartingStation:F3} → {profile.EndingStation:F3}) không phủ hết cung tròn đầu tiên của '{alignment.Name}' ({start:F3} → {end:F3}).");
        string name = baselineForNew?.Name ?? $"BL-{alignment.Name}-{profile.Name}";
        A.Ed.WriteMessage($"\n{alignment.Name} / {profile.Name}: Region theo cung tròn đầu tiên {start:F3} → {end:F3}.");
        return [new RegionChoice(alignment.Id, profileId, name,
            $"RG-{alignment.Name}-{start:G15}-{end:G15}", range, false, ObjectId.Null)];
    }

    private static ObjectId PickBoundary(Transaction tr, RegionChoice choice, bool previouslyPicked)
    {
        string hint = previouslyPicked ? " <Enter: giữ lựa chọn trước>" : choice.Existing ? " <Enter: bỏ qua>" : "";
        var options = new PromptEntityOptions($"\n{choice.Label} — chọn Polyline biên{hint}: ")
            { AllowNone = choice.Existing || previouslyPicked };
        options.SetRejectMessage("\nChỉ nhận Polyline 2D.");
        options.AddAllowedClass(typeof(Polyline), true);
        while (true)
        {
            var result = A.Ed.GetEntity(options);
            if (result.Status == PromptStatus.None && options.AllowNone) return ObjectId.Null;
            if (result.Status != PromptStatus.OK) throw new OperationCanceledException();
            if (tr.GetObject(result.ObjectId, OpenMode.ForRead) is Polyline pl && pl.NumberOfVertices >= 2 && pl.Length > 1e-6)
                return result.ObjectId;
            A.Ed.WriteMessage("\nPolyline phải có ít nhất hai đỉnh và chiều dài dương. Chọn lại.");
        }
    }
}
