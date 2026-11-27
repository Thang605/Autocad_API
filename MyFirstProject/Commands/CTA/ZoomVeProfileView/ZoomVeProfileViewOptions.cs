using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Thông số ghi nhớ của lệnh CTA_Zoom_Ve_ProfileView.
    /// </summary>
    public sealed class ZoomVeProfileViewOptions
    {
        public ObjectId AlignmentId { get; set; } = ObjectId.Null;

        public string AlignmentName { get; set; } = string.Empty;

        public ObjectId LastProfileViewId { get; set; } = ObjectId.Null;

        public double Margin { get; set; } = 1.25;

        public bool SelectAfterZoom { get; set; } = true;

        public bool CloseAfterZoom { get; set; } = false;
    }

    /// <summary>
    /// Thông tin hiển thị 1 ProfileView thuộc Alignment trong danh sách.
    /// </summary>
    public sealed class ProfileViewInfo
    {
        public ObjectId Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public double StationStart { get; init; }

        public double StationEnd { get; init; }

        public double ElevationMin { get; init; }

        public double ElevationMax { get; init; }

        public string StationRangeText =>
            $"{ZoomVeProfileViewService.FormatStation(StationStart)} → {ZoomVeProfileViewService.FormatStation(StationEnd)}";

        public string ElevationRangeText => $"{ElevationMin:F2} → {ElevationMax:F2}";
    }
}
