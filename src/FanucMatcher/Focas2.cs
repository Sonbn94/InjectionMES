using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FanucMatcher
{
    /// <summary>P/Invoke tối thiểu cho FANUC FOCAS2 (Fwlib32.dll, 32-bit) – chỉ ĐỌC.</summary>
    internal static class Focas2
    {
        const string DLL = "Fwlib32.dll";
        public const short EW_OK = 0;

        [DllImport(DLL, CharSet = CharSet.Ansi)]
        public static extern short cnc_allclibhndl3(string ipaddr, ushort port, int timeout, out ushort handle);

        [DllImport(DLL)] public static extern short cnc_freelibhndl(ushort handle);

        /// <summary>ODBSYS (18 byte)</summary>
        [DllImport(DLL)] public static extern short cnc_sysinfo(ushort h, [Out] byte[] odbsys);

        /// <summary>ODBST (9 x short): hdck, tmmode, aut, run, motion, mstb, emergency, alarm, edit</summary>
        [DllImport(DLL)] public static extern short cnc_statinfo(ushort h, [Out] byte[] odbst);

        /// <summary>IODBPMC: short type_a, short type_d, ushort s, ushort e, data... ; length = 8 + số byte</summary>
        [DllImport(DLL)]
        public static extern short pmc_rdpmcrng(ushort h, short adr_type, short data_type,
            ushort s_number, ushort e_number, ushort length, [Out] byte[] buf);

        public static readonly string[] Areas = { "D", "R", "T", "F", "G", "X", "Y", "K", "C", "E", "A", "M", "N" };

        public static short AreaCode(string area)
        {
            switch ((area ?? "").Trim().ToUpperInvariant())
            {
                case "G": return 0; case "F": return 1; case "Y": return 2; case "X": return 3;
                case "A": return 4; case "R": return 5; case "T": return 6; case "K": return 7;
                case "C": return 8; case "D": return 9; case "M": return 10; case "N": return 11;
                case "E": return 12; case "Z": return 13;
                default: return -1;
            }
        }

        public static string ErrorText(short rc)
        {
            switch (rc)
            {
                case 0: return "OK";
                case -16: return "EW_SOCKET: lỗi socket – sai IP/cổng, máy chưa bật FOCAS hoặc tường lửa chặn";
                case -15: return "EW_NODLL: thiếu DLL cho loại bộ điều khiển";
                case -8: return "EW_HANDLE: mất kết nối";
                case -1: return "EW_BUSY: bộ điều khiển bận";
                case 1: return "EW_FUNC: hàm không hỗ trợ";
                case 2: return "EW_LENGTH: sai độ dài";
                case 3: return "EW_NUMBER: địa chỉ không tồn tại";
                case 4: return "EW_ATTRIB: sai kiểu dữ liệu";
                case 6: return "EW_NOOPT: máy không có option";
                default: return "Mã lỗi FOCAS " + rc;
            }
        }

        public static bool ConnLost(short rc) { return rc == -8 || rc == -16; }
    }

    /// <summary>Kết nối FOCAS – chỉ dùng trong 1 luồng (luồng đọc của MainForm).</summary>
    internal class FocasConn
    {
        ushort _h;
        public bool Connected { get; private set; }

        public void Connect(string ip, ushort port, int timeoutSec)
        {
            Disconnect();
            short rc = Focas2.cnc_allclibhndl3(ip, port, timeoutSec, out _h);
            if (rc != Focas2.EW_OK) throw new FocasError("cnc_allclibhndl3 " + ip + ":" + port, rc);
            Connected = true;
        }

        public void Disconnect()
        {
            if (!Connected) return;
            try { Focas2.cnc_freelibhndl(_h); } catch { }
            Connected = false;
        }

        /// <summary>Đọc 'length' byte vùng PMC từ 'start' (đọc kiểu Byte, giải mã sau).</summary>
        public byte[] ReadBytes(string area, int start, int length)
        {
            short code = Focas2.AreaCode(area);
            if (code < 0) throw new FocasError("Vùng PMC không hợp lệ: " + area, 3);
            var buf = new byte[8 + length];
            short rc = Focas2.pmc_rdpmcrng(_h, code, 0, (ushort)start, (ushort)(start + length - 1), (ushort)buf.Length, buf);
            if (rc != Focas2.EW_OK)
            {
                if (Focas2.ConnLost(rc)) Disconnect();
                throw new FocasError("pmc_rdpmcrng " + area + start + "–" + (start + length - 1), rc);
            }
            var data = new byte[length];
            Buffer.BlockCopy(buf, 8, data, 0, length);
            return data;
        }

        public string ReadStatus()
        {
            var b = new byte[18];
            short rc = Focas2.cnc_statinfo(_h, b);
            if (rc != Focas2.EW_OK)
            {
                if (Focas2.ConnLost(rc)) Disconnect();
                throw new FocasError("cnc_statinfo", rc);
            }
            short aut = BitConverter.ToInt16(b, 4), run = BitConverter.ToInt16(b, 6);
            short emg = BitConverter.ToInt16(b, 12), alm = BitConverter.ToInt16(b, 14);
            string[] runTxt = { "STOP", "HOLD", "START", "MSTR" };
            return "aut=" + aut + " run=" + (run >= 0 && run < 4 ? runTxt[run] : run.ToString())
                + (emg != 0 ? " EMG" : "") + (alm != 0 ? " ALARM" : "");
        }

        public string ReadSysInfo()
        {
            var b = new byte[18];
            short rc = Focas2.cnc_sysinfo(_h, b);
            if (rc != Focas2.EW_OK) throw new FocasError("cnc_sysinfo", rc);
            Func<int, int, string> a = (o, n) => Encoding.ASCII.GetString(b, o, n).Trim('\0', ' ');
            return "CNC=" + a(4, 2) + " MT=" + a(6, 2) + " Series=" + a(8, 4) + " Ver=" + a(12, 4);
        }
    }

    public class FocasError : Exception
    {
        public short Code { get; private set; }
        public FocasError(string what, short rc) : base(what + " → " + Focas2.ErrorText(rc)) { Code = rc; }
    }
}
