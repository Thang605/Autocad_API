using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal sealed partial class TaoCongTrinhForm
{
    private static Size _lastFormSize;
    private static TaoCongTrinhOptions _last = new(new RoadProjectRequest("", ""), "02_Tai_lieu_dau_vao");
    private static int[] _lastSelection = [];

    private string[] GroupNames() => _groups.Lines.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();

    private TaoCongTrinhOptions ReadOptionsFromControls() => new(new RoadProjectRequest(_parent.Text, _name.Text)
    {
        Groups = GroupNames(),
        Files = _files.Items.Cast<ListViewItem>().Select(item => (ProjectInput)item.Tag!).ToArray()
    }, DrawingComboBoxes.GetSelectedName(_group));

    private void SaveCurrentSettings()
    {
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        _last = ReadOptionsFromControls();
        _lastSelection = _files.SelectedIndices.Cast<int>().ToArray();
    }

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        _parent.Text = _last.Project.Parent;
        _name.Text = _last.Project.Name;
        _groups.Lines = _last.Project.Groups.ToArray();
        DrawingComboBoxes.Fill(_group, GroupNames(), _last.SelectedGroup);
        foreach (var input in _last.Project.Files) AddRow(input);
        foreach (int row in _lastSelection)
            if (row < _files.Items.Count) _files.Items[row].Selected = true;
    }
}
