using System.Globalization;
using MyFirstProject.Commands.CT.ChuyenNtd;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

// Giữ cả ô chưa nhập đúng để có thể sửa lại sau; không tự điền vị trí theo tên tệp.
internal sealed record ChuyenNtdHangLoatOptions(string Input, string Route, string Template, string Output,
    string East, string North, string Azimuth, bool Local, bool SplitSteps, string Cad = "", string Handle = "", bool Full = false, bool Verify = false)
{
    public ChuyenNtdOptions ToOptions() => new(Input.Trim(), Template.Trim(), Output.Trim(), Route.Trim(),
        Local ? 0 : Number(East), Local ? 0 : Number(North), Local ? 90 : Number(Azimuth), Local, SplitSteps)
    {
        CadSource = Cad.Trim(), CadHandle = Handle.Trim(), FullAxis = Full, VerifyMetres = Verify
    };

    // Ô trống hoặc sai định dạng đánh dấu lỗi cho riêng hàng, không chuyển ngầm thành 0.
    private static double Number(string text) => double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float,
        CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) ? d : double.NaN;
}
