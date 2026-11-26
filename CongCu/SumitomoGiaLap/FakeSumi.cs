// Máy Sumitomo giả lập (giống log máy 192.168.6.44): kết nối 8501/8502/8504/8505 tới server, gửi ItemList (loại 5),
// trạng thái (loại 9), điều kiện (loại 11), heartbeat 3 s, mỗi N giây 1 shot CSV theo ItemList. Kiểm tra handshake + ACK.
using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class FakeSumi
{
    static string Host = "127.0.0.1"; static int ShotEvery = 6, Seconds = 60; static long Counter = 2139422;
    static int ok, fail; static volatile bool run = true;
    static readonly string[] Items = "C300,T300,T301,T302,T306,T307,S303,S304,S302,S301,P300,H306,H305,H304,H302,H301,H307,NON,III3,III2,III1".Split(',');

    static byte[] Build(byte seq, byte code, ushort num, byte[] data)
    {
        int dl = data == null ? 0 : data.Length; var f = new byte[16 + dl];
        f[0] = seq; f[1] = code; f[12] = (byte)num; f[13] = (byte)(num >> 8); f[14] = (byte)dl; f[15] = (byte)(dl >> 8);
        if (dl > 0) Buffer.BlockCopy(data, 0, f, 16, dl); return f;
    }
    static byte[] Rec(byte type, byte b, string text)
    {
        var t = Encoding.Unicode.GetBytes(text); var r = new byte[0x26 + t.Length]; r[0] = type; r[1] = b;
        var n = DateTime.Now; BitConverter.GetBytes((ushort)n.Year).CopyTo(r, 0x1A); r[0x1C] = (byte)n.Month; r[0x1D] = (byte)n.Day; r[0x1E] = (byte)n.Hour; r[0x1F] = (byte)n.Minute; r[0x20] = (byte)n.Second;
        t.CopyTo(r, 0x24); return r;
    }
    static bool RX(Socket s, byte[] b, int n) { int g = 0; while (g < n) { int r = s.Receive(b, g, n - g, SocketFlags.None); if (r <= 0) return false; g += r; } return true; }
    static byte[] Read(Socket s, out byte seq, out byte code, out ushort num)
    {
        var h = new byte[16]; seq = 0; code = 0; num = 0; if (!RX(s, h, 16)) return null;
        seq = h[0]; code = h[1]; num = BitConverter.ToUInt16(h, 12); int len = BitConverter.ToUInt16(h, 14);
        var d = new byte[len]; if (len > 0 && !RX(s, d, len)) return null; return d;
    }
    static void P(string m) { Interlocked.Increment(ref ok); Console.WriteLine("OK   " + m); }
    static void F(string m) { Interlocked.Increment(ref fail); Console.WriteLine("SAI  " + m); }
    static Socket Conn(int port, byte code)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); s.ReceiveTimeout = 10000; s.Connect(Host, port);
        byte sq, c; ushort n; var d = Read(s, out sq, out c, out n);
        if (d != null && sq == 0 && c == code && n != 0 && d.Length == 2 && d[0] == 0 && d[1] == 0) P(port + " handshake"); else F(port + " handshake sai");
        return s;
    }

    static void Sync()
    {
        try
        {
            var s = Conn(8501, 0x10); s.ReceiveTimeout = 65000; var last = DateTime.Now; var rnd = new Random(1);
            while (run)
            {
                byte sq, c; ushort n; var poll = Read(s, out sq, out c, out n);
                if (poll == null) { if (run) F("8501 server đóng"); return; }
                if (c != 0x10 || n == 0 || poll.Length < 1 || poll[0] != 1) F("8501 poll sai");
                byte[] data = new byte[0]; ushort cnt = 0;
                if ((DateTime.Now - last).TotalSeconds >= ShotEvery)
                {
                    last = DateTime.Now; Counter++; cnt = 1;
                    string csv = Counter + ",  " + ShotEvery.ToString("0.0") + ", 3.659, " + (27 + rnd.NextDouble()).ToString("0.00") + ", 3.66, 0.00, " + (3.2 + rnd.NextDouble() / 5).ToString("0.00") +
                                 ", 3.35, 22.00, 160.00, " + (235.5 + rnd.NextDouble()).ToString("0.00") + ", 0.0, 290.0, 290.0, 275.0, 270.0, 53.6, , 0, 1, 1";
                    data = Rec(1, 0, csv);
                }
                s.Send(Build(sq, 0x10, cnt, data));
                var ack = Read(s, out sq, out c, out n);
                if (ack != null && c == 0x10 && n != 0 && ack.Length == 2 && ack[0] == 0 && ack[1] == 0) { if (cnt > 0) P("8501 shot " + Counter + " được ACK"); }
                else F("8501 ACK sai");
            }
        }
        catch (Exception ex) { if (run) F("8501 " + ex.Message); }
    }
    static void Async()
    {
        try
        {
            var s = Conn(8502, 0x11); byte seq = 1; int k = 0;
            var first = new List<byte[]> { Rec(10, 0, ""), Rec(5, 0, string.Join(",", Items)), Rec(9, 0, "1,A73,OPERATE"), Rec(11, 0, "CLOCK3 9/3"), Rec(4, 0, "115") };
            while (run)
            {
                byte[] d = k < first.Count ? first[k] : Rec(0xFF, 0xFF, ""); k++;
                s.Send(Build(seq, 0x11, 1, d));
                byte sq, c; ushort n; var ack = Read(s, out sq, out c, out n);
                if (ack != null && sq == seq && c == 0x11 && ack.Length == 2 && ack[0] == 0) { if (k <= first.Count) P("8502 record " + d[0] + " ACK"); } else F("8502 ACK sai");
                seq = (byte)(seq == 255 ? 1 : seq + 1);
                Thread.Sleep(k <= first.Count ? 200 : 3000);
            }
        }
        catch (Exception ex) { if (run) F("8502 " + ex.Message); }
    }
    static void Dtp()
    {
        try
        {
            var s = Conn(8504, 0x12); Conn(8505, 0x12);
            var txt = Encoding.Unicode.GetBytes("MOLD-A,COND01,2026/11/26,REV1\0"); var d = new byte[0x16 + txt.Length]; d[0] = 0x10; d[2] = 1; txt.CopyTo(d, 0x16);
            var f = Build(7, 0x12, 1, d); var f2 = new byte[f.Length + 30]; f.CopyTo(f2, 0); s.Send(f2);
            byte sq, c; ushort n; var r = Read(s, out sq, out c, out n);
            if (r != null && sq == 7 && r.Length >= 0x16 && r[2] == 2 && r[8] == 0 && r[9] == 0) P("8504 upload trả OK"); else F("8504 upload sai");
            f = Build(8, 0x13, 1, d); f2 = new byte[f.Length + 30]; f.CopyTo(f2, 0); s.Send(f2);
            r = Read(s, out sq, out c, out n);
            if (r != null && sq == 8 && r[8] == 0xFC && r[9] == 0xFF) P("8504 xin tải xuống bị từ chối FFFC"); else F("8504 download sai");
            while (run) Thread.Sleep(200);
        }
        catch (Exception ex) { if (run) F("8504 " + ex.Message); }
    }
    static int Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        for (int i = 0; i < a.Length; i++) { if (a[i] == "--giay") Seconds = int.Parse(a[++i]); else if (a[i] == "--shot") ShotEvery = int.Parse(a[++i]); else if (a[i] == "--dem") Counter = long.Parse(a[++i]); else Host = a[i]; }
        var ts = new[] { new Thread(Sync), new Thread(Async), new Thread(Dtp) };
        foreach (var t in ts) { t.IsBackground = true; t.Start(); }
        Thread.Sleep(Seconds * 1000); run = false; Thread.Sleep(300);
        Console.WriteLine("KET QUA: " + ok + " dung, " + fail + " sai, bo dem cuoi " + Counter);
        return fail == 0 ? 0 : 1;
    }
}
