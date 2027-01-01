using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;

namespace Civil3DCsharp;

partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
{
    // Luôn truy vấn lại từ Corridor, không giữ wrapper của Region qua Add/Rebuild.
    private static BaselineRegion ResolveRegion(Corridor corridor, RegionChoice choice, ObjectId assemblyId, bool create)
    {
        Baseline? baseline = null;
        foreach (Baseline item in corridor.Baselines)
        {
            if (item.Name != choice.BaselineName) continue;
            if (baseline != null || item.IsFeatureLineBased() || item.AlignmentId != choice.AlignmentId || item.ProfileId != choice.ProfileId)
                throw new InvalidOperationException($"Baseline không duy nhất hoặc không khớp: {choice.Label}.");
            baseline = item;
        }
        if (baseline == null)
        {
            if (!create || choice.Existing)
                throw new InvalidOperationException($"Không còn Baseline: {choice.BaselineName}.");
            baseline = corridor.Baselines.Add(choice.BaselineName, choice.AlignmentId, choice.ProfileId);
        }

        foreach (BaselineRegion region in baseline.BaselineRegions)
        {
            var actual = new TurnInterval(region.StartStation, region.EndStation);
            if (create && !choice.Existing && actual.Overlaps(choice.Range))
                throw new InvalidOperationException($"{choice.Label} chồng lên Region {region.Name}.");
            if (region.Name != choice.RegionName || !actual.SameLimits(choice.Range)) continue;
            if (region.AssemblyId != assemblyId)
                throw new InvalidOperationException($"Assembly đã thay đổi: {choice.Label}.");
            return region;
        }
        if (!create || choice.Existing)
            throw new InvalidOperationException($"Không tìm thấy đúng Region: {choice.Label}.");

        var added = baseline.BaselineRegions.Add(choice.RegionName, assemblyId, choice.Range.Start, choice.Range.End);
        SetFrequencySection(added, frequencyDistance: 2, curveDistance: 1);
        return added;
    }

    private static TurnInterval GetTurnRegionStations(Alignment alignment)
    {
        var entities = alignment.Entities;
        return TurnInterval.FirstArc(entities.Count, i =>
        {
            using var entity = entities.GetEntityByOrder(i);
            if (entity is AlignmentArc arc)
                return new TurnInterval(arc.StartStation, arc.EndStation);
            if (entity is AlignmentLine or AlignmentSpiral) return null;

            // Nhóm cong, ví dụ xoắn - tròn - xoắn: chỉ lấy phần cung tròn, không lấy đoạn chuyển tiếp.
            for (int j = 0; j < entity.SubEntityCount; j++)
            {
                using var part = entity[j];
                if (part is AlignmentSubEntityArc circle)
                    return new TurnInterval(circle.StartStation, circle.EndStation);
            }
            return null;
        }, alignment.Name);
    }

    public static void SetFrequencySection(BaselineRegion baselineRegion, int frequencyDistance, int curveDistance)
    {
        baselineRegion.AppliedAssemblySetting.FrequencyAlongCurves = curveDistance;
        baselineRegion.AppliedAssemblySetting.FrequencyAlongProfileCurves = frequencyDistance;
        baselineRegion.AppliedAssemblySetting.FrequencyAlongSpirals = frequencyDistance;
        baselineRegion.AppliedAssemblySetting.FrequencyAlongTangents = frequencyDistance;
        baselineRegion.AppliedAssemblySetting.FrequencyAlongTargetCurves = frequencyDistance;
        baselineRegion.AppliedAssemblySetting.AppliedAdjacentToOffsetTargetStartEnd = true;
        baselineRegion.AppliedAssemblySetting.AppliedAtHorizontalGeometryPoints = true;
        baselineRegion.AppliedAssemblySetting.AppliedAtOffsetTargetGeometryPoints = true;
        baselineRegion.AppliedAssemblySetting.AppliedAtProfileGeometryPoints = true;
        baselineRegion.AppliedAssemblySetting.AppliedAtProfileHighLowPoints = true;
        baselineRegion.AppliedAssemblySetting.AppliedAtSuperelevationCriticalPoints = true;
    }
}
