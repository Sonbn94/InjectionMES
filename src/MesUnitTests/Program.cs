extern alias collector;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using collector::InjectionCollector.Core;
using collector::InjectionCollector.Drivers;
using MesWeb;

namespace MesUnitTests
{
    internal static class Program
    {
        static int _passed, _failed;

        static void Test(string name, Action body)
        {
            try
            {
                body();
                _passed++;
                Console.WriteLine("  [PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("  [FAIL] " + name + " -> " + ex.Message);
            }
        }

        static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        static void AssertEq<T>(T expected, T actual, string msg)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(msg + " (mong doi=" + expected + ", thuc te=" + actual + ")");
        }

        static void AssertNear(double expected, double actual, double eps, string msg)
        {
            if (Math.Abs(expected - actual) > eps)
                throw new Exception(msg + " (mong doi=" + expected + ", thuc te=" + actual + ")");
        }

        static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== InjectionMES C# Unit Tests (0 NuGet, khong can DB/PLC) ===");

            // 1. FocasItem.Decode & Apply (quy doi FANUC PMC)
            Test("FocasItem: giai ma Bit, Byte, Word, UWord, Long, Float, MsSec", () =>
            {
                var bitItem = new FocasItem { Bit = 5 };
                AssertEq(1.0, bitItem.Decode(new byte[] { 0x20 }, 0), "Bit 5 cua 0x20 phai la 1");
                AssertEq(0.0, bitItem.Decode(new byte[] { 0x1F }, 0), "Bit 5 cua 0x1F phai la 0");

                var uword = new FocasItem { DataType = FocasDataType.UWord };
                AssertEq(65000.0, uword.Decode(BitConverter.GetBytes((ushort)65000), 0), "UWord khong bi tran am");

                var word = new FocasItem { DataType = FocasDataType.Word };
                AssertEq(-120.0, word.Decode(BitConverter.GetBytes((short)-120), 0), "Word am");

                var lng = new FocasItem { DataType = FocasDataType.Long, Scale = 0.01 };
                AssertNear(123.45, lng.Decode(BitConverter.GetBytes(12345), 0), 1e-6, "Long * 0.01");

                // MsSec: 2 byte dau = ms (500), 2 byte sau = giay (12) => 12.5 s
                var msBuf = new byte[4];
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)500), 0, msBuf, 0, 2);
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)12), 0, msBuf, 2, 2);
                var msSec = new FocasItem { DataType = FocasDataType.MsSec };
                AssertNear(12.5, msSec.Decode(msBuf, 0), 1e-6, "MsSec 12s 500ms");
            });

            Test("FocasItem: bu ap suat truc vit D32 (he so (36/32)^2 = 1.265625) va lam tron", () =>
            {
                double factorD32 = Math.Pow(36.0 / 32.0, 2);
                var press = new FocasItem
                {
                    DataType = FocasDataType.Long,
                    Scale = 1.0 / 2576.61,
                    Offset = -3355392.0 / 2576.61,
                    Factor = factorD32,
                    Round = 0
                };
                // raw = 3355392 + 1000 * 2576.61 = 5932002 => 1000 * 1.265625 = 1265.625 => lam tron 1266
                AssertEq(1266.0, press.Apply(5932002), "Ap suat bu D32 lam tron nguyen");
            });

            // 2. FocasDriver.BuildPlan (gop dai PMC)
            Test("FocasDriver.BuildPlan: gop tag cung vung gan nhau, tach vung khac nhau", () =>
            {
                var items = new[]
                {
                    new FocasItem { Name = "T1", Area = "D", Address = 100, DataType = FocasDataType.Word },
                    new FocasItem { Name = "T2", Area = "D", Address = 104, DataType = FocasDataType.Long },
                    new FocasItem { Name = "T3", Area = "R", Address = 200, DataType = FocasDataType.Word },
                    new FocasItem { Name = "T4", Area = "D", Address = 900, DataType = FocasDataType.Word }
                };
                var ranges = FocasDriver.BuildPlan(items);
                AssertEq(3, ranges.Count, "D[100..108] gop 1 dai, D[900] 1 dai, R[200] 1 dai");
                var d1 = ranges.First(x => x.Area == "D" && x.Start == 100);
                AssertEq(2, d1.Items.Count, "Dai D[100] phai chua 2 tag T1, T2");
                AssertTrue(d1.Length >= 8, "Do dai dai D[100..108] phai >= 8 byte");
            });

            // 3. SysSettings.Defs toan ven
            Test("SysSettings: khong trung khoa trong Defs va Def(key) tra dung mac dinh", () =>
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in SysSettings.Defs)
                {
                    AssertTrue(!string.IsNullOrWhiteSpace(d.Key), "Key trong SysSettings.Defs khong duoc rong");
                    AssertTrue(seen.Add(d.Key), "Trung khoa trong SysSettings.Defs: " + d.Key);
                    var found = SysSettings.Def(d.Key);
                    AssertTrue(found != null && found.Key == d.Key, "Def() khong tim thay khoa: " + d.Key);
                }
                AssertTrue(seen.Count >= 40, "SysSettings.Defs phai co >= 40 khoa cau hinh");
            });

            // 4. MiniJson & JsonOut
            Test("MiniJson & JsonOut: parse/escape tieng Viet va ky tu dac biet", () =>
            {
                string src = "Khuôn \"A-01\"\nDòng 2\\ok";
                string esc = JsonOut.Escape(src);
                AssertTrue(esc.Contains("\\\"") && esc.Contains("\\u000a") && esc.Contains("\\\\"), "JsonOut.Escape thieu escape");
                AssertEq(src, MiniJson.Parse("\"" + esc + "\"") as string, "Round-trip JsonOut.Escape -> MiniJson.Parse");

                string raw = "{\"code\":\"A-01\",\"shots\":125,\"ok\":true,\"items\":[1,2,3]}";
                var obj = MiniJson.Parse(raw) as Dictionary<string, object>;
                AssertTrue(obj != null, "MiniJson.Parse object tra ve null");
                AssertEq("A-01", MiniJson.Str(obj, "code", ""), "MiniJson.Str");
                AssertEq(125.0, MiniJson.Num(obj, "shots", 0), "MiniJson.Num");
                AssertEq(true, (bool)obj["ok"], "MiniJson bool");
                var arr = obj["items"] as List<object>;
                AssertTrue(arr != null && arr.Count == 3, "MiniJson.Parse array");
            });

            // 5. Auth.Passwords (PBKDF2)
            Test("Passwords: NewSalt + Hash + Verify (dung, sai mat khau, sua 1 byte hash)", () =>
            {
                byte[] salt = Passwords.NewSalt();
                AssertEq(16, salt.Length, "Do dai salt phai la 16 byte");
                byte[] hash = Passwords.Hash("KbTech@2026!", salt, 10000);
                AssertEq(32, hash.Length, "Do dai hash PBKDF2 phai la 32 byte");
                AssertTrue(Passwords.Verify("KbTech@2026!", salt, 10000, hash), "Mat khau dung phai Verify = true");
                AssertTrue(!Passwords.Verify("SaiMatKhau", salt, 10000, hash), "Mat khau sai phai Verify = false");
                byte[] tampered = (byte[])hash.Clone();
                tampered[0] ^= 0x01;
                AssertTrue(!Passwords.Verify("KbTech@2026!", salt, 10000, tampered), "Hash bi sua 1 bit phai Verify = false");
            });

            // 6. NetZone.IsLan
            Test("NetZone.IsLan: phan biet dung LAN noi bo va IP ngoai / Tailscale", () =>
            {
                AssertTrue(NetZone.IsLan("127.0.0.1"), "127.0.0.1 la LAN");
                AssertTrue(NetZone.IsLan("::1"), "::1 la LAN");
                AssertTrue(NetZone.IsLan("192.168.70.250"), "192.168.70.250 la LAN");
                AssertTrue(NetZone.IsLan("10.0.0.15"), "10.0.0.15 la LAN");
                AssertTrue(!NetZone.IsLan("8.8.8.8"), "8.8.8.8 khong phai LAN");
                AssertTrue(!NetZone.IsLan("100.64.10.20"), "100.64.x.x (Tailscale) khong phai LAN");
            });

            // 7. LoginThrottle
            Test("LoginThrottle: chan sau khi thu sai lien tiep va mo lai sau Success", () =>
            {
                string key = "ut_throttle_" + Guid.NewGuid().ToString("N");
                AssertEq(0, LoginThrottle.Check(key), "Key moi khong bi khoa");
                int wait = 0;
                for (int i = 0; i < 6; i++) wait = LoginThrottle.Hit(key, 5);
                AssertTrue(wait > 0 && LoginThrottle.Check(key) > 0, "Vuot 5 lan thu sai phai bi khoa");
                LoginThrottle.Success(key);
                AssertEq(0, LoginThrottle.Check(key), "Sau Success phai mo khoa ngay");
            });

            // 8. Sql.Words (chong SQL injection + tim nhieu tu)
            Test("Sql.Words: sinh menh de AND tham so hoa an toan", () =>
            {
                var args = new List<object>();
                string where = Sql.Words("F971 '; DROP TABLE Mold;--", args, "Model", "Item");
                AssertTrue(where.Contains("@w0") && where.Contains("@w1"), "Phai tham so hoa tung tu");
                AssertTrue(!where.Contains("DROP TABLE"), "Chuoi nhap vao tuyet doi khong duoc noi thang vao SQL");
                AssertTrue(args.Count >= 4, "Phai co cac cap ten-gia tri tham so trong args");
                AssertEq("", Sql.Words("   ", new List<object>(), "Model"), "Chuoi rong phai tra ve rong");
            });

            // 9. Access.Pages & Access.RouteMap toan ven
            Test("Access: khong trung PageDef.Id va moi RouteMap deu tro toi trang hop le", () =>
            {
                var pageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Access.Pages)
                {
                    AssertTrue(!string.IsNullOrWhiteSpace(p.Id), "PageDef.Id khong duoc rong");
                    AssertTrue(pageIds.Add(p.Id), "Trung PageDef.Id trong Access.Pages: " + p.Id);
                }
                var rmField = typeof(Access).GetField("RouteMap", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                AssertTrue(rmField != null, "Khong tim thay field RouteMap trong Access");
                var routeMap = (string[][])rmField.GetValue(null);
                AssertTrue(routeMap.Length > 20, "Access.RouteMap phai co > 20 dong");
                foreach (var r in routeMap)
                {
                    AssertTrue(r.Length == 3, "Moi dong RouteMap phai co 3 phan tu");
                    if (string.IsNullOrEmpty(r[2])) continue;
                    foreach (var pid in r[2].Split('|'))
                        AssertTrue(pageIds.Contains(pid), "RouteMap '" + r[1] + "' tro toi trang khong ton tai: " + pid);
                }
            });

            // 10. CycleAutoJob.EvaluateMold (tu dong ap dung chu ky chuan thuc te)
            Test("CycleAutoJob.EvaluateMold: du 1000 shot nhanh hon, thieu shot, chan nhieu va gop nhieu may", () =>
            {
                DateTime t0 = new DateTime(2026, 12, 18, 8, 0, 0);
                // 10a. Du 1050 shot hop le (trung vi 27.4s < chuan 30s -> giam 8.7%) + 30 shot ngoai lai 120s bi loc
                var h1 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 27.3, 400 }, { 27.4, 450 }, { 27.5, 200 }, { 120.0, 30 } } }
                };
                var c1 = CycleAutoJob.EvaluateMold(10, "M10", 30.0m, t0, h1, 0.5, 1.5, 1000, 2.0, 50.0);
                AssertTrue(c1 != null, "Du 1050 shot giam 8.7% phai ra ung vien");
                AssertEq(27.4m, c1.NewStd, "Chuan moi phai la 27.4s");
                AssertEq(1050L, c1.Shots, "Shot hop le phai loai 30 shot ngoai lai");

                // 10b. Chi co 999 shot hop le (< 1000) -> bo qua
                var h2 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 27.0, 999 }, { 150.0, 50 } } }
                };
                AssertTrue(CycleAutoJob.EvaluateMold(11, "M11", 30.0m, t0, h2, 0.5, 1.5, 1000, 2.0, 50.0) == null, "999 shot hop le khong duoc ap dung");

                // 10c. Giam qua it (29.7s vs 30s = 1% < 2%) -> bo qua tranh doi lat vat
                var h3 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 29.7, 1500 } } }
                };
                AssertTrue(CycleAutoJob.EvaluateMold(12, "M12", 30.0m, t0, h3, 0.5, 1.5, 1000, 2.0, 50.0) == null, "Giam 1% < 2% phai bo qua");

                // 10d. Giam qua sau (12s vs 30s = 60% > 50%) -> chan nhieu cam bien
                var h4 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 12.0, 1500 } } }
                };
                AssertTrue(CycleAutoJob.EvaluateMold(13, "M13", 30.0m, t0, h4, 0.5, 1.5, 1000, 2.0, 50.0) == null, "Giam 60% > 50% phai bi chan");

                // 10e. Thuc te cham hon chuan (33s vs 30s) -> bo qua
                var h5 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 33.0, 2000 } } }
                };
                AssertTrue(CycleAutoJob.EvaluateMold(14, "M14", 30.0m, t0, h5, 0.5, 1.5, 1000, 2.0, 50.0) == null, "Thuc te cham hon chuan phai bo qua");

                // 10f. Gop nhieu may (may 1: 600 shot @ 26.0s, may 2: 500 shot @ 27.0s -> 1100 shot, trung vi 26.0s)
                var h6 = new Dictionary<int, Dictionary<double, long>>
                {
                    { 1, new Dictionary<double, long> { { 26.0, 600 } } },
                    { 2, new Dictionary<double, long> { { 27.0, 500 } } }
                };
                var c6 = CycleAutoJob.EvaluateMold(15, "M15", 30.0m, t0, h6, 0.5, 1.5, 1000, 2.0, 50.0);
                AssertTrue(c6 != null && c6.Shots == 1100L && c6.NewStd == 26.0m, "Gop 2 may du 1100 shot phai ap dung 26.0s");

                // 10g. Khuon chua khai chuan (Std = 0) -> bo qua
                AssertTrue(CycleAutoJob.EvaluateMold(16, "M16", 0m, t0, h1, 0.5, 1.5, 1000, 2.0, 50.0) == null, "Std=0 phai bo qua");
            });

            Console.WriteLine("=== KET QUA: " + _passed + " PASS / " + _failed + " FAIL ===");
            return _failed == 0 ? 0 : 1;
        }
    }
}
