namespace MyFirstProject.Commands.AT.OffsetLienTiep;

internal sealed partial class OffsetLienTiepForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
