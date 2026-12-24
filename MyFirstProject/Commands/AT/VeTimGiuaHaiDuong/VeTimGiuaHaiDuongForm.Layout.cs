namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong;

internal sealed partial class VeTimGiuaHaiDuongForm
{
    private void BuildParameters()
    {
        Number("Số đoạn nội suy Polyline", Last.Segments, v => Options.Segments = (int)v, 2, 5000, 0);
        Choice("Ghép hai đầu", ["Tự chọn cặp gần nhau", "Giữ chiều gốc", "Đảo đường thứ hai"], Last.Reverse, v => Options.Reverse = v);
    }
}
