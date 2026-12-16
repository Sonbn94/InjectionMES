using System;
using System.Runtime.InteropServices;

namespace InjectionCollector.Drivers
{
    /// <summary>
    /// Khai báo P/Invoke tối thiểu cho FANUC FOCAS2 (Fwlib32.dll).
    /// Dùng mảng byte thô thay cho struct để tránh lỗi căn lề giữa các đời bộ điều khiển.
    /// Fwlib32.dll + Fwlibe1.dll phải nằm cạnh RoboshotCollector.exe.
    /// </summary>
    internal static class Focas2
    {
        const string DLL = "Fwlib32.dll";
        public const short EW_OK = 0;

        [DllImport(DLL, CharSet = CharSet.Ansi)]
        public static extern short cnc_allclibhndl3(string ipaddr, ushort port, int timeout, out ushort handle);

        [DllImport(DLL)] public static extern short cnc_freelibhndl(ushort handle);

        /// <summary>ODBSYS (18 byte): addinfo, max_axis, cnc_type[2], mt_type[2], series[4], version[4], axes[2]</summary>
        [DllImport(DLL)] public static extern short cnc_sysinfo(ushort h, [Out] byte[] odbsys);

        /// <summary>ODBST (9 x short): hdck, tmmode, aut, run, motion, mstb, emergency, alarm, edit</summary>
        [DllImport(DLL)] public static extern short cnc_statinfo(ushort h, [Out] byte[] odbst);

        // 16/12/2026: đọc / đổi path CNC (path 1 = trục phun, path 2 = trục khuôn Y, path 3 = trục đẩy A)
        [DllImport(DLL)] public static extern short cnc_getpath(ushort h, out short path_no, out short maxpath_no);
        [DllImport(DLL)] public static extern short cnc_setpath(ushort h, short path_no);

        [DllImport(DLL)] public static extern short cnc_alarm2(ushort h, out int alarm);

        /// <summary>ODBALMMSG2 (76 byte/cảnh báo): int alm_no, short type, short axis, short dummy, short msg_len, char alm_msg[64].
        /// type = -1: mọi loại; num: vào = số phần tử tối đa, ra = số cảnh báo đọc được.</summary>
        [DllImport(DLL)] public static extern short cnc_rdalmmsg2(ushort h, short type, ref short num, [Out] byte[] buf);

        /// <summary>IODBPMC: short type_a, short type_d, ushort s, ushort e, data... ; length = 8 + số byte dữ liệu</summary>
        [DllImport(DLL)]
        public static extern short pmc_rdpmcrng(ushort h, short adr_type, short data_type,
            ushort s_number, ushort e_number, ushort length, [Out] byte[] buf);

        /// <summary>ODBM (10 byte): short datano, short dummy, int mcr_val, short dec_val</summary>
        [DllImport(DLL)]
        public static extern short cnc_rdmacro(ushort h, short number, short length, [Out] byte[] odbm);

        /// <summary>IODBPSD: short datano, short type, data (4 hoặc 8 byte)</summary>
        [DllImport(DLL)]
        public static extern short cnc_rdparam(ushort h, short number, short axis, short length, [Out] byte[] buf);

        // ------------------------------------------------------------------
        public static short PmcAreaCode(string area)
        {
            switch (area.Trim().ToUpperInvariant())
            {
                case "G": return 0; case "F": return 1; case "Y": return 2; case "X": return 3;
                case "A": return 4; case "R": return 5; case "T": return 6; case "K": return 7;
                case "C": return 8; case "D": return 9; case "M": return 10; case "N": return 11;
                case "E": return 12; case "Z": return 13;
                default: throw new ArgumentException("Vùng PMC không hợp lệ: " + area);
            }
        }

        public static string ErrorText(short rc)
        {
            switch (rc)
            {
                case 0: return "OK";
                case -16: return "EW_SOCKET: lỗi socket – sai IP, sai port, máy chưa bật FOCAS hoặc firewall chặn";
                case -15: return "EW_NODLL: thiếu DLL cho loại bộ điều khiển (Fwlibe1.dll)";
                case -8: return "EW_HANDLE: handle không hợp lệ (mất kết nối)";
                case -2: return "EW_RESET";
                case -1: return "EW_BUSY: bộ điều khiển bận";
                case 1: return "EW_FUNC: hàm không được hỗ trợ trên bộ điều khiển này";
                case 2: return "EW_LENGTH: sai độ dài dữ liệu";
                case 3: return "EW_NUMBER: sai số địa chỉ / số biến / số tham số";
                case 4: return "EW_ATTRIB: sai thuộc tính (kiểu dữ liệu)";
                case 5: return "EW_DATA: dữ liệu sai";
                case 6: return "EW_NOOPT: máy không có option này";
                case 7: return "EW_PROT: bị khóa ghi";
                default: return "Mã lỗi FOCAS " + rc;
            }
        }
    }

    public class FocasException : Exception
    {
        public short Code { get; private set; }
        public FocasException(string func, short rc) : base(func + " → " + Focas2.ErrorText(rc)) { Code = rc; }
    }
}
