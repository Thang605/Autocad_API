using System.Drawing;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>Form lệnh CTC_Bat_Tat_Corridor_Region_Polyline - phần GHI NHỚ THÔNG SỐ.</summary>
    public partial class BatTatCorridorRegionPolylineForm
    {
        private static BatTatCorridorRegionPolylineOptions _last = new();
        private static Size _lastFormSize = Size.Empty;

        private BatTatCorridorRegionPolylineOptions ReadOptionsFromControls(bool includeCachedSummary)
        {
            CorridorPolylineAnalysisSummary? cached = includeCachedSummary &&
                _analyzedCorridorId == _selectedCorridorId &&
                _analyzedPolylineId == _selectedPolylineId
                ? _lastAnalysisSummary
                : null;

            return new BatTatCorridorRegionPolylineOptions
            {
                CorridorId = _selectedCorridorId,
                PolylineId = _selectedPolylineId,
                AutoRebuild = chkAutoRebuild.Checked,
                CachedSummary = cached
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);
            chkAutoRebuild.Checked = _last.AutoRebuild;
            _selectedCorridorId = PersistentState.IsAlive(_last.CorridorId, _db) ? _last.CorridorId : ObjectId.Null;
            _selectedPolylineId = PersistentState.IsAlive(_last.PolylineId, _db) ? _last.PolylineId : ObjectId.Null;
            UpdatePolylineInfoText();
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls(includeCachedSummary: false);
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
}
