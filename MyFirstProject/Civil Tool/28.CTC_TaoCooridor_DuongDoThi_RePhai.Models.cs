using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;

namespace Civil3DCsharp;

partial class CTC_TaoCooridor_DuongDoThi_RePhai_Commands
{
    private sealed record RegionChoice(ObjectId AlignmentId, ObjectId ProfileId, string BaselineName,
        string RegionName, TurnInterval Range, bool Existing, ObjectId PolylineId)
    {
        public string Label => $"{BaselineName} / {RegionName} ({Range.Start:F3} → {Range.End:F3})";
    }

    private sealed record CorridorFormData(ObjectId CorridorId, ObjectId TargetId1, ObjectId TargetId2,
        ObjectId AssemblyId, List<RegionChoice> Regions);

    private sealed record TargetMappingConfiguration(ObjectId AssemblyId, string Signature,
        int[] Groups, int[] Options, bool BoundaryOnly);
}
