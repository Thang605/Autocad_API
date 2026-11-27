using System;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core
{
    /// <summary>
    /// Bộ sinh IFC GlobalId 22 ký tự chuẩn buildingSMART (Base64 tùy biến 0-9A-Za-z_$).
    /// </summary>
    internal static class IfcGuid
    {
        private const string Base64Chars =
            "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$";

        public static string NewGuid() => ToIfcGuid(Guid.NewGuid());

        public static string ToIfcGuid(Guid guid)
        {
            byte[] bytes = guid.ToByteArray();

            // Đảo thứ tự 3 trường đầu từ little-endian sang big-endian theo chuẩn Microsoft GUID -> IFC
            uint data1 = BitConverter.ToUInt32(bytes, 0);
            ushort data2 = BitConverter.ToUInt16(bytes, 4);
            ushort data3 = BitConverter.ToUInt16(bytes, 6);

            uint[] num = new uint[6];
            num[0] = data1 / 16777216;
            num[1] = data1 % 16777216;
            num[2] = (uint)(data2 * 256 + data3 / 256);
            num[3] = (uint)((data3 % 256) * 65536 + bytes[8] * 256 + bytes[9]);
            num[4] = (uint)(bytes[10] * 65536 + bytes[11] * 256 + bytes[12]);
            num[5] = (uint)(bytes[13] * 65536 + bytes[14] * 256 + bytes[15]);

            char[] buf = new char[22];
            int pos = 0;

            ConvertGroup(num[0], 2, buf, ref pos);
            ConvertGroup(num[1], 4, buf, ref pos);
            ConvertGroup(num[2], 4, buf, ref pos);
            ConvertGroup(num[3], 4, buf, ref pos);
            ConvertGroup(num[4], 4, buf, ref pos);
            ConvertGroup(num[5], 4, buf, ref pos);

            return new string(buf);
        }

        private static void ConvertGroup(uint number, int digits, char[] buf, ref int pos)
        {
            for (int i = digits - 1; i >= 0; i--)
            {
                buf[pos + i] = Base64Chars[(int)(number % 64)];
                number /= 64;
            }
            pos += digits;
        }
    }
}
