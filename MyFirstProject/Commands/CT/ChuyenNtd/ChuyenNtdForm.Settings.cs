using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class ChuyenNtdForm
{
    private static ChuyenNtdOptions? _last;
    private static Size _lastFormSize;
    private static string[] _lastPosition = ["", "", ""];

    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        _template.Text = _last != null && File.Exists(_last.Template) ? _last.Template : ChuyenNtdOptions.DefaultTemplate();
        if (_last != null && File.Exists(_last.Input))
        {
            _input.Text = _last.Input;
            _route.Text = _last.Route;
            _output.Text = _last.Output;
            _east.Text = _lastPosition[0];
            _north.Text = _lastPosition[1];
            _azimuth.Text = _lastPosition[2];
            _local.Checked = _last.Local;
            _split.Checked = _last.SplitSteps;
        }
        UpdateOrigin();
    }

    private void SaveCurrentSettings()
    {
        _lastPosition = [_east.Text, _north.Text, _azimuth.Text];
        _last = new(_input.Text, _template.Text, _output.Text, _route.Text, 0, 0, 0, _local.Checked, _split.Checked);
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }
}
