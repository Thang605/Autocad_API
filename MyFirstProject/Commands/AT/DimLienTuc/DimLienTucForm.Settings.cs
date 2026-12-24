namespace MyFirstProject.Commands.AT.DimLienTuc;

internal sealed partial class DimLienTucForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
