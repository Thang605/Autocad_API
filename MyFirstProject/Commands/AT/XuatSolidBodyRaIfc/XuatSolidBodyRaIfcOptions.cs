using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    public enum IfcSchemaVersion
    {
        Ifc4,
        Ifc4x3Add2,
        Ifc2x3
    }

    public enum IfcSourceScope
    {
        AllInModelSpace,
        SelectedEntities
    }

    public enum IfcMeshQuality
    {
        Coarse,
        Standard,
        Fine,
        VeryFine
    }

    public enum IfcCoordinateMode
    {
        KeepWorldCoordinates,
        SiteLocalPlacement,
        ShiftWithMapConversion,
        ShiftToOriginOnly
    }

    public enum IfcOutputUnit
    {
        Keep1To1Meters,
        Keep1To1Millimeters,
        ConvertByInsunitsToMeters,
        ConvertByInsunitsToMillimeters
    }

    public enum IfcGroupingMode
    {
        SingleStoreyWithLayerGroups,
        StoreyPerLayer
    }

    public enum IfcPsetDotMode
    {
        ReplaceDotWithDash,
        ReplaceDotWithParen,
        ReplaceDotWithMiddleDot,
        KeepOriginal
    }

    /// <summary>
    /// Thông số người dùng chọn trên Form, truyền từ Form sang Service.
    /// Dùng luôn làm mô hình GHI NHỚ giữa các lần chạy (xem XuatSolidBodyRaIfcForm.Settings.cs).
    /// Chỉ chứa dữ liệu - không chứa code UI hay code đọc/ghi bản vẽ.
    /// </summary>
    public sealed class XuatSolidBodyRaIfcOptions
    {
        public static readonly string[] SupportedIfcClasses =
        {
            "IfcBuildingElementProxy",
            "IfcCivilElement",
            "IfcSlab",
            "IfcBeam",
            "IfcColumn",
            "IfcWall",
            "IfcFooting",
            "IfcPile",
            "IfcPipeSegment",
            "IfcGeographicElement"
        };

        public IfcSourceScope SourceScope { get; set; } = IfcSourceScope.AllInModelSpace;

        /// <summary>Đối tượng nguồn đã chọn trên bản vẽ (khi SourceScope == SelectedEntities).</summary>
        public List<ObjectId> SourceIds { get; set; } = new List<ObjectId>();

        public bool IncludeSolid3d { get; set; } = true;
        public bool IncludeBody { get; set; } = true;
        public bool IncludeSurface { get; set; } = true;
        public bool IncludeOtherMeshes { get; set; } = false;
        public bool IncludeBlockReferences { get; set; } = true;
        public bool SkipHiddenLayers { get; set; } = true;

        public IfcSchemaVersion SchemaVersion { get; set; } = IfcSchemaVersion.Ifc4;
        public string DefaultIfcClass { get; set; } = "IfcBuildingElementProxy";
        public IfcMeshQuality MeshQuality { get; set; } = IfcMeshQuality.Standard;
        public IfcOutputUnit OutputUnit { get; set; } = IfcOutputUnit.Keep1To1Meters;
        public IfcCoordinateMode CoordinateMode { get; set; } = IfcCoordinateMode.KeepWorldCoordinates;
        public IfcGroupingMode GroupingMode { get; set; } = IfcGroupingMode.SingleStoreyWithLayerGroups;

        public bool ExportAecPropertySets { get; set; } = true;
        public bool ExportCadMetadataPset { get; set; } = true;
        public bool ExportColors { get; set; } = true;
        public IfcPsetDotMode PsetDotMode { get; set; } = IfcPsetDotMode.ReplaceDotWithDash;

        public string OutputFilePath { get; set; } = "";
        public string ProjectName { get; set; } = "";
        public string SiteName { get; set; } = "Site";
        public string BuildingName { get; set; } = "Model";
        public string AuthorName { get; set; } = "";
        public bool OpenFolderAfterExport { get; set; } = true;
    }
}
