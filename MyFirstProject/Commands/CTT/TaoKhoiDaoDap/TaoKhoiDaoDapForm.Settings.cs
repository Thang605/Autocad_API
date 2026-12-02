using System.Collections.Generic;
using System.Drawing;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    /// <summary>Form lệnh CTT_Tao_Khoi_Dao_Dap_3D_Solid - phần GHI NHỚ THÔNG SỐ (GEMINI.md mục 2).</summary>
    public partial class TaoKhoiDaoDapForm
    {
        private static TaoKhoiDaoDapOptions _last = new TaoKhoiDaoDapOptions();
        private static Size _lastFormSize = Size.Empty;

        private TaoKhoiDaoDapOptions ReadOptionsFromControls()
        {
            return new TaoKhoiDaoDapOptions
            {
                BaseSurfaceId = DrawingComboBoxes.GetSelectedId(cboBaseSurface),
                BaseSurfaceName = DrawingComboBoxes.GetSelectedName(cboBaseSurface),
                ComparisonSurfaceId = DrawingComboBoxes.GetSelectedId(cboCompSurface),
                ComparisonSurfaceName = DrawingComboBoxes.GetSelectedName(cboCompSurface),
                BoundaryIds = new List<ObjectId>(_boundaryIds),
                CreateCutSolids = chkCreateCut.Checked,
                CutLayerName = cboCutLayer.Text.Trim(),
                CreateFillSolids = chkCreateFill.Checked,
                FillLayerName = cboFillLayer.Text.Trim(),
                EnsureLayerColor = chkEnsureLayerColor.Checked,
                ClearExistingSolidsOnTargetLayers = chkClearExistingSolids.Checked,
                MergeMode = cboMergeMode.SelectedIndex switch
                {
                    1 => CutFillSolidMergeMode.UnionAllByType,
                    2 => CutFillSolidMergeMode.Chunked,
                    _ => CutFillSolidMergeMode.UnionAdjacent
                },
                MinHeightTolerance = (double)nudMinHeight.Value,
                MinVolumeTolerance = (double)nudMinVolume.Value,
                MaxTrianglesPerChunk = (int)nudMaxTrisPerChunk.Value,
                MaxTrianglesPerMergedSolid = (int)nudMaxMergedTris.Value,
                MaxMergeSeconds = (int)nudMaxMergeSeconds.Value,
                InsertSummaryTable = chkInsertSummaryTable.Checked,
                ZoomAndSelectAfterRun = chkZoomAfterRun.Checked
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);

            RestoreSurfaceSelection(cboBaseSurface, _last.BaseSurfaceId, _last.BaseSurfaceName);
            RestoreSurfaceSelection(cboCompSurface, _last.ComparisonSurfaceId, _last.ComparisonSurfaceName);

            _boundaryIds.Clear();
            _boundaryIds.AddRange(PersistentState.FilterAlive(_last.BoundaryIds, _db));

            chkCreateCut.Checked = _last.CreateCutSolids;
            RestoreEditableLayer(cboCutLayer, _last.CutLayerName);
            chkCreateFill.Checked = _last.CreateFillSolids;
            RestoreEditableLayer(cboFillLayer, _last.FillLayerName);

            int mergeIdx = (int)_last.MergeMode;
            cboMergeMode.SelectedIndex = mergeIdx >= 0 && mergeIdx < cboMergeMode.Items.Count ? mergeIdx : 0;

            PersistentState.SetValueSafe(nudMinHeight, (decimal)_last.MinHeightTolerance);
            PersistentState.SetValueSafe(nudMinVolume, (decimal)_last.MinVolumeTolerance);
            PersistentState.SetValueSafe(nudMaxTrisPerChunk, _last.MaxTrianglesPerChunk);
            PersistentState.SetValueSafe(nudMaxMergedTris, _last.MaxTrianglesPerMergedSolid);
            PersistentState.SetValueSafe(nudMaxMergeSeconds, _last.MaxMergeSeconds);

            chkEnsureLayerColor.Checked = _last.EnsureLayerColor;
            chkClearExistingSolids.Checked = _last.ClearExistingSolidsOnTargetLayers;
            chkInsertSummaryTable.Checked = _last.InsertSummaryTable;
            chkZoomAfterRun.Checked = _last.ZoomAndSelectAfterRun;

            UpdateLayerControlsState();
            UpdateMergeControlsState();
            UpdateBoundarySummary();
        }

        private void RestoreSurfaceSelection(WinFormsComboBox cbo, ObjectId lastId, string lastName)
        {
            if (PersistentState.IsAlive(lastId, _db) && DrawingComboBoxes.SelectById(cbo, lastId))
            {
                return;
            }
            if (!string.IsNullOrWhiteSpace(lastName))
            {
                DrawingComboBoxes.SelectByName(cbo, lastName);
            }
        }

        private static void RestoreEditableLayer(WinFormsComboBox cbo, string savedLayer)
        {
            if (string.IsNullOrWhiteSpace(savedLayer)) return;
            if (!DrawingComboBoxes.SelectByName(cbo, savedLayer))
            {
                cbo.Text = savedLayer;
            }
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls();
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }
    }
}
