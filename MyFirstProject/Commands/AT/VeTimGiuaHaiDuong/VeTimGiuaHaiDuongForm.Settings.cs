namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong;

internal sealed partial class VeTimGiuaHaiDuongForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
