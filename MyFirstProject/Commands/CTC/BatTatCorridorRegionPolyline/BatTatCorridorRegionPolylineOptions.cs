using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    public enum RegionSpatialRelation
    {
        FullyInside,
        Intersecting,
        Outside
    }

    public sealed class RegionAnalysisItem
    {
        public int BaselineIndex { get; init; }
        public int RegionIndex { get; init; }
        public string BaselineName { get; init; } = string.Empty;
        public string RegionName { get; init; } = string.Empty;
        public double StartStation { get; init; }
        public double EndStation { get; init; }
        public bool CurrentIsEnabled { get; init; }
        public RegionSpatialRelation Relation { get; init; }
        public bool ShouldEnable => Relation != RegionSpatialRelation.Outside;
    }

    public sealed class CorridorPolylineAnalysisSummary
    {
        public List<RegionAnalysisItem> Items { get; } = new();
        public bool IsBoundaryClosed { get; init; }
        public int BoundaryVertexCount { get; init; }
        public int TotalCount => Items.Count;
        public int FullyInsideCount => Items.Count(x => x.Relation == RegionSpatialRelation.FullyInside);
        public int IntersectingCount => Items.Count(x => x.Relation == RegionSpatialRelation.Intersecting);
        public int EnableCount => FullyInsideCount + IntersectingCount;
        public int OutsideCount => TotalCount - EnableCount;
    }

    /// <summary>Thông số lệnh CTC_Bat_Tat_Corridor_Region_Polyline (dùng cho Form Settings và Service).</summary>
    public sealed class BatTatCorridorRegionPolylineOptions
    {
        public ObjectId CorridorId { get; set; } = ObjectId.Null;
        public ObjectId PolylineId { get; set; } = ObjectId.Null;
        public bool AutoRebuild { get; set; } = true;
        public CorridorPolylineAnalysisSummary? CachedSummary { get; set; }
    }
}
