using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Civil_Tool_2
{
    public partial class ExtractCorridorSolidsForm
    {
        private static readonly Dictionary<(IntPtr DbPtr, long HandleValue), (string[] ShapeCodes, string[] LinkCodes)>
            _corridorCodeCache = new();

        private static ObjectId _lastCorridorId = ObjectId.Null;
        private static OutputObjectType _lastObjectType = OutputObjectType.SolidsBasedOnCorridorSampling;
        private static OutputDestination _lastDestination = OutputDestination.AddToNewDrawing;

        private static bool _lastExportShapes = true;
        private static bool _lastExportLinks = true;
        private static bool _lastFilterCodes;
        private static readonly HashSet<string> _lastSelectedShapeCodes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _lastSelectedLinkCodes = new(StringComparer.OrdinalIgnoreCase);

        private static bool _lastAttachXData;

        private static string _lastFilePath = string.Empty;
        private static ObjectId _lastFileCorridorId = ObjectId.Null;
        private static bool _lastUserEditedPath;
        private static string _lastExportFolder = string.Empty;
        private static bool _lastOverwrite = true;
        private static bool _lastOpenAfterExport = true;
        private static bool _lastOpenFolderAfterExport;
        private static Size _lastFormSize = Size.Empty;

        private static bool TryGetCachedCodes(Database db, ObjectId corridorId, out string[] shapes, out string[] links)
        {
            var key = (db.UnmanagedObject, corridorId.Handle.Value);
            if (_corridorCodeCache.TryGetValue(key, out var cached))
            {
                shapes = cached.ShapeCodes;
                links = cached.LinkCodes;
                return true;
            }

            shapes = Array.Empty<string>();
            links = Array.Empty<string>();
            return false;
        }

        private static void SetCachedCodes(Database db, ObjectId corridorId, string[] shapes, string[] links)
        {
            var key = (db.UnmanagedObject, corridorId.Handle.Value);
            _corridorCodeCache[key] = (shapes, links);
        }

        public void SaveCurrentSettings()
        {
            var item = cmbCorridor.SelectedItem as ExtractCorridorComboItem;
            if (item != null && !item.Id.IsNull)
            {
                _lastCorridorId = item.Id;
                _lastFileCorridorId = item.Id;
            }

            if (cmbObjectType.SelectedIndex >= 0)
            {
                _lastObjectType = (OutputObjectType)cmbObjectType.SelectedIndex;
            }

            if (radInsertCurrent.Checked) _lastDestination = OutputDestination.InsertIntoCurrentDrawing;
            else if (radAddExisting.Checked) _lastDestination = OutputDestination.AddToExistingDrawing;
            else _lastDestination = OutputDestination.AddToNewDrawing;

            _lastExportShapes = chkExportShapes.Checked;
            _lastExportLinks = chkExportLinks.Checked;
            _lastFilterCodes = radSelectedCodes.Checked;

            // Chỉ cập nhật tập mã đã đánh dấu khi danh sách mã của tab đã thực sự được nạp.
            if (chkListShapes.Items.Count > 0)
            {
                _lastSelectedShapeCodes.Clear();
                foreach (var sc in chkListShapes.CheckedItems)
                {
                    if (sc != null) _lastSelectedShapeCodes.Add(sc.ToString()!);
                }
            }

            if (chkListLinks.Items.Count > 0)
            {
                _lastSelectedLinkCodes.Clear();
                foreach (var lc in chkListLinks.CheckedItems)
                {
                    if (lc != null) _lastSelectedLinkCodes.Add(lc.ToString()!);
                }
            }

            _lastAttachXData = chkAttachXData.Checked;

            string filePath = txtFilePath.Text.Trim();
            _lastUserEditedPath = _userEditedFilePath;
            if (!string.IsNullOrEmpty(filePath))
            {
                _lastFilePath = filePath;
                try
                {
                    string? dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        _lastExportFolder = dir;
                    }
                }
                catch { }
            }

            _lastOverwrite = chkOverwrite.Checked;
            _lastOpenAfterExport = chkOpenAfterExport.Checked;
            _lastOpenFolderAfterExport = chkOpenFolderAfterExport.Checked;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        public void RestoreLastSettings()
        {
            _isUpdatingUi = true;
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);

                chkExportShapes.Checked = _lastExportShapes;
                chkExportLinks.Checked = _lastExportLinks;
                radSelectedCodes.Checked = _lastFilterCodes;
                radAllCodes.Checked = !_lastFilterCodes;
                tabCodes.Enabled = _lastFilterCodes;

                chkAttachXData.Checked = _lastAttachXData;

                int objIdx = (int)_lastObjectType;
                cmbObjectType.SelectedIndex = (objIdx >= 0 && objIdx < cmbObjectType.Items.Count) ? objIdx : 0;

                radInsertCurrent.Checked = (_lastDestination == OutputDestination.InsertIntoCurrentDrawing);
                radAddExisting.Checked = (_lastDestination == OutputDestination.AddToExistingDrawing);
                radAddNew.Checked = (_lastDestination == OutputDestination.AddToNewDrawing);

                chkOverwrite.Checked = _lastOverwrite;
                chkOpenAfterExport.Checked = _lastOpenAfterExport;
                chkOpenFolderAfterExport.Checked = _lastOpenFolderAfterExport;

                UpdateDestinationState();

                if (PersistentState.IsAlive(_lastCorridorId, _db))
                {
                    SelectCorridorById(_lastCorridorId);
                }

                if (cmbCorridor.SelectedItem == null && cmbCorridor.Items.Count > 0)
                {
                    cmbCorridor.SelectedIndex = 0;
                }

                if (cmbCorridor.SelectedItem is ExtractCorridorComboItem selectedItem)
                {
                    btnReloadCodes.Enabled = true;

                    bool restoreCustomPath =
                        _lastUserEditedPath &&
                        _lastFileCorridorId == selectedItem.Id &&
                        !string.IsNullOrWhiteSpace(_lastFilePath);

                    if (restoreCustomPath)
                    {
                        SetFilePathControls(_lastFilePath, fromUser: true);
                    }
                    else
                    {
                        GenerateDefaultFilePath(selectedItem.Name);
                    }

                    // Không gọi GetShapeCodes/GetLinkCodes đồng bộ trong constructor để Form hiện tức thì.
                    if (TryGetCachedCodes(_db, selectedItem.Id, out string[] shapes, out string[] links))
                    {
                        PopulateCodeLists(shapes, links);
                        string hint = selectedItem.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;
                        lblCorridorInfo.Text =
                            $"Thông tin: {selectedItem.BaselineCount} Baseline, {selectedItem.RegionCount} Phân đoạn. " +
                            $"{shapes.Length} mã Shape, {links.Length} mã Link (đã đệm){hint}.";
                    }
                    else
                    {
                        ClearCodeLists();
                        string hint = selectedItem.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;
                        lblCorridorInfo.Text = _lastFilterCodes
                            ? $"Thông tin: {selectedItem.BaselineCount} Baseline, {selectedItem.RegionCount} Phân đoạn{hint} — Đang chuẩn bị tải danh sách mã..."
                            : $"Thông tin: {selectedItem.BaselineCount} Baseline, {selectedItem.RegionCount} Phân đoạn{hint} — Chế độ xuất toàn bộ mã (chọn lọc mã hoặc bấm 'Tải / Làm mới mã' để nạp danh sách).";
                        _pendingInitialCodeLoad = _lastFilterCodes;
                    }
                }
                else
                {
                    btnReloadCodes.Enabled = false;
                    lblCorridorInfo.Text = "Thông tin: Không tìm thấy Corridor nào trong bản vẽ hiện hành.";
                }

                SwitchStep(0);
            }
            finally
            {
                _isUpdatingUi = false;
            }

            ValidateForm();
        }

        public void ResetToDefaults()
        {
            _lastExportShapes = true;
            _lastExportLinks = true;
            _lastFilterCodes = false;
            _lastAttachXData = false;
            _lastObjectType = OutputObjectType.SolidsBasedOnCorridorSampling;
            _lastDestination = OutputDestination.AddToNewDrawing;
            _lastOverwrite = true;
            _lastOpenAfterExport = true;
            _lastOpenFolderAfterExport = false;
            _lastUserEditedPath = false;
            _lastExportFolder = string.Empty;
            _lastFilePath = string.Empty;
            _lastSelectedShapeCodes.Clear();
            _lastSelectedLinkCodes.Clear();

            _isUpdatingUi = true;
            try
            {
                chkExportShapes.Checked = true;
                chkExportLinks.Checked = true;
                radAllCodes.Checked = true;
                radSelectedCodes.Checked = false;
                tabCodes.Enabled = false;

                chkAttachXData.Checked = false;
                cmbObjectType.SelectedIndex = 0;

                radAddNew.Checked = true;
                radInsertCurrent.Checked = false;
                radAddExisting.Checked = false;

                chkOverwrite.Checked = true;
                chkOpenAfterExport.Checked = true;
                chkOpenFolderAfterExport.Checked = false;

                UpdateDestinationState();

                if (cmbCorridor.SelectedItem is ExtractCorridorComboItem item)
                {
                    GenerateDefaultFilePath(item.Name);
                }
            }
            finally
            {
                _isUpdatingUi = false;
            }

            SetStatus("✓ Đã khôi phục toàn bộ thiết lập về mặc định chuẩn.", Color.DarkGreen);
            btnExtract.Enabled = (cmbCorridor.SelectedItem != null);
        }
    }
}
