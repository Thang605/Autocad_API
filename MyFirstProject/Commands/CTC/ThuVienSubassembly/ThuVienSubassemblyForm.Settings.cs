using System;
using System.Drawing;
using System.IO;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public sealed partial class ThuVienSubassemblyForm
{
    private static ThuVienSubassemblyOptions _last = new();
    private static Size _lastFormSize = Size.Empty;

    private void SaveCurrentSettings()
    {
        _last = new ThuVienSubassemblyOptions
        {
            Root = _root.Text, Search = _search.Text, Units = _units.Text,
            EntryKey = SelectedEntry?.Key ?? _last.EntryKey,
            DrawingObjectId = DrawingComboBoxes.GetSelectedId(_drawing), SelectedTab = _tabs.SelectedIndex,
            TargetAssemblyId = DrawingComboBoxes.GetSelectedId(_targetAssembly),
            ImportName = _importName.Text, AttachToAssembly = _attach.Checked
        };
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    private void RestoreLastSettings()
    {
        _root.Text = string.IsNullOrWhiteSpace(_last.Root) ? FindDefaultRoot() : _last.Root;
        _search.Text = _last.Search;
        _importName.Text = _last.ImportName;
        _attach.Checked = _last.AttachToAssembly;
        _units.SelectedItem = _last.Units;
        if (_units.SelectedIndex < 0) _units.SelectedIndex = 0;
        _tabs.SelectedIndex = Math.Clamp(_last.SelectedTab, 0, _tabs.TabCount - 1);
        PersistentState.RestoreFormSize(this, _lastFormSize);
    }

    private static string FindDefaultRoot([System.Runtime.CompilerServices.CallerFilePath] string sourceFile = "")
    {
        // Compiler-provided source location survives shadow-copy reload; no personal hardcoded path.
        foreach (string start in new[] { Path.GetDirectoryName(sourceFile) ?? "", Environment.CurrentDirectory })
            for (string? folder = start; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
            {
                string local = Path.Combine(folder, "External", "Autodesk", "C3D2027", "enu");
                if (File.Exists(Path.Combine(folder, "MyFirstProject.sln")) && Directory.Exists(local)) return local;
            }
        return MyFirstProject.Shared.Civil.Catalogs.ValidatedCatalogPackage.InstalledRoot;
    }
}
