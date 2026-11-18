using System.Collections.Generic;
using System.Drawing;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    public partial class TaoCorridorTheoCauKienForm
    {
        private static bool _hasLastSession;
        private static ObjectId _lastCorridorId = ObjectId.Null;
        private static string _lastNewName = "COR_CauKien";
        private static ObjectId _lastAssemblyId = ObjectId.Null;
        private static ObjectId _lastSurfaceId = ObjectId.Null;
        private static bool _lastSurfaceNone;
        private static List<ObjectId> _lastOffsetTargetIds = new List<ObjectId>();
        private static decimal _lastFreqTangent = 10m;
        private static decimal _lastFreqCurve = 5m;
        private static List<BaselineItem> _lastPendingItems = new List<BaselineItem>();
        private static ObjectId _lastPendingCorridorId = ObjectId.Null;
        private static Size _lastFormSize = new Size(900, 680);

        private void SaveCurrentSettings()
        {
            _hasLastSession = true;
            _lastCorridorId = GetSelectedCorridorId();
            _lastNewName = txtNewName.Text.Trim();
            _lastAssemblyId = GetSelectedAssemblyId();
            _lastSurfaceId = GetSelectedSurfaceId();
            _lastSurfaceNone = cmbSurface.SelectedIndex <= 0;
            _lastOffsetTargetIds = new List<ObjectId>(_offsetTargetIds);
            _lastFreqTangent = numFreqTangent.Value;
            _lastFreqCurve = numFreqCurve.Value;
            _lastPendingItems = GetGridItems().Where(i => !i.IsExisting).ToList();
            _lastPendingCorridorId = _lastCorridorId;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        /// <summary>Sau khi thực hiện thành công: lần mở sau tự chọn Corridor vừa tạo / cập nhật.</summary>
        internal static void RememberProcessedCorridor(ObjectId corridorId)
        {
            if (corridorId.IsNull) return;
            _lastCorridorId = corridorId;
            _lastPendingItems = new List<BaselineItem>();
            _lastPendingCorridorId = corridorId;
        }

        private void RestoreLastSettings()
        {
            _suppressEvents = true;
            try
            {
                if (!string.IsNullOrWhiteSpace(_lastNewName))
                    txtNewName.Text = _lastNewName;

                if (_hasLastSession)
                {
                    if (PersistentState.IsAlive(_lastAssemblyId, _db)) SelectAssembly(_lastAssemblyId);
                    if (_lastSurfaceNone) cmbSurface.SelectedIndex = 0;
                    else if (PersistentState.IsAlive(_lastSurfaceId, _db)) SelectSurface(_lastSurfaceId);
                    PersistentState.SetValueSafe(numFreqTangent, _lastFreqTangent);
                    PersistentState.SetValueSafe(numFreqCurve, _lastFreqCurve);
                }
                SetOffsetTargets(PersistentState.FilterAlive(_lastOffsetTargetIds, _db));

                int cIdx = PersistentState.IsAlive(_lastCorridorId, _db) ? _corridorList.FindIndex(c => c.Id == _lastCorridorId) : -1;
                cmbCorridor.SelectedIndex = cIdx >= 0 ? cIdx + 1 : 0;
            }
            finally
            {
                _suppressEvents = false;
            }

            // Cùng Corridor của phiên trước → giữ thiết lập đã nhớ; Corridor khác / lần đầu → lấy theo Corridor
            ObjectId selectedId = GetSelectedCorridorId();
            OnCorridorChanged(applyCorridorSettings: !(_hasLastSession && selectedId == _lastCorridorId));
            RestorePendingItems(selectedId);
        }

        /// <summary>Nạp lại các dòng mới thêm (chưa thực hiện) của lần mở trước trên cùng Corridor.</summary>
        private void RestorePendingItems(ObjectId selectedId)
        {
            if (_lastPendingItems.Count == 0 || selectedId != _lastPendingCorridorId) return;

            var inGrid = new HashSet<ObjectId>(GetGridItems().Select(i => i.EntityId));
            foreach (BaselineItem item in _lastPendingItems)
            {
                if (!PersistentState.IsAlive(item.EntityId, _db) || !inGrid.Add(item.EntityId)) continue;
                AddRow(new BaselineItem
                {
                    SourceType = item.SourceType,
                    EntityId = item.EntityId,
                    ProfileId = item.ProfileId,
                    DisplayName = item.DisplayName
                });
            }
        }
    }
}
