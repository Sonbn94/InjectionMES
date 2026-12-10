// AN TOAN (BAT BUOC):
// Cong cu CHI duoc gui xuong may: handshake 0x0100, poll 0x0020, va ACK (MsgType=2)
// cho goi may tu day len. TUYET DOI KHONG gui 0x2000 (ghi file khuon),
// 0x0080 (SCHEDULE...), 0x1000, 0x0800 hay bat ky lenh nao khac.
// Khong ghi DB, khong dung file ngoai thu muc --out.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Mold24Tool
{
    internal class Block
    {
        public uint Cmd;
        public uint SubCmd;
        public int Status;
        public byte[] Data;
    }

    internal class Frame
    {
        public int MsgType;
        public uint Cmd;
        public int Status;
        public uint BlockCount;
        public List<Block> Blocks = new List<Block>();
        public byte[] Raw = new byte[0];
        public bool ProtocolError;
        public bool InvalidBlocks;
    }

    internal class FieldDef
    {
        public readonly string Ten;
        public readonly int AsciiOffset;
        public readonly int AsciiLen;
        public readonly int BinOffset; // tinh tu 2052, -1 neu khong co
        public readonly string BinKieu; // "i16", "u16", "i32", "u8"
        public readonly decimal HeSo;
        public readonly int BinMask; // 0 = khong mask

        public FieldDef(string ten, int asciiOffset, int asciiLen, int binOffset, string binKieu, decimal heSo, int binMask = 0)
        {
            Ten = ten;
            AsciiOffset = asciiOffset;
            AsciiLen = asciiLen;
            BinOffset = binOffset;
            BinKieu = binKieu;
            HeSo = heSo;
            BinMask = binMask;
        }
    }

    internal class Session
    {
        public readonly TcpClient Client;
        public readonly NetworkStream Stream;
        public readonly string RemoteEndpoint;
        public readonly object SendLock = new object();
        public volatile bool Closed;
        public volatile bool Handshaked;
        public volatile bool AwaitingPollReply;
        public long LastPollTicks;
        public bool WarnedPollTimeout;

        public Session(TcpClient client, string remoteEndpoint)
        {
            Client = client;
            Stream = client.GetStream();
            RemoteEndpoint = remoteEndpoint;
        }

        public void Close()
        {
            Closed = true;
            try { Stream.Close(); } catch { }
            try { Client.Close(); } catch { }
        }
    }

    internal static class Program
    {
        // BANG TAM - thay khi co bang day du (theo muc 5.3 tai lieu giao thuc)
        private static readonly FieldDef[] BangTruong = new FieldDef[]
        {
            new FieldDef("TrangThai", 0, 2, 264, "u8", 1m, 0x7F),
            new FieldDef("TS1", 2, 6, 0, "i32", 1m),
            new FieldDef("TS2", 8, 6, 4, "i32", 1m),
            new FieldDef("TS3", 14, 6, 116, "i32", 1m),
            new FieldDef("TS4", 20, 6, 12, "i32", 1m),
            new FieldDef("TS5", 26, 6, 8, "i32", 1m),
            new FieldDef("TSPhu", 32, 6, 52, "u16", 1m),
            new FieldDef("Dem1", 38, 8, 288, "i32", 1m),
            new FieldDef("Dem2", 46, 8, 292, "i32", 1m),
            new FieldDef("Dem3", 54, 8, 296, "i32", 1m),
            new FieldDef("Dem4", 62, 8, 316, "i32", 1m),
            new FieldDef("TS6", 74, 6, 28, "i32", 1m),
            new FieldDef("Nhiet1", 84, 6, 576, "i16", 0.1m),
            new FieldDef("Nhiet2", 90, 6, 580, "i16", 0.1m),
            new FieldDef("Nhiet3", 96, 6, 512, "i16", 0.1m),
            new FieldDef("Nhiet4", 102, 6, 516, "i16", 0.1m),
            new FieldDef("Nhiet5", 108, 6, 524, "i16", 0.1m),
            new FieldDef("Nhiet6", 114, 6, 528, "i16", 0.1m),
            new FieldDef("Nhiet7", 120, 6, 532, "i16", 0.1m),
            new FieldDef("Nhiet8", 126, 6, 536, "i16", 0.1m),
            new FieldDef("Nhiet9", 132, 6, 540, "i16", 0.1m),
            new FieldDef("Nhiet10", 138, 6, 548, "i16", 0.1m),
            new FieldDef("TS7", 144, 6, 16, "i32", 1m),
            new FieldDef("Dem5", 154, 8, 312, "i32", 1m),
            new FieldDef("Dem6", 162, 8, 304, "i32", 1m),
            new FieldDef("Nhiet11", 234, 6, 584, "i16", 0.1m),
            new FieldDef("Nhiet12", 240, 6, 588, "i16", 0.1m),
            new FieldDef("Nhiet13", 426, 6, 592, "i16", 0.1m),
            new FieldDef("Nhiet14", 432, 6, 596, "i16", 0.1m)
        };

        private static readonly object _logLock = new object();
        private static readonly object _dataLock = new object();
        private static readonly object _sessionLock = new object();
        private static readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);

        private static int _port = 9100;
        private static string _filterIp = "";
        private static int _pollMs = 1000;
        private static int _seconds = 300;
        private static string _outDir = "";
        private static int _minor = 12;
        private static int _tempUnit = 0; // A-03 thuc te: 0 = may doi sang C x10; 1 = giu tho F x10
        private static bool _hexLog;
        private static bool _selfTest;
        private static bool _giaLap;

        private static StreamWriter _logWriter;
        private static StreamWriter _csvWriter;
        private static bool _csvHeaderWritten;
        private static Session _activeSession;

        // Thong ke tong ket
        private static int _connCount;
        private static bool _everHandshaked;
        private static int _count0020;
        private static int _promoniChangeCount;
        private static readonly Dictionary<uint, int> _pushCounts = new Dictionary<uint, int>();

        // Trang thai giai ma 0x0020
        private static bool _savedAsciiDau;
        private static int _actualBinCount;
        private static byte[] _prevPromoni;
        private static byte[] _prevActual;
        private static DateTime _lastActualDiffUtc = DateTime.MinValue;
        private static DateTime _lastConsoleSummaryUtc = DateTime.MinValue;

        // Trang thai kiem tra gia lap
        private static volatile bool _simAckKeepAliveOk;
        private static volatile bool _simAckPcDateOk;

        static int Main(string[] args)
        {
            if (!ParseArgs(args))
                return 1;

            if (_selfTest)
                return RunSelfTest() ? 0 : 1;

            if (string.IsNullOrEmpty(_outDir))
                _outDir = Path.Combine(Path.GetTempPath(), "cc_mold24", "run_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));

            Directory.CreateDirectory(_outDir);

            string logPath = Path.Combine(_outDir, "log.txt");
            _logWriter = new StreamWriter(logPath, true, new UTF8Encoding(true));
            _logWriter.AutoFlush = true;

            Console.CancelKeyPress += delegate (object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                Log("Nhan Ctrl+C, dang dung gon...");
                _stopEvent.Set();
            };

            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Any, _port);
                listener.Start();
            }
            catch (Exception ex)
            {
                string msg = "LOI khong mo duoc cong TCP " + _port + ": " + ex.Message;
                Console.Error.WriteLine(msg);
                try { Log(msg); } catch { }
                CloseWriters();
                return 2;
            }

            Log("Lang nghe TCP port " + _port + ", filterIp=" + (string.IsNullOrEmpty(_filterIp) ? "(moi IP)" : _filterIp) +
                ", poll=" + _pollMs + "ms, seconds=" + _seconds + ", minor=" + _minor + ", tempunit=" + _tempUnit);
            Log("Thu muc ket qua: " + _outDir);

            Thread acceptThread = new Thread(delegate () { AcceptLoop(listener); });
            acceptThread.IsBackground = true;
            acceptThread.Start();

            if (_giaLap)
            {
                Thread simThread = new Thread(RunSimClient);
                simThread.IsBackground = true;
                simThread.Start();
            }

            if (_seconds > 0)
            {
                if (!_stopEvent.WaitOne(_seconds * 1000))
                    Log("Het thoi gian chay " + _seconds + "s, dang dung...");
                _stopEvent.Set();
            }
            else
            {
                _stopEvent.WaitOne();
            }

            try { listener.Stop(); } catch { }
            lock (_sessionLock)
            {
                if (_activeSession != null)
                {
                    _activeSession.Close();
                    _activeSession = null;
                }
            }

            try { acceptThread.Join(1500); } catch { }
            PrintSummary();
            CloseWriters();
            return 0;
        }

        private static bool ParseArgs(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--selftest") { _selfTest = true; }
                else if (a == "--hex") { _hexLog = true; }
                else if (a == "--giaLap") { _giaLap = true; }
                else if (a == "--port" && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out _port) || _port <= 0 || _port > 65535)
                    {
                        Console.Error.WriteLine("Tham so --port khong hop le.");
                        return false;
                    }
                }
                else if (a == "--ip" && i + 1 < args.Length) { _filterIp = args[++i].Trim(); }
                else if (a == "--poll" && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out _pollMs))
                    {
                        Console.Error.WriteLine("Tham so --poll khong hop le.");
                        return false;
                    }
                    if (_pollMs < 200) _pollMs = 200;
                }
                else if (a == "--seconds" && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out _seconds) || _seconds < 0)
                    {
                        Console.Error.WriteLine("Tham so --seconds khong hop le.");
                        return false;
                    }
                }
                else if (a == "--out" && i + 1 < args.Length) { _outDir = args[++i]; }
                else if (a == "--minor" && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out _minor) || _minor < 0)
                    {
                        Console.Error.WriteLine("Tham so --minor khong hop le.");
                        return false;
                    }
                }
                else if (a == "--tempunit" && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out _tempUnit) || _tempUnit < 0 || _tempUnit > 255)
                    {
                        Console.Error.WriteLine("Tham so --tempunit khong hop le.");
                        return false;
                    }
                }
                else if (a == "-h" || a == "--help")
                {
                    Console.WriteLine("ThuMold24.exe [--port 9100] [--ip 192.168.10.13] [--poll 1000] [--seconds 300] [--out <thu muc>] [--minor 12] [--tempunit 0] [--hex] [--selftest] [--giaLap]");
                    return false;
                }
                else
                {
                    Console.Error.WriteLine("Tham so khong hop le hoac thieu gia tri: " + a);
                    return false;
                }
            }
            return true;
        }

        // --- Lop khung Little-Endian & Framing ---
        private static uint U32(byte[] b, int off)
        {
            return (uint)(b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24));
        }

        private static int I32(byte[] b, int off)
        {
            return unchecked((int)U32(b, off));
        }

        private static ushort U16(byte[] b, int off)
        {
            return (ushort)(b[off] | (b[off + 1] << 8));
        }

        private static short I16(byte[] b, int off)
        {
            return unchecked((short)U16(b, off));
        }

        private static void WriteU32(byte[] b, int off, uint v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteI32(byte[] b, int off, int v)
        {
            WriteU32(b, off, unchecked((uint)v));
        }

        private static void WriteI16(byte[] b, int off, short v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static void WriteDelim(byte[] b, int off)
        {
            b[off] = 0x3B;
            b[off + 1] = 0x3B;
            b[off + 2] = 0x3B;
            b[off + 3] = 0x3B;
        }

        private static bool HasDelim(byte[] b, int off)
        {
            return off + 4 <= b.Length && b[off] == 0x3B && b[off + 1] == 0x3B && b[off + 2] == 0x3B && b[off + 3] == 0x3B;
        }

        private static byte[] BuildFrame(int msgType, uint cmd, int status, List<Block> blocks)
        {
            int blkCount = blocks == null ? 0 : blocks.Count;
            int totalLen = 24;
            if (blocks != null)
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    int dlen = blocks[i].Data == null ? 0 : blocks[i].Data.Length;
                    totalLen += 20 + dlen;
                }
            }

            byte[] buf = new byte[totalLen];
            WriteU32(buf, 0, (uint)totalLen);
            WriteI32(buf, 4, msgType);
            WriteU32(buf, 8, cmd);
            WriteI32(buf, 12, status);
            WriteU32(buf, 16, (uint)blkCount);
            WriteDelim(buf, 20);

            int pos = 24;
            if (blocks != null)
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    Block blk = blocks[i];
                    byte[] data = blk.Data ?? new byte[0];
                    int blkLen = 20 + data.Length;
                    WriteU32(buf, pos, (uint)blkLen);
                    WriteU32(buf, pos + 4, cmd);
                    WriteU32(buf, pos + 8, blk.SubCmd);
                    WriteI32(buf, pos + 12, blk.Status);
                    if (data.Length > 0)
                        Buffer.BlockCopy(data, 0, buf, pos + 16, data.Length);
                    WriteDelim(buf, pos + 16 + data.Length);
                    pos += blkLen;
                }
            }
            return buf;
        }

        private static bool ReadExact(NetworkStream ns, byte[] buf, int offset, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = ns.Read(buf, offset + got, count - got);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        private static Frame ReadFrame(NetworkStream ns, string tag)
        {
            byte[] lenBuf = new byte[4];
            if (!ReadExact(ns, lenBuf, 0, 4))
                return null;

            uint totalLen = U32(lenBuf, 0);
            if (totalLen < 24 || totalLen > 0x4E000)
            {
                Log(tag + " LOI do dai goi khong hop le: " + totalLen + " (0x" + totalLen.ToString("X") + "), dong ket noi.");
                return new Frame { ProtocolError = true };
            }

            byte[] raw = new byte[totalLen];
            Buffer.BlockCopy(lenBuf, 0, raw, 0, 4);
            if (!ReadExact(ns, raw, 4, (int)totalLen - 4))
                return null;

            Frame f = new Frame();
            f.Raw = raw;
            f.MsgType = I32(raw, 4);
            f.Cmd = U32(raw, 8);
            f.Status = I32(raw, 12);
            f.BlockCount = U32(raw, 16);

            if (!HasDelim(raw, 20))
                Log(tag + " CANH BAO header thieu delimiter ;;;;");

            if (f.BlockCount > 5)
            {
                Log(tag + " LOI BlockCount=" + f.BlockCount + " > 5, bo goi.");
                f.InvalidBlocks = true;
                return f;
            }

            int pos = 24;
            for (uint i = 0; i < f.BlockCount; i++)
            {
                if (pos + 20 > raw.Length)
                {
                    Log(tag + " LOI block #" + i + " vuot do dai goi, bo goi.");
                    f.InvalidBlocks = true;
                    return f;
                }

                uint blkLen = U32(raw, pos);
                if (blkLen < 20 || pos + blkLen > raw.Length)
                {
                    Log(tag + " LOI BlockTotalLen=" + blkLen + " tai block #" + i + ", bo goi.");
                    f.InvalidBlocks = true;
                    return f;
                }

                int dataLen = (int)(blkLen - 20);
                Block blk = new Block();
                blk.Cmd = U32(raw, pos + 4);
                blk.SubCmd = U32(raw, pos + 8);
                blk.Status = I32(raw, pos + 12);
                blk.Data = new byte[dataLen];
                if (dataLen > 0)
                    Buffer.BlockCopy(raw, pos + 16, blk.Data, 0, dataLen);

                if (!HasDelim(raw, pos + 16 + dataLen))
                    Log(tag + " CANH BAO block #" + i + " thieu delimiter ;;;;");

                f.Blocks.Add(blk);
                pos += (int)blkLen;
            }

            return f;
        }

        // --- Xay dung goi chi trong pham vi AN TOAN ---
        private static byte[] BuildHandshakeFrame(int minor, int tempUnit)
        {
            byte[] payload = new byte[28];
            WriteU32(payload, 0, 2);
            WriteU32(payload, 4, (uint)minor);
            WriteU32(payload, 8, 0);
            WriteU32(payload, 12, 0);
            WriteI32(payload, 16, 1); // EnableFlag = 1
            payload[23] = (byte)tempUnit;

            List<Block> blocks = new List<Block>();
            blocks.Add(new Block { Cmd = 0x0100, SubCmd = 0, Status = 0, Data = payload });
            return BuildFrame(1, 0x0100, 0, blocks);
        }

        private static byte[] BuildPoll0020Frame()
        {
            return BuildFrame(1, 0x0020, 0, null);
        }

        private static bool RunSelfTest()
        {
            string expectedHsHex =
                "48 00 00 00  01 00 00 00  00 01 00 00  00 00 00 00  01 00 00 00  3B 3B 3B 3B " +
                "30 00 00 00  00 01 00 00  00 00 00 00  00 00 00 00 " +
                "02 00 00 00  0C 00 00 00  00 00 00 00  00 00 00 00  01 00 00 00  00 00 00 01  00 00 00 00 " +
                "3B 3B 3B 3B";
            string expectedPollHex =
                "18 00 00 00  01 00 00 00  20 00 00 00  00 00 00 00  00 00 00 00  3B 3B 3B 3B";

            byte[] expHs = ParseHex(expectedHsHex);
            byte[] gotHs = BuildHandshakeFrame(12, 1);
            byte[] expPoll = ParseHex(expectedPollHex);
            byte[] gotPoll = BuildPoll0020Frame();

            bool okHs = expHs.SequenceEqual(gotHs);
            bool okPoll = expPoll.SequenceEqual(gotPoll);
            if (okHs && okPoll)
            {
                Console.WriteLine("[OK] SELFTEST");
                return true;
            }

            Console.WriteLine("[LOI] SELFTEST (Handshake=" + okHs + ", Poll=" + okPoll + ")");
            if (!okHs)
            {
                Console.WriteLine("  Exp HS: " + HexSlice(expHs, expHs.Length));
                Console.WriteLine("  Got HS: " + HexSlice(gotHs, gotHs.Length));
            }
            if (!okPoll)
            {
                Console.WriteLine("  Exp Poll: " + HexSlice(expPoll, expPoll.Length));
                Console.WriteLine("  Got Poll: " + HexSlice(gotPoll, gotPoll.Length));
            }
            return false;
        }

        // --- Vong chap nhan va quan ly phien ---
        private static void AcceptLoop(TcpListener listener)
        {
            while (!_stopEvent.WaitOne(0))
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!_stopEvent.WaitOne(0))
                        Log("LOI Accept: " + ex.Message);
                    break;
                }

                IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
                string ipStr = ep != null ? ep.Address.ToString() : "?";
                string epStr = ep != null ? (ipStr + ":" + ep.Port) : "?";

                if (!string.IsNullOrEmpty(_filterIp) && !string.Equals(ipStr, _filterIp, StringComparison.OrdinalIgnoreCase))
                {
                    Log("TU CHOI ket noi tu " + epStr + " (chi nhan " + _filterIp + ")");
                    try { client.Close(); } catch { }
                    continue;
                }

                client.ReceiveTimeout = 30000;
                client.SendTimeout = 10000;
                client.NoDelay = true;

                Session newSession = new Session(client, epStr);
                lock (_sessionLock)
                {
                    if (_activeSession != null)
                    {
                        Log("Co ket noi moi " + epStr + ", dong phien cu " + _activeSession.RemoteEndpoint);
                        _activeSession.Close();
                    }
                    _activeSession = newSession;
                    _connCount++;
                }

                Log("KET NOI tu " + epStr);

                Thread readThread = new Thread(delegate () { SessionReadLoop(newSession); });
                readThread.IsBackground = true;
                readThread.Start();

                Thread pollThread = new Thread(delegate () { SessionPollLoop(newSession); });
                pollThread.IsBackground = true;
                pollThread.Start();
            }
        }

        private static bool SendPacket(Session s, byte[] data, int msgType, uint cmd, int status, int blockCount)
        {
            if (s.Closed) return false;
            try
            {
                lock (s.SendLock)
                {
                    if (s.Closed) return false;
                    s.Stream.Write(data, 0, data.Length);
                    s.Stream.Flush();
                }
                LogPacket("GUI", msgType, cmd, status, blockCount, data.Length, data);
                return true;
            }
            catch (Exception ex)
            {
                Log("LOI gui toi " + s.RemoteEndpoint + ": " + ex.Message);
                return false;
            }
        }

        private static void SessionReadLoop(Session s)
        {
            try
            {
                byte[] hs = BuildHandshakeFrame(_minor, _tempUnit);
                if (!SendPacket(s, hs, 1, 0x0100, 0, 1))
                {
                    s.Close();
                    return;
                }

                while (!s.Closed && !_stopEvent.WaitOne(0))
                {
                    Frame f = ReadFrame(s.Stream, "[NHAN]");
                    if (f == null)
                    {
                        Log("May " + s.RemoteEndpoint + " da dong ket noi.");
                        break;
                    }
                    if (f.ProtocolError)
                        break;
                    if (f.InvalidBlocks)
                        continue;

                    LogPacket("NHAN", f.MsgType, f.Cmd, f.Status, (int)f.BlockCount, f.Raw.Length, f.Raw);
                    HandleServerFrame(s, f);
                }
            }
            catch (IOException ex)
            {
                if (!s.Closed && !_stopEvent.WaitOne(0))
                    Log("Ngat ket noi doc tu " + s.RemoteEndpoint + ": " + ex.Message);
            }
            catch (Exception ex)
            {
                if (!s.Closed && !_stopEvent.WaitOne(0))
                    Log("LOI doc tu " + s.RemoteEndpoint + ": " + ex.Message);
            }
            finally
            {
                s.Close();
            }
        }

        private static void SessionPollLoop(Session s)
        {
            try
            {
                while (!s.Closed && !_stopEvent.WaitOne(0) && !s.Handshaked)
                {
                    if (_stopEvent.WaitOne(50)) return;
                }

                while (!s.Closed && !_stopEvent.WaitOne(0))
                {
                    if (s.AwaitingPollReply)
                    {
                        double elapsedMs = (DateTime.UtcNow - new DateTime(Interlocked.Read(ref s.LastPollTicks), DateTimeKind.Utc)).TotalMilliseconds;
                        if (elapsedMs >= 5000 && !s.WarnedPollTimeout)
                        {
                            s.WarnedPollTimeout = true;
                            Log("CANH BAO chua co tra loi 0x0020 sau 5s, van gui tiep.");
                        }
                    }

                    byte[] poll = BuildPoll0020Frame();
                    s.AwaitingPollReply = true;
                    Interlocked.Exchange(ref s.LastPollTicks, DateTime.UtcNow.Ticks);
                    s.WarnedPollTimeout = false;

                    if (!SendPacket(s, poll, 1, 0x0020, 0, 0))
                    {
                        Log("Dung poll cho phien " + s.RemoteEndpoint + " do loi gui.");
                        break;
                    }

                    if (_stopEvent.WaitOne(_pollMs))
                        break;
                }
            }
            catch (Exception ex)
            {
                if (!s.Closed && !_stopEvent.WaitOne(0))
                    Log("LOI luong poll " + s.RemoteEndpoint + ": " + ex.Message);
            }
        }

        private static void HandleServerFrame(Session s, Frame f)
        {
            if (f.MsgType == 2 && f.Cmd == 0x0100)
            {
                if (f.Status != 0)
                    Log("LOI handshake Status=" + f.Status);

                if (f.Blocks.Count > 0 && f.Blocks[0].Data.Length >= 52)
                {
                    byte[] d = f.Blocks[0].Data;
                    uint machineId = U32(d, 0);
                    uint mcInfo = U32(d, 4);
                    string cfgHex = HexSlice(d, 8, 8);
                    uint v0 = U32(d, 16);
                    uint v1 = U32(d, 20);
                    uint v2 = U32(d, 24);
                    uint v3 = U32(d, 28);
                    string orderCode = Encoding.ASCII.GetString(d, 32, 16).Trim('\0', ' ');
                    uint const480 = U32(d, 48);

                    string hsText = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "MachineId={0} McInfo4_7=0x{1:X8} Cfg=[{2}] ClientVer={3}.{4}.{5}.{6} OrderCode=\"{7}\" Const={8}",
                        machineId, mcInfo, cfgHex, v0, v1, v2, v3, orderCode, const480);

                    Log("HANDSHAKE OK: " + hsText);
                    File.WriteAllText(Path.Combine(_outDir, "handshake.txt"), hsText + Environment.NewLine, new UTF8Encoding(true));
                    s.Handshaked = true;
                    _everHandshaked = true;
                }
                else
                {
                    Log("LOI handshake thieu du lieu 52 byte.");
                }
            }
            else if (f.MsgType == 2 && f.Cmd == 0x0020)
            {
                s.AwaitingPollReply = false;
                s.WarnedPollTimeout = false;
                if (f.Status != 0)
                {
                    Log("CANH BAO 0x0020 Status=" + f.Status);
                }
                if (f.Blocks.Count > 0)
                {
                    Interlocked.Increment(ref _count0020);
                    Decode0020(f.Blocks[0].Data);
                }
                else
                {
                    Log("CANH BAO 0x0020 khong co block du lieu.");
                }
            }
            else if (f.MsgType == 1)
            {
                lock (_dataLock)
                {
                    int cur;
                    _pushCounts.TryGetValue(f.Cmd, out cur);
                    _pushCounts[f.Cmd] = cur + 1;
                }

                uint sub = f.Blocks.Count > 0 ? f.Blocks[0].SubCmd : 0u;
                byte[] payload = f.Blocks.Count > 0 ? f.Blocks[0].Data : new byte[0];
                string asciiHead = PrintableAscii(payload, 0, Math.Min(16, payload.Length));
                Log(string.Format("MAY DAY 0x{0:X} sub={1} len={2} head=\"{3}\"", f.Cmd, sub, payload.Length, asciiHead));

                string binName = string.Format("push_{0:X4}_{1}_{2}.bin", f.Cmd, sub, DateTime.Now.ToString("HHmmss_fff"));
                File.WriteAllBytes(Path.Combine(_outDir, binName), payload);

                if (f.Cmd == 0x0400)
                {
                    byte[] ackPayload = sub == 71
                        ? Encoding.ASCII.GetBytes(DateTime.Now.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + " ")
                        : new byte[0];
                    List<Block> ackBlocks = new List<Block>();
                    ackBlocks.Add(new Block { Cmd = 0x0400, SubCmd = sub, Status = 0, Data = ackPayload });
                    byte[] ack = BuildFrame(2, 0x0400, 0, ackBlocks);
                    SendPacket(s, ack, 2, 0x0400, 0, 1);
                }
                else
                {
                    byte[] ack = BuildFrame(2, f.Cmd, 0, null);
                    SendPacket(s, ack, 2, f.Cmd, 0, 0);
                }
            }
            else
            {
                Log("GOI KHAC: " + HexSlice(f.Raw, Math.Min(64, f.Raw.Length)));
            }
        }

        // --- Giai ma 0x0020 ---
        private static void Decode0020(byte[] payload)
        {
            if (payload.Length != 10000)
                Log("CANH BAO payload 0x0020 dai " + payload.Length + " byte (chuan 10000).");

            lock (_dataLock)
            {
                DateTime nowLocal = DateTime.Now;
                DateTime nowUtc = DateTime.UtcNow;
                string tsStamp = nowLocal.ToString("HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture);

                if (!_savedAsciiDau && payload.Length > 0)
                {
                    _savedAsciiDau = true;
                    SaveAsciiDump(payload, Path.Combine(_outDir, "ascii_dau.txt"));
                }

                bool promoniChanged = ProcessPromoniDiff(payload, nowLocal);
                ProcessActualDiff(payload, nowLocal, nowUtc);

                if ((_count0020 == 1 || promoniChanged) && _actualBinCount < 200)
                {
                    _actualBinCount++;
                    File.WriteAllBytes(Path.Combine(_outDir, "actual_" + tsStamp + ".bin"), payload);
                }

                WriteCsvRow(payload, nowLocal);
                PrintPeriodicSummary(payload, nowUtc);
            }
        }

        private static void SaveAsciiDump(byte[] payload, string path)
        {
            int maxLen = Math.Min(1024, payload.Length);
            StringBuilder sb = new StringBuilder();
            for (int off = 0; off < maxLen; off += 64)
            {
                int chunk = Math.Min(64, maxLen - off);
                sb.AppendFormat("{0:D4}: {1}", off, PrintableAscii(payload, off, chunk));
                sb.AppendLine();
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static bool ProcessPromoniDiff(byte[] payload, DateTime nowLocal)
        {
            const int promoniStart = 4100;
            const int promoniLen = 4012; // 4100..8111
            if (payload.Length < promoniStart + 4) return false;

            int len = Math.Min(promoniLen, payload.Length - promoniStart);
            byte[] cur = new byte[len];
            Buffer.BlockCopy(payload, promoniStart, cur, 0, len);

            if (_prevPromoni == null || _prevPromoni.Length != len)
            {
                _prevPromoni = cur;
                return false;
            }

            if (cur.SequenceEqual(_prevPromoni))
                return false;

            _promoniChangeCount++;
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("=== {0} (lan doi #{1}) ===", nowLocal.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture), _promoniChangeCount);
            sb.AppendLine();

            int lines = 0;
            for (int o = 0; o + 4 <= len && lines < 300; o += 4)
            {
                int oldV = I32(_prevPromoni, o);
                int newV = I32(cur, o);
                if (oldV != newV)
                {
                    sb.AppendFormat("  I32 +{0:D4}: {1} -> {2}", o, oldV, newV);
                    sb.AppendLine();
                    lines++;
                }
            }
            for (int o = 0; o + 2 <= len && lines < 300; o += 2)
            {
                short oldV = I16(_prevPromoni, o);
                short newV = I16(cur, o);
                if (oldV != newV)
                {
                    sb.AppendFormat("  I16 +{0:D4}: {1} -> {2}", o, oldV, newV);
                    sb.AppendLine();
                    lines++;
                }
            }
            if (lines >= 300)
                sb.AppendLine("  ... (gioi han 300 dong)");

            File.AppendAllText(Path.Combine(_outDir, "promoni_doi.txt"), sb.ToString(), new UTF8Encoding(true));
            _prevPromoni = cur;
            return true;
        }

        private static void ProcessActualDiff(byte[] payload, DateTime nowLocal, DateTime nowUtc)
        {
            const int actualStart = 2052;
            const int actualLen = 1024; // 2052..3075
            if (payload.Length < actualStart + 2) return;

            int len = Math.Min(actualLen, payload.Length - actualStart);
            byte[] cur = new byte[len];
            Buffer.BlockCopy(payload, actualStart, cur, 0, len);

            if (_prevActual == null || _prevActual.Length != len)
            {
                _prevActual = cur;
                return;
            }

            if (cur.SequenceEqual(_prevActual))
                return;

            if ((nowUtc - _lastActualDiffUtc).TotalSeconds < 10.0)
                return;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("=== {0} ===", nowLocal.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture));
            sb.AppendLine();

            int lines = 0;
            for (int o = 0; o + 2 <= len && lines < 300; o += 2)
            {
                short oldV = I16(_prevActual, o);
                short newV = I16(cur, o);
                if (oldV != newV)
                {
                    sb.AppendFormat("  I16 +{0:D4}: {1} -> {2}", o, oldV, newV);
                    sb.AppendLine();
                    lines++;
                }
            }
            if (lines > 0)
            {
                File.AppendAllText(Path.Combine(_outDir, "actual_doi.txt"), sb.ToString(), new UTF8Encoding(true));
                _lastActualDiffUtc = nowUtc;
                _prevActual = cur;
            }
        }

        private static string ReadAsciiField(byte[] payload, FieldDef f)
        {
            if (f.AsciiOffset < 0 || f.AsciiOffset + f.AsciiLen > payload.Length)
                return "";
            return Encoding.ASCII.GetString(payload, f.AsciiOffset, f.AsciiLen).Trim('\0', ' ');
        }

        private static string ReadBinField(byte[] payload, FieldDef f)
        {
            if (f.BinOffset < 0) return "";
            int off = 2052 + f.BinOffset;
            long rawVal;
            if (f.BinKieu == "u8")
            {
                if (off + 1 > payload.Length) return "";
                rawVal = payload[off];
            }
            else if (f.BinKieu == "i16")
            {
                if (off + 2 > payload.Length) return "";
                rawVal = I16(payload, off);
            }
            else if (f.BinKieu == "u16")
            {
                if (off + 2 > payload.Length) return "";
                rawVal = U16(payload, off);
            }
            else if (f.BinKieu == "i32")
            {
                if (off + 4 > payload.Length) return "";
                rawVal = I32(payload, off);
            }
            else
            {
                return "";
            }

            if (f.BinMask != 0)
                rawVal = rawVal & f.BinMask;

            if (f.HeSo == 1m)
                return rawVal.ToString(System.Globalization.CultureInfo.InvariantCulture);

            decimal scaled = rawVal * f.HeSo;
            return scaled.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string CsvEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private static void WriteCsvRow(byte[] payload, DateTime nowLocal)
        {
            if (_csvWriter == null)
            {
                string csvPath = Path.Combine(_outDir, "du_lieu.csv");
                _csvWriter = new StreamWriter(csvPath, false, new UTF8Encoding(true));
                _csvWriter.AutoFlush = true;
            }

            if (!_csvHeaderWritten)
            {
                StringBuilder hdr = new StringBuilder("ThoiGian");
                for (int i = 0; i < BangTruong.Length; i++)
                {
                    hdr.Append(',').Append(BangTruong[i].Ten).Append("_ascii");
                    hdr.Append(',').Append(BangTruong[i].Ten).Append("_bin");
                }
                _csvWriter.WriteLine(hdr.ToString());
                _csvHeaderWritten = true;
            }

            StringBuilder row = new StringBuilder(nowLocal.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < BangTruong.Length; i++)
            {
                row.Append(',').Append(CsvEscape(ReadAsciiField(payload, BangTruong[i])));
                row.Append(',').Append(CsvEscape(ReadBinField(payload, BangTruong[i])));
            }
            _csvWriter.WriteLine(row.ToString());
        }

        private static void PrintPeriodicSummary(byte[] payload, DateTime nowUtc)
        {
            if (_lastConsoleSummaryUtc != DateTime.MinValue && (nowUtc - _lastConsoleSummaryUtc).TotalSeconds < 5.0)
                return;

            _lastConsoleSummaryUtc = nowUtc;
            string tt = ReadAsciiField(payload, BangTruong[0]); // TrangThai
            string dem1 = ReadAsciiField(payload, BangTruong[7]); // Dem1
            string n1 = ReadAsciiField(payload, BangTruong[12]); // Nhiet1
            string n2 = ReadAsciiField(payload, BangTruong[13]); // Nhiet2
            string n3 = ReadAsciiField(payload, BangTruong[14]); // Nhiet3
            string n4 = ReadAsciiField(payload, BangTruong[15]); // Nhiet4
            string n5 = ReadAsciiField(payload, BangTruong[16]); // Nhiet5

            Log(string.Format("DATA TrangThai={0} Dem1={1} Nhiet1={2} Nhiet2..5={3},{4},{5},{6}",
                tt, dem1, n1, n2, n3, n4, n5));
        }

        // --- Che do gia lap (--giaLap) ---
        private static void RunSimClient()
        {
            Thread.Sleep(150);
            if (_stopEvent.WaitOne(0)) return;

            try
            {
                using (TcpClient cli = new TcpClient())
                {
                    cli.Connect(IPAddress.Loopback, _port);
                    cli.ReceiveTimeout = 10000;
                    cli.NoDelay = true;
                    NetworkStream ns = cli.GetStream();
                    object simSendLock = new object();
                    int shotCounter = 0;

                    while (!_stopEvent.WaitOne(0))
                    {
                        Frame f = ReadFrame(ns, "[GIALAP]");
                        if (f == null || f.ProtocolError) break;
                        if (f.InvalidBlocks) continue;

                        if (f.MsgType == 1 && f.Cmd == 0x0100)
                        {
                            byte[] hsPayload = new byte[52];
                            WriteU32(hsPayload, 0, 3); // MachineId = 3
                            WriteU32(hsPayload, 4, 1);
                            hsPayload[11] = (byte)_tempUnit;
                            WriteU32(hsPayload, 16, 14);
                            WriteU32(hsPayload, 20, 0);
                            WriteU32(hsPayload, 24, 0);
                            WriteU32(hsPayload, 28, 0);
                            byte[] orderBytes = Encoding.ASCII.GetBytes("TEST");
                            Buffer.BlockCopy(orderBytes, 0, hsPayload, 32, orderBytes.Length);
                            WriteU32(hsPayload, 48, 480);

                            List<Block> blks = new List<Block>();
                            blks.Add(new Block { Cmd = 0x0100, SubCmd = 0, Status = 0, Data = hsPayload });
                            byte[] hsResp = BuildFrame(2, 0x0100, 0, blks);

                            lock (simSendLock)
                            {
                                ns.Write(hsResp, 0, hsResp.Length);
                                ns.Flush();
                            }

                            Thread simPushThread = new Thread(delegate ()
                            {
                                try
                                {
                                    Thread.Sleep(250);
                                    if (_stopEvent.WaitOne(0)) return;
                                    byte[] kaPayload = Encoding.ASCII.GetBytes("-DUMMY1-");
                                    List<Block> kaBlks = new List<Block>();
                                    kaBlks.Add(new Block { Cmd = 0x10000, SubCmd = 0, Status = 0, Data = kaPayload });
                                    byte[] kaFrame = BuildFrame(1, 0x10000, 0, kaBlks);
                                    lock (simSendLock)
                                    {
                                        ns.Write(kaFrame, 0, kaFrame.Length);
                                        ns.Flush();
                                    }

                                    Thread.Sleep(250);
                                    if (_stopEvent.WaitOne(0)) return;
                                    byte[] pcPayload = Encoding.ASCII.GetBytes("-PCDATE-");
                                    List<Block> pcBlks = new List<Block>();
                                    pcBlks.Add(new Block { Cmd = 0x0400, SubCmd = 71, Status = 0, Data = pcPayload });
                                    byte[] pcFrame = BuildFrame(1, 0x0400, 0, pcBlks);
                                    lock (simSendLock)
                                    {
                                        ns.Write(pcFrame, 0, pcFrame.Length);
                                        ns.Flush();
                                    }
                                }
                                catch { }
                            });
                            simPushThread.IsBackground = true;
                            simPushThread.Start();
                        }
                        else if (f.MsgType == 1 && f.Cmd == 0x0020)
                        {
                            shotCounter++;
                            byte[] p = new byte[10000];
                            for (int i = 0; i < 1024; i++) p[i] = 0x20;

                            WriteAsciiAt(p, 0, 2, "01");
                            WriteAsciiAt(p, 38, 8, shotCounter.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(8));
                            WriteAsciiAt(p, 84, 6, "  2150");
                            WriteAsciiAt(p, 90, 6, "  2100");
                            WriteAsciiAt(p, 96, 6, "  2050");
                            WriteAsciiAt(p, 102, 6, "  2000");
                            WriteAsciiAt(p, 108, 6, "  1950");

                            p[2052 + 264] = 1;
                            WriteI32(p, 2052 + 288, shotCounter);
                            WriteI16(p, 2052 + 576, 2150);

                            // promoni Int32 tai offset 0 tang 1 moi lan
                            WriteI32(p, 4100, shotCounter);

                            List<Block> blks = new List<Block>();
                            blks.Add(new Block { Cmd = 0x0020, SubCmd = 0, Status = 0, Data = p });
                            byte[] resp = BuildFrame(2, 0x0020, 0, blks);

                            lock (simSendLock)
                            {
                                ns.Write(resp, 0, resp.Length);
                                ns.Flush();
                            }
                        }
                        else if (f.MsgType == 2 && f.Cmd == 0x10000)
                        {
                            if (f.Status == 0 && f.BlockCount == 0)
                            {
                                _simAckKeepAliveOk = true;
                                Log("[GIALAP] Kiem ACK 0x10000 (-DUMMY1-) DUNG");
                            }
                        }
                        else if (f.MsgType == 2 && f.Cmd == 0x0400)
                        {
                            if (f.Status == 0 && f.Blocks.Count == 1 && f.Blocks[0].SubCmd == 71 && f.Blocks[0].Data.Length == 15)
                            {
                                _simAckPcDateOk = true;
                                string dateStr = Encoding.ASCII.GetString(f.Blocks[0].Data);
                                Log("[GIALAP] Kiem ACK 0x0400 sub=71 (-PCDATE-) DUNG: \"" + dateStr + "\"");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_stopEvent.WaitOne(0))
                    Log("[GIALAP] Ket thuc/loi: " + ex.Message);
            }
        }

        private static void WriteAsciiAt(byte[] buf, int offset, int len, string text)
        {
            byte[] b = Encoding.ASCII.GetBytes(text);
            int n = Math.Min(len, b.Length);
            Buffer.BlockCopy(b, 0, buf, offset, n);
        }

        // --- Tien ich log & tong ket ---
        private static void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + msg;
            lock (_logLock)
            {
                Console.WriteLine(line);
                if (_logWriter != null)
                {
                    try { _logWriter.WriteLine(line); } catch { }
                }
            }
        }

        private static void LogPacket(string dir, int msgType, uint cmd, int status, int blocks, int len, byte[] raw)
        {
            Log(string.Format("{0} type={1} cmd=0x{2:X} status={3} blocks={4} len={5}", dir, msgType, cmd, status, blocks, len));
            if (_hexLog && raw != null && raw.Length > 0)
                Log("  HEX: " + HexSlice(raw, Math.Min(96, raw.Length)));
        }

        private static void PrintSummary()
        {
            string pushSummary;
            lock (_dataLock)
            {
                if (_pushCounts.Count == 0)
                    pushSummary = "(khong)";
                else
                    pushSummary = string.Join(", ", _pushCounts.OrderBy(k => k.Key).Select(k => string.Format("0x{0:X}={1}", k.Key, k.Value)).ToArray());
            }

            Log("=== TONG KET ===");
            Log("So ket noi: " + _connCount + " | Da handshake: " + (_everHandshaked ? "CO" : "CHUA") +
                " | Goi 0x0020 nhan: " + _count0020 + " | Promoni doi: " + _promoniChangeCount);
            Log("Goi may day: " + pushSummary);
            if (_giaLap)
                Log("Kiem gia lap ACK: keep-alive=" + (_simAckKeepAliveOk ? "OK" : "LOI") + ", PCDATE=" + (_simAckPcDateOk ? "OK" : "LOI"));
            Log("Thu muc ket qua: " + _outDir);
        }

        private static void CloseWriters()
        {
            lock (_dataLock)
            {
                if (_csvWriter != null)
                {
                    try { _csvWriter.Close(); } catch { }
                    _csvWriter = null;
                }
            }
            lock (_logLock)
            {
                if (_logWriter != null)
                {
                    try { _logWriter.Close(); } catch { }
                    _logWriter = null;
                }
            }
        }

        private static string PrintableAscii(byte[] b, int off, int len)
        {
            char[] c = new char[len];
            for (int i = 0; i < len; i++)
            {
                byte v = b[off + i];
                c[i] = (v >= 0x20 && v <= 0x7E) ? (char)v : '.';
            }
            return new string(c);
        }

        private static string HexSlice(byte[] b, int len)
        {
            return HexSlice(b, 0, len);
        }

        private static string HexSlice(byte[] b, int off, int len)
        {
            int end = Math.Min(b.Length, off + len);
            StringBuilder sb = new StringBuilder((end - off) * 3);
            for (int i = off; i < end; i++)
            {
                if (i > off) sb.Append(' ');
                sb.Append(b[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static byte[] ParseHex(string hex)
        {
            List<byte> res = new List<byte>();
            string[] parts = hex.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
                res.Add(Convert.ToByte(parts[i], 16));
            return res.ToArray();
        }
    }
}
