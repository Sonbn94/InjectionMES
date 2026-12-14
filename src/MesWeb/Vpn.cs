using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Trang Hệ thống → VPN (27/11/2026): chọn loại VPN, tài khoản, khoá đăng nhập, Kết nối / Ngắt / Thử kết nối.
    /// Hiện hỗ trợ Tailscale (CLI tailscale.exe cài trên server; MesWeb chạy bằng LocalSystem nên điều khiển được dịch vụ).
    /// Lưu: dbo.WebSetting 'Vpn'. Khoá xác thực (tskey-auth-…) mã hoá DPAPI LocalMachine, không bao giờ gửi về trình duyệt.
    /// Quyền dùng VPN của từng tài khoản MES: ô "Cho dùng VPN" ở trang Người dùng (AppUser.VpnAccess).
    /// </summary>
    internal static class VpnApi
    {
        class Cfg { public string Type = "tailscale", Account = "", AuthKey = "", Note = ""; }

        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("InjectionMES.Vpn.2026");
        static string Protect(string plain) { return string.IsNullOrEmpty(plain) ? "" : "dp:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.LocalMachine)); }
        static string Unprotect(string enc)
        {
            if (string.IsNullOrEmpty(enc) || !enc.StartsWith("dp:")) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(enc.Substring(3)), Entropy, DataProtectionScope.LocalMachine)); }
            catch { throw new ApiException(400, "Không giải mã được khoá đã lưu (cài đặt chép từ máy khác?) – nhập lại khoá."); }
        }

        static Cfg Load()
        {
            var s = new Cfg();
            try
            {
                var v = Sql.Scalar("IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL SELECT Value FROM dbo.WebSetting WHERE Name = N'Vpn'") as string;
                var j = string.IsNullOrEmpty(v) ? null : MiniJson.Parse(v) as Dictionary<string, object>;
                if (j == null) return s;
                s.Type = MiniJson.Str(j, "type", "tailscale"); s.Account = MiniJson.Str(j, "account", ""); s.AuthKey = MiniJson.Str(j, "authKey", ""); s.Note = MiniJson.Str(j, "note", "");
            }
            catch (Exception ex) { Program.Log("[WARN] Vpn.Load: lỗi đọc cấu hình VPN – " + ex.Message); }
            return s;
        }

        static void Save(Cfg s, string user)
        {
            string json = Json.Write(Json.Obj("type", s.Type, "account", s.Account, "authKey", s.AuthKey, "note", s.Note));
            Sql.Exec("UPDATE dbo.WebSetting SET Value = @v, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE Name = N'Vpn'; " +
                     "IF @@ROWCOUNT = 0 INSERT dbo.WebSetting (Name, Value, UpdatedAt, UpdatedBy) VALUES (N'Vpn', @v, SYSDATETIME(), @u);", "@v", json, "@u", user);
        }

        static object CfgJson(Cfg s) { return Json.Obj("type", s.Type, "account", s.Account, "note", s.Note, "hasKey", s.AuthKey != ""); }

        public static void Register(WebServer w)
        {
            w.Map("GET", "/api/vpn", Role.Admin, Info);
            w.Map("POST", "/api/vpn/settings", Role.Admin, SaveSettings);
            w.Map("POST", "/api/vpn/test", Role.Admin, Test);
            w.Map("POST", "/api/vpn/connect", Role.Admin, Connect);
            w.Map("POST", "/api/vpn/disconnect", Role.Admin, c => { Act(c, "down", "Ngắt VPN", 20000, null); return Info(c); });
            w.Map("POST", "/api/vpn/logout", Role.Admin, c => { Act(c, "logout", "Đăng xuất tài khoản VPN khỏi server", 20000, null); return Info(c); });
        }

        // ------------------------------------------------------------------ chạy tailscale.exe
        static string Exe()
        {
            foreach (var d in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
            {
                if (string.IsNullOrEmpty(d)) continue;
                string p = Path.Combine(d, "Tailscale", "tailscale.exe"); if (File.Exists(p)) return p;
            }
            return null;
        }

        static bool Run(string args, int timeoutMs, out string output)
        {
            var sb = new StringBuilder();
            var psi = new ProcessStartInfo(Exe(), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            using (var p = new Process { StartInfo = psi })
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    Program.KillTree(p);        // 03/12/2026 (D4.6)
                    lock (sb) output = sb.ToString() + "(quá thời gian chờ)"; return false;
                }
                p.WaitForExit();
                lock (sb) output = sb.ToString(); return p.ExitCode == 0;
            }
        }

        static string Short(string s, int n) { s = (s ?? "").Trim(); return s.Length <= n ? s : s.Substring(0, n) + "…"; }
        static readonly Regex LoginUrl = new Regex(@"https://[A-Za-z0-9./_-]*login[A-Za-z0-9./_-]*/a/[A-Za-z0-9]+", RegexOptions.Compiled);

        class St
        {
            public bool Installed, Ok; public string State = "", Error = "", AuthUrl = "", Version = "", Tailnet = "", Host = "", Ip = "", Dns = "";
            public List<object> Peers = new List<object>(); public int PeersOnline;
        }

        static St Status()
        {
            var st = new St { Installed = Exe() != null };
            if (!st.Installed) return st;
            string o; bool ok = Run("status --json", 15000, out o);
            int i = o.IndexOf('{');
            var j = i >= 0 ? MiniJson.Parse(o.Substring(i)) as Dictionary<string, object> : null;
            if (j == null) { st.Error = Short(o, 300); return st; }
            st.Ok = true; st.State = MiniJson.Str(j, "BackendState", ""); st.AuthUrl = MiniJson.Str(j, "AuthURL", ""); st.Version = MiniJson.Str(j, "Version", "");
            var tn = MiniJson.Obj(j, "CurrentTailnet"); if (tn != null) st.Tailnet = MiniJson.Str(tn, "Name", "");
            var self = MiniJson.Obj(j, "Self");
            if (self != null)
            {
                st.Host = MiniJson.Str(self, "HostName", ""); st.Dns = MiniJson.Str(self, "DNSName", "").TrimEnd('.');
                var ips = MiniJson.Arr(self, "TailscaleIPs"); if (ips != null) st.Ip = ips.Select(x => Convert.ToString(x)).FirstOrDefault(x => x.Contains(".")) ?? "";
            }
            var peers = MiniJson.Obj(j, "Peer");
            if (peers != null)
                foreach (var kv in peers)
                {
                    var p = kv.Value as Dictionary<string, object>; if (p == null) continue;
                    object ov; bool online = p.TryGetValue("Online", out ov) && ov is bool && (bool)ov;
                    var pips = MiniJson.Arr(p, "TailscaleIPs"); string pip = pips == null ? "" : pips.Select(x => Convert.ToString(x)).FirstOrDefault(x => x.Contains(".")) ?? "";
                    if (online) st.PeersOnline++;
                    st.Peers.Add(Json.Obj("name", MiniJson.Str(p, "HostName", ""), "ip", pip, "online", online, "os", MiniJson.Str(p, "OS", "")));
                }
            return st;
        }

        static object StatusJson(St s)
        {
            return Json.Obj("installed", s.Installed, "ok", s.Ok, "state", s.State, "error", s.Error, "authUrl", s.AuthUrl, "version", s.Version, "tailnet", s.Tailnet,
                            "host", s.Host, "dns", s.Dns, "ip", s.Ip, "peers", s.Peers, "peersOnline", s.PeersOnline);
        }

        static object Info(Ctx c)
        {
            return Json.Obj("cfg", CfgJson(Load()), "status", StatusJson(Status()),
                            "types", new[] { Json.Obj("id", "tailscale", "name", "Tailscale (khuyến nghị – không mở cổng router)") },
                            "restrict", SysSettings.Bool("vpnRestrict"),
                            "vpnUsers", Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE Active = 1 AND VpnAccess = 1")));
        }

        static object SaveSettings(Ctx c)
        {
            var s = Load();
            string type = c.S("type", "tailscale"); if (type != "tailscale") throw new ApiException(400, "Loại VPN chưa hỗ trợ.");
            s.Type = type;
            s.Account = Short(c.S("account", ""), 120); s.Note = Short(c.S("note", ""), 300);
            string key = c.S("authKey", "").Trim();
            if (c.S("clearKey", "false") == "true") s.AuthKey = "";
            else if (key != "")
            {
                if (!key.StartsWith("tskey-") || key.Length < 20 || key.Length > 300) throw new ApiException(400, "Khoá xác thực Tailscale phải bắt đầu bằng \"tskey-\" (tạo ở Settings → Keys trên trang Tailscale).");
                s.AuthKey = Protect(key);
            }
            Save(s, c.Session.UserName);
            c.Audit("VPN: lưu cài đặt", s.Type + (s.Account != "" ? ", tài khoản " + s.Account : "") + (key != "" ? ", đổi khoá xác thực" : ""));
            return Info(c);
        }

        /// <summary>Chạy 1 lệnh tailscale (down / logout…); lỗi → ApiException với phần cuối kết quả.</summary>
        static string Act(Ctx c, string args, string what, int timeoutMs, string keyFile)
        {
            if (Exe() == null) throw new ApiException(400, "Server chưa cài Tailscale.");
            string o; bool ok = Run(args, timeoutMs, out o);
            c.Audit("VPN: " + what, ok ? "thành công" : Short(o, 200));
            if (!ok)
            {
                var m = LoginUrl.Match(o);
                if (m.Success) return m.Value;            // cần đăng nhập – người gọi hiện link
                throw new ApiException(400, what + " không được: " + Short(o, 250));
            }
            return null;
        }

        static object Connect(Ctx c)
        {
            if (Exe() == null) throw new ApiException(400, "Server chưa cài Tailscale (https://tailscale.com/download).");
            var cfg = Load(); string key = Unprotect(cfg.AuthKey), keyFile = null, url = null;
            string args = "up --unattended --reset --timeout=25s";
            try
            {
                if (key != "")
                {
                    keyFile = Path.Combine(Path.GetTempPath(), "ts_" + Guid.NewGuid().ToString("N") + ".key");
                    File.WriteAllText(keyFile, key);
                    args += " \"--auth-key=file:" + keyFile + "\"";
                }
                url = Act(c, args, "Kết nối VPN", 45000, keyFile);
            }
            finally { if (keyFile != null) try { File.Delete(keyFile); } catch { } }
            var r = Json.Obj("cfg", CfgJson(cfg), "status", StatusJson(Status()), "loginUrl", url);
            return r;
        }

        // ------------------------------------------------------------------ thử kết nối
        static object Test(Ctx c)
        {
            var checks = new List<object>();
            Action<string, bool, string> add = (n, ok, m) => checks.Add(Json.Obj("name", n, "ok", ok, "msg", m));
            var st = Status();
            add("Tailscale đã cài trên server", st.Installed, st.Installed ? "Phiên bản " + (st.Version != "" ? st.Version : "?") : "Tải ở https://tailscale.com/download rồi cài.");
            if (st.Installed)
            {
                add("Dịch vụ Tailscale chạy", st.Ok, st.Ok ? "Đang chạy" : "Không nối được dịch vụ: " + st.Error);
                if (st.Ok)
                {
                    bool run = st.State == "Running";
                    add("Đã đăng nhập tài khoản VPN", run, run ? (st.Tailnet != "" ? "Mạng: " + st.Tailnet : "Đã đăng nhập") :
                        st.State == "NeedsLogin" ? "Chưa đăng nhập – bấm Kết nối (nhập khoá xác thực hoặc mở link đăng nhập)." : "Trạng thái: " + (st.State == "Stopped" ? "đang tắt – bấm Kết nối." : st.State));
                    add("Server có địa chỉ VPN", st.Ip != "", st.Ip != "" ? st.Ip + (st.Dns != "" ? "  (" + st.Dns + ")" : "") : "Chưa có địa chỉ 100.x");
                    if (run && st.Ip != "")
                    {
                        string mm; bool reach = Reach("http://" + st.Ip + "/", out mm);
                        add("MES trả lời qua địa chỉ VPN", reach, mm);
                    }
                    add("Thiết bị khác trong mạng VPN", st.PeersOnline > 0, st.Peers.Count == 0 ? "Chưa có thiết bị nào – cài Tailscale trên điện thoại, đăng nhập cùng tài khoản." : st.PeersOnline + " đang trực tuyến / " + st.Peers.Count);
                }
            }
            int users = Convert.ToInt32(Sql.Scalar("SELECT COUNT(*) FROM dbo.AppUser WHERE Active = 1 AND VpnAccess = 1"));
            add("Tài khoản MES được dùng VPN", users > 0 || !SysSettings.Bool("vpnRestrict"), SysSettings.Bool("vpnRestrict") ? users + " tài khoản (Hệ thống → Người dùng → \"Cho dùng VPN\")" : "Giới hạn đang tắt: ai vào được mạng VPN cũng đăng nhập được");
            bool all = checks.All(x => (bool)((Dictionary<string, object>)x)["ok"]);
            c.Audit("VPN: thử kết nối", all ? "đạt" : "có mục chưa đạt");
            return Json.Obj("ok", all, "checks", checks, "status", StatusJson(st));
        }

        static bool Reach(string url, out string msg)
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url); rq.Timeout = 5000; rq.AllowAutoRedirect = false;
                var sw = Stopwatch.StartNew();
                using (var rs = (HttpWebResponse)rq.GetResponse()) { msg = "HTTP " + (int)rs.StatusCode + " sau " + sw.ElapsedMilliseconds + " ms"; return true; }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null) { msg = "HTTP " + (int)r.StatusCode; return true; }
                msg = "Không truy cập được: " + ex.Message; return false;
            }
            catch (Exception ex) { msg = ex.Message; return false; }
        }
    }
}
