namespace MyFirstProject.Commands.AT.DimPolyline;

internal sealed partial class DimPolylineForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
