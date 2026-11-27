using System;
using System.Collections.Generic;
using System.Drawing;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    /// <summary>
    /// Form lệnh AT_Xuat_Solid_Body_Ra_Ifc - phần GHI NHỚ THÔNG SỐ (quy tắc GEMINI.md mục 2).
    /// </summary>
    public partial class XuatSolidBodyRaIfcForm
    {
        private static XuatSolidBodyRaIfcOptions _last = new XuatSolidBodyRaIfcOptions();
        private static Size _lastFormSize = Size.Empty;
        private static string _lastDrawingKey = "";

        private XuatSolidBodyRaIfcOptions ReadOptionsFromControls()
        {
            return new XuatSolidBodyRaIfcOptions
            {
                SourceScope = (IfcSourceScope)Math.Max(0, cboScope.SelectedIndex),
                SourceIds = new List<ObjectId>(_sourceIds),
                IncludeSolid3d = chkSolid3d.Checked,
                IncludeBody = chkBody.Checked,
                IncludeSurface = chkSurface.Checked,
                IncludeOtherMeshes = chkOtherMeshes.Checked,
                IncludeBlockReferences = chkBlocks.Checked,
                SkipHiddenLayers = chkSkipHiddenLayers.Checked,
                SchemaVersion = (IfcSchemaVersion)Math.Max(0, cboSchema.SelectedIndex),
                DefaultIfcClass = cboIfcClass.SelectedItem?.ToString() ?? "IfcBuildingElementProxy",
                MeshQuality = (IfcMeshQuality)Math.Max(0, cboMeshQuality.SelectedIndex),
                OutputUnit = (IfcOutputUnit)Math.Max(0, cboOutputUnit.SelectedIndex),
                CoordinateMode = (IfcCoordinateMode)Math.Max(0, cboCoordMode.SelectedIndex),
                GroupingMode = (IfcGroupingMode)Math.Max(0, cboGroupingMode.SelectedIndex),
                ExportAecPropertySets = chkAecPropertySets.Checked,
                ExportCadMetadataPset = chkCadMetadataPset.Checked,
                ExportColors = chkExportColors.Checked,
                PsetDotMode = (IfcPsetDotMode)Math.Max(0, cboPsetDotMode.SelectedIndex),
                ProjectName = txtProjectName.Text.Trim(),
                BuildingName = string.IsNullOrWhiteSpace(txtBuildingName.Text) ? "Model" : txtBuildingName.Text.Trim(),
                OutputFilePath = txtOutputPath.Text.Trim(),
                OpenFolderAfterExport = chkOpenFolder.Checked
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);

            _sourceIds.Clear();
            _sourceIds.AddRange(PersistentState.FilterAlive(_last.SourceIds, _db));

            cboScope.SelectedIndex = ClampIndex((int)_last.SourceScope, cboScope.Items.Count);
            if (_last.SourceScope == IfcSourceScope.SelectedEntities && _sourceIds.Count == 0)
            {
                cboScope.SelectedIndex = (int)IfcSourceScope.AllInModelSpace;
            }

            chkSolid3d.Checked = _last.IncludeSolid3d;
            chkBody.Checked = _last.IncludeBody;
            chkSurface.Checked = _last.IncludeSurface;
            chkOtherMeshes.Checked = _last.IncludeOtherMeshes;
            chkBlocks.Checked = _last.IncludeBlockReferences;
            chkSkipHiddenLayers.Checked = _last.SkipHiddenLayers;

            cboSchema.SelectedIndex = ClampIndex((int)_last.SchemaVersion, cboSchema.Items.Count);
            int clsIdx = cboIfcClass.FindStringExact(_last.DefaultIfcClass);
            cboIfcClass.SelectedIndex = clsIdx >= 0 ? clsIdx : 0;
            cboMeshQuality.SelectedIndex = ClampIndex((int)_last.MeshQuality, cboMeshQuality.Items.Count);
            cboOutputUnit.SelectedIndex = ClampIndex((int)_last.OutputUnit, cboOutputUnit.Items.Count);
            cboCoordMode.SelectedIndex = ClampIndex((int)_last.CoordinateMode, cboCoordMode.Items.Count);
            cboGroupingMode.SelectedIndex = ClampIndex((int)_last.GroupingMode, cboGroupingMode.Items.Count);

            chkAecPropertySets.Checked = _last.ExportAecPropertySets;
            chkCadMetadataPset.Checked = _last.ExportCadMetadataPset;
            chkExportColors.Checked = _last.ExportColors;
            cboPsetDotMode.SelectedIndex = ClampIndex((int)_last.PsetDotMode, cboPsetDotMode.Items.Count);

            if (!string.IsNullOrWhiteSpace(_last.ProjectName)
                && string.Equals(_lastDrawingKey, _drawingKey, StringComparison.OrdinalIgnoreCase))
            {
                txtProjectName.Text = _last.ProjectName;
            }
            if (!string.IsNullOrWhiteSpace(_last.BuildingName))
            {
                txtBuildingName.Text = _last.BuildingName;
            }
            if (!string.IsNullOrWhiteSpace(_last.OutputFilePath)
                && string.Equals(_lastDrawingKey, _drawingKey, StringComparison.OrdinalIgnoreCase))
            {
                txtOutputPath.Text = _last.OutputFilePath;
            }
            chkOpenFolder.Checked = _last.OpenFolderAfterExport;
        }

        private void SaveCurrentSettings()
        {
            _last = ReadOptionsFromControls();
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            _lastDrawingKey = _drawingKey;
        }

        private static int ClampIndex(int index, int count)
        {
            if (count <= 0) return -1;
            return Math.Max(0, Math.Min(index, count - 1));
        }
    }
}
