using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Lỗi trả về cho trình duyệt dạng {"error": "..."} kèm mã HTTP.</summary>
    internal class ApiException : Exception
    {
        public readonly int Status;
        public ApiException(int status, string message) : base(message) { Status = status; }
    }

    /// <summary>Ngữ cảnh một yêu cầu API.</summary>
    internal class Ctx
    {
        public HttpListenerContext Http;
        public Session Session;
        public Dictionary<string, object> Body = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Route = new Dictionary<string, string>();
        public string Client;
        /// <summary>Các dòng Set-Cookie trả về (phiên mes_sid, ghi nhớ đăng nhập mes_rem).</summary>
        public readonly List<string> SetCookies = new List<string>();

        Dictionary<string, string> _query;

        /// <summary>
        /// Tham số trên URL, giải mã UTF-8 từ RawUrl. KHÔNG dùng Request.QueryString: trên .NET Framework
        /// nó giải mã theo Encoding.Default (mã ANSI của Windows) khi GET không có charset, làm hỏng chữ có dấu
        /// (VD "Chu kỳ shot (s)" → "Chu ká»³ shot (s)", nên biểu đồ chu kỳ không có dữ liệu). Mono dùng UTF-8 nên không lộ lỗi.
        /// </summary>
        public string Q(string name, string def = null)
        {
            if (_query == null)
            {
                _query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string raw = Http.Request.RawUrl ?? "";
                int i = raw.IndexOf('?');
                if (i >= 0)
                    foreach (string part in raw.Substring(i + 1).Split('&'))
                    {
                        if (part.Length == 0) continue;
                        int e = part.IndexOf('=');
                        string k = WebUtility.UrlDecode(e < 0 ? part : part.Substring(0, e));
                        string val = e < 0 ? "" : WebUtility.UrlDecode(part.Substring(e + 1));
                        if (!_query.ContainsKey(k)) _query[k] = val;
                    }
            }
            string v;
            return _query.TryGetValue(name, out v) && !string.IsNullOrEmpty(v) ? v : def;
        }

        public int? QInt(string name)
        {
            int v;
            return int.TryParse(Q(name), out v) ? v : (int?)null;
        }

        public DateTime QDate(string name, DateTime def)
        {
            DateTime v;
            return DateTime.TryParse(Q(name), CultureInfo.InvariantCulture, DateTimeStyles.None, out v) ? v : def;
        }

        public string S(string name, string def = null)
        {
            object v;
            if (!Body.TryGetValue(name, out v) || v == null) return def;
            return v is bool ? ((bool)v ? "true" : "false") : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public string Need(string name)
        {
            string v = S(name);
            if (string.IsNullOrWhiteSpace(v)) throw new ApiException(400, "Thiếu thông tin: " + name);
            return v.Trim();
        }

        /// <summary>Chuyển chuỗi sang int (trả HTTP 400 thay vì 500 khi tham số sai định dạng).</summary>
        public static int ParseInt(string raw, string name = "id")
        {
            int v;
            if (!int.TryParse((raw ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                throw new ApiException(400, "Giá trị số không hợp lệ: " + name);
            return v;
        }

        public int RInt(string name)
        {
            string raw;
            if (!Route.TryGetValue(name, out raw)) throw new ApiException(400, "Thiếu tham số: " + name);
            return ParseInt(raw, name);
        }

        public int NeedInt(string name) { return ParseInt(Need(name), name); }

        public int SInt(string name, int def = 0)
        {
            string v = S(name);
            return string.IsNullOrWhiteSpace(v) ? def : ParseInt(v, name);
        }

        public void Audit(string action, string detail = null)
        {
            Sql.Audit(Session == null ? null : Session.UserName, Client, action, detail);
        }
    }

    /// <summary>
    /// Máy chủ web tự chứa (HttpListener của .NET Framework – không cần IIS, không cần thư viện ngoài):
    /// phục vụ giao diện trong thư mục wwwroot và API JSON dưới /api/.
    /// </summary>
    internal class WebServer
    {
        class RouteDef { public string Method; public string[] Parts; public Role? MinRole; public Func<Ctx, object> Handler; public bool RawBody; }

        readonly HttpListener _listener = new HttpListener();
        readonly List<RouteDef> _routes = new List<RouteDef>();
        readonly string _root;
        const string Cookie = "mes_sid";
        const int MaxBody = 8 * 1024 * 1024;      // đủ cho 2 ảnh bộ đếm khuôn (base64) trong 1 lần thay khuôn

        static readonly Dictionary<string, string> Mime = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".html", "text/html; charset=utf-8" }, { ".js", "application/javascript; charset=utf-8" },
            { ".css", "text/css; charset=utf-8" }, { ".svg", "image/svg+xml" }, { ".png", "image/png" },
            { ".jpg", "image/jpeg" }, { ".jpeg", "image/jpeg" }, { ".webp", "image/webp" },
            { ".ico", "image/x-icon" }, { ".json", "application/json; charset=utf-8" },
            { ".webmanifest", "application/manifest+json; charset=utf-8" },   // cài web-app lên điện thoại
            { ".cer", "application/x-x509-ca-cert" },                        // chứng chỉ gốc HTTPS để điện thoại tin cậy
            { ".bat", "application/octet-stream" }                           // CaiChungChi_MES.bat: cài chứng chỉ gốc cho máy tính Windows
        };

        public WebServer(string urlPrefix, string wwwroot)
        {
            _root = Path.GetFullPath(wwwroot);
            // nhiều địa chỉ cách nhau bởi ';'  (VD "http://+:8080/;https://+:8443/")
            foreach (var p in urlPrefix.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                _listener.Prefixes.Add(p.Trim());
        }

        /// <summary>Đăng ký API. pattern dạng "/api/rejects/{id}". minRole = null: không cần đăng nhập.</summary>
        public void Map(string method, string pattern, Role? minRole, Func<Ctx, object> handler)
        {
            _routes.Add(new RouteDef { Method = method, Parts = pattern.Trim('/').Split('/'), MinRole = minRole, Handler = handler });
        }

        /// <summary>API nhận thân yêu cầu là file (không phải JSON, không giới hạn 8 MB) – handler tự đọc Http.Request.InputStream và tự giới hạn cỡ.</summary>
        public void MapRaw(string method, string pattern, Role? minRole, Func<Ctx, object> handler)
        {
            _routes.Add(new RouteDef { Method = method, Parts = pattern.Trim('/').Split('/'), MinRole = minRole, Handler = handler, RawBody = true });
        }

        public void Start()
        {
            _listener.Start();
            _listener.BeginGetContext(OnContext, null);
        }

        public void Stop() { try { _listener.Stop(); _listener.Close(); } catch { } }

        void OnContext(IAsyncResult ar)
        {
            HttpListenerContext http;
            try { http = _listener.EndGetContext(ar); }
            catch
            {   // listener đã dừng – hoặc lỗi tạm (bắt tay TLS hỏng…): vẫn nhận yêu cầu tiếp, web không ngừng trả lời (24/11/2026)
                if (_listener.IsListening) try { _listener.BeginGetContext(OnContext, null); } catch { }
                return;
            }
            try { _listener.BeginGetContext(OnContext, null); } catch { }
            ThreadPool.QueueUserWorkItem(_ => Handle(http));
        }

        static bool ShouldSendHsts(HttpListenerRequest req)
        {
            try { if (!req.IsSecureConnection) return false; } catch { return false; }
            string host = req.Headers["Host"];
            if (string.IsNullOrWhiteSpace(host)) return false;
            host = host.Trim();
            if (host.StartsWith("[")) return false;
            int colon = host.IndexOf(':');
            if (colon >= 0) host = host.Substring(0, colon);
            // LAN dùng http://MES-SERVER:8080 không có dấu chấm — chỉ bật HSTS cho tên miền thật trên HTTPS
            if (host.Length == 0 || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.IndexOf('.') < 0) return false;
            IPAddress ip;
            return !IPAddress.TryParse(host, out ip);
        }

        void Handle(HttpListenerContext http)
        {
            var swReq = System.Diagnostics.Stopwatch.StartNew(); bool apiReq = false;
            try
            {
                var res = http.Response;
                res.Headers["X-Content-Type-Options"] = "nosniff";
                res.Headers["X-Frame-Options"] = "DENY";
                res.Headers["Referrer-Policy"] = "same-origin";
                res.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'self'; object-src 'none'; form-action 'self'";
                if (ShouldSendHsts(http.Request)) res.Headers["Strict-Transport-Security"] = "max-age=31536000";

                string path = http.Request.Url.AbsolutePath;
                apiReq = path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
                if (apiReq) HandleApi(http, path);
                else HandleStatic(http, path);
            }
            catch (Exception ex)
            {
                if (!(ex is HttpListenerException) && !(ex is IOException && ex.InnerException is HttpListenerException) && !(ex is ObjectDisposedException))
                    Program.Log("Lỗi xử lý yêu cầu: " + ex.Message);
            }
            finally
            {
                try { http.Response.Close(); } catch { }
                if (apiReq) CommMonitorApi.WebHit((int)swReq.ElapsedMilliseconds);
            }
        }

        static readonly SemaphoreSlim SemOcr = new SemaphoreSlim(2, 2), SemExcel = new SemaphoreSlim(1, 1), SemHeavy = new SemaphoreSlim(1, 1);
        static SemaphoreSlim HeavySem(string path)
        {
            string p = path.ToLowerInvariant();
            if (p == "/api/moldcounter/ocr" || p == "/api/moldstamp/ocr" || p == "/api/molds/tag-scan") return SemOcr;
            if (p == "/api/moldshot/logxlsx" || p == "/api/moldshot/pmlogxlsx" || p == "/api/shotreport/make" ||
                (p.StartsWith("/api/catalog/") && p.EndsWith("/import"))) return SemExcel;
            if (p == "/api/backup/run" || p == "/api/backup/test" || p == "/api/backup/restoretest" || p == "/api/plan/reload") return SemHeavy;
            return null;
        }

        /// <summary>Mã lỗi ngắn (6 ký tự) để người dùng báo lại và tra nhật ký web.</summary>
        static string ErrId() { return Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant(); }

        static readonly Dictionary<string, DateTime> _deniedAt = new Dictionary<string, DateTime>();
        static void AuditDenied(Ctx ctx, string user, string method, string path, string lyDo)
        {
            try
            {
                string key = user + "|" + method + " " + path;
                DateTime now = DateTime.UtcNow;
                lock (_deniedAt)
                {
                    DateTime prev;
                    if (_deniedAt.TryGetValue(key, out prev) && (now - prev).TotalMinutes < 10) return;
                    if (_deniedAt.Count > 2000) _deniedAt.Clear();
                    _deniedAt[key] = now;
                }
                Sql.Audit(user, ctx.Client, "Bị từ chối quyền", method + " " + path + " – " + lyDo);
            }
            catch { }
        }

        // ------------------------------------------------------------------ API
        void HandleApi(HttpListenerContext http, string path)
        {
            var req = http.Request;
            int status = 200;
            object result;
            var ctx = new Ctx { Http = http, Client = req.RemoteEndPoint == null ? "?" : req.RemoteEndPoint.Address.ToString() };
            try
            {
                var parts = path.Trim('/').Split('/');
                RouteDef route = null;
                bool pathKnown = false;
                foreach (var r in _routes)
                {
                    if (r.Parts.Length != parts.Length) continue;
                    var vars = new Dictionary<string, string>();
                    bool ok = true;
                    for (int i = 0; i < parts.Length && ok; i++)
                    {
                        if (r.Parts[i].StartsWith("{"))
                        {
                            try { vars[r.Parts[i].Trim('{', '}')] = Uri.UnescapeDataString(parts[i]); }
                            catch (UriFormatException) { throw new ApiException(400, "Đường dẫn không hợp lệ."); }
                        }
                        else ok = string.Equals(r.Parts[i], parts[i], StringComparison.OrdinalIgnoreCase);
                    }
                    if (!ok) continue;
                    pathKnown = true;
                    if (r.Method != req.HttpMethod) continue;
                    route = r; ctx.Route = vars; break;
                }
                if (route == null) throw new ApiException(pathKnown ? 405 : 404, "Không có API này.");

                // Lệnh thay đổi dữ liệu phải do chính trang web của hệ thống gửi (chống giả mạo yêu cầu từ trang khác)
                if (req.HttpMethod != "GET" && req.Headers["X-MES"] != "1") throw new ApiException(403, "Yêu cầu không hợp lệ.");

                ctx.Session = Sessions.Get(ReadCookie(req, Cookie));
                if (ctx.Session == null && !path.Equals("/api/login", StringComparison.OrdinalIgnoreCase)
                    && !path.Equals("/api/logout", StringComparison.OrdinalIgnoreCase))
                {
                    // Ghi nhớ đăng nhập (21/11/2026): phiên mất (khởi động lại dịch vụ / quá giờ) → tự tạo phiên mới từ cookie mes_rem
                    // 26/11/2026: mã ghi nhớ đổi mới mỗi lần dùng (mã cũ hết sau 2 phút) – mã lộ chỉ dùng được 1 lần
                    var rk = ReadCookie(req, RememberCookieName);
                    if (rk != null && !NetZone.PlainOutside(ctx.Client, req.IsSecureConnection))
                    {
                        string nt;
                        ctx.Session = RememberTokens.Restore(rk, ctx.Client, req.UserAgent, out nt);
                        if (ctx.Session != null) { ctx.SetCookies.Add(SessionCookie(ctx, ctx.Session.Token)); if (nt != null) ctx.SetCookies.Add(RememberCookie(ctx, nt)); }
                        else ClearRememberCookie(ctx);
                    }
                }
                if (ctx.Session != null && NetZone.Blocked(ctx.Client, ctx.Session.Vpn))      // VPN / 4G: chỉ tài khoản được tick "Cho dùng VPN"
                {
                    string u = ctx.Session.UserName;
                    Sessions.Remove(ctx.Session.Token); ClearSessionCookie(ctx); ctx.Session = null;
                    AuditDenied(ctx, u, req.HttpMethod, path, "VPN/4G");
                    throw new ApiException(403, "Tài khoản này chưa được phép truy cập từ ngoài mạng công ty (VPN / 4G).");
                }
                if (ctx.Session != null && !path.Equals("/api/logout", StringComparison.OrdinalIgnoreCase)
                    && NetZone.PlainOutside(ctx.Client, req.IsSecureConnection))
                {
                    string u = ctx.Session.UserName;
                    Sessions.Remove(ctx.Session.Token); ClearSessionCookie(ctx); ctx.Session = null;
                    AuditDenied(ctx, u, req.HttpMethod, path, "HTTP ngoài mạng");
                    throw new ApiException(403, "Từ ngoài mạng công ty phải dùng HTTPS (https://…:8443).");
                }
                if (route.MinRole.HasValue)
                {
                    if (ctx.Session == null) throw new ApiException(401, "Chưa đăng nhập hoặc phiên đã hết hạn.");
                    Access.AccessAction act;
                    string page = Access.PageForRoute(req.HttpMethod, path, out act);       // API của 1 chức năng: theo bảng Phân quyền (Xem / Nhập / Sửa-Xóa)
                    if (page != null)
                    {
                        if (!Access.Allowed(page, act, ctx.Session.Role, ctx.Session.UserName))
                        {
                            AuditDenied(ctx, ctx.Session.UserName, req.HttpMethod, path, "Phân quyền: " + page + "/" + act);
                            throw new ApiException(403, "Chức năng này đang tắt hoặc tài khoản của bạn không được phép (Quản trị → Phân quyền & tính năng).");
                        }
                    }
                    else if (ctx.Session.Role < route.MinRole.Value)
                    {
                        AuditDenied(ctx, ctx.Session.UserName, req.HttpMethod, path, "Vai trò thấp hơn yêu cầu");
                        throw new ApiException(403, "Tài khoản không có quyền thực hiện thao tác này.");
                    }
                }

                if (ctx.Session != null && ctx.Session.MustChange && route.MinRole.HasValue && !path.EndsWith("/password", StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(403, "Phải đổi mật khẩu trước khi sử dụng.");

                if (req.HasEntityBody && !route.RawBody)
                {
                    int maxBody = route.MinRole.HasValue ? MaxBody : 65536;   // route ẩn danh chỉ nhận tối đa 64 KB
                    if (req.ContentLength64 > maxBody) throw new ApiException(413, "Dữ liệu gửi lên quá lớn.");
                    string text;
                    using (var sr = new StreamReader(req.InputStream, Encoding.UTF8))       // đọc có giới hạn: gửi kiểu chunked không có Content-Length (24/11/2026)
                    {
                        var sbb = new StringBuilder(); var buf = new char[65536]; int k;
                        while ((k = sr.Read(buf, 0, buf.Length)) > 0)
                        {
                            sbb.Append(buf, 0, k);
                            if (sbb.Length > maxBody) throw new ApiException(413, "Dữ liệu gửi lên quá lớn.");
                        }
                        text = sbb.ToString();
                    }
                    if (text.Trim().Length > 0)
                    {
                        Dictionary<string, object> body;
                        try { body = MiniJson.Parse(text) as Dictionary<string, object>; }
                        catch (Exception) { throw new ApiException(400, "Dữ liệu gửi lên không phải JSON hợp lệ."); }
                        if (body != null) ctx.Body = body;
                    }
                }
                // 03/12/2026 (D4.2): giới hạn việc nặng chạy đồng thời (OCR 2, xuất Excel / báo cáo 1, tính lại / sao lưu thủ công 1) – tránh cạn ThreadPool làm đơ cả web
                var sem = HeavySem(path);
                bool got = false;
                if (sem != null)
                {
                    got = sem.Wait(5000);
                    if (!got) throw new ApiException(429, "Máy chủ đang xử lý việc khác, thử lại sau ít phút.");
                }
                try { result = route.Handler(ctx) ?? Json.Obj("ok", true); }
                finally { if (got) sem.Release(); }
            }
            catch (ApiException ex) { status = ex.Status; result = Json.Obj("error", ex.Message); }
            catch (System.Data.SqlClient.SqlException ex)
            {
                status = 500;
                string eid = ErrId();     // 03/12/2026 (D2.5): trình duyệt chỉ nhận câu chung + mã tra nhật ký, không nhận ex.Message (SQL / đường dẫn)
                Program.Log("SQL lỗi [" + eid + "] [" + path + "]: " + ex.Message);
                result = Json.Obj("error", "Lỗi cơ sở dữ liệu – mã " + eid);
            }
            catch (Exception ex)
            {
                status = 500;
                string eid = ErrId();
                Program.Log("Lỗi [" + eid + "] [" + path + "]: " + ex);
                result = Json.Obj("error", "Lỗi máy chủ – mã " + eid);
            }

            var res = http.Response;
            var fileRes = result as FileResult;
            if (fileRes != null)
            {
                var fi = new FileInfo(fileRes.Path);
                if (!fi.Exists)
                {
                    byte[] nf = Encoding.UTF8.GetBytes(Json.Write(Json.Obj("error", "Không tìm thấy file.")));
                    res.StatusCode = 404; res.ContentType = "application/json; charset=utf-8"; res.ContentLength64 = nf.Length;
                    res.OutputStream.Write(nf, 0, nf.Length);
                    return;
                }
                res.StatusCode = 200;
                res.ContentType = fileRes.ContentType;
                if (fileRes.FileName != null)
                {
                    res.Headers["Cache-Control"] = "no-store";
                    string ascii = new string(fileRes.FileName.Select(ch => ch < 128 && ch != '"' && ch != '\\' ? ch : '_').ToArray());
                    res.Headers["Content-Disposition"] = "attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + Uri.EscapeDataString(fileRes.FileName);
                }
                else res.Headers["Cache-Control"] = "private, max-age=86400";
                foreach (var sc in ctx.SetCookies) res.Headers.Add("Set-Cookie", sc);
                res.ContentLength64 = fi.Length;
                using (var fs = new FileStream(fileRes.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                    fs.CopyTo(res.OutputStream, 65536);
                return;
            }
            var raw = result as RawResult;
            if (raw != null)
            {
                res.StatusCode = 200;
                res.ContentType = raw.ContentType;
                if (raw.FileName != null)
                {
                    // tải file về (báo cáo Excel): tên tiếng Việt / có dấu cách theo RFC 5987
                    res.Headers["Cache-Control"] = "no-store";
                    string ascii = new string(raw.FileName.Select(ch => ch < 128 && ch != '"' && ch != '\\' ? ch : '_').ToArray());
                    res.Headers["Content-Disposition"] = "attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + Uri.EscapeDataString(raw.FileName);
                }
                else res.Headers["Cache-Control"] = "private, max-age=86400";
                foreach (var sc in ctx.SetCookies) res.Headers.Add("Set-Cookie", sc);
                res.ContentLength64 = raw.Data.Length;
                res.OutputStream.Write(raw.Data, 0, raw.Data.Length);
                return;
            }
            var bytes = Encoding.UTF8.GetBytes(Json.Write(result));
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            res.Headers["Cache-Control"] = "no-store";
            foreach (var sc in ctx.SetCookies) res.Headers.Add("Set-Cookie", sc);
            res.ContentLength64 = bytes.Length;
            res.OutputStream.Write(bytes, 0, bytes.Length);
        }

        // Cookie (26/11/2026): vào bằng HTTPS → tên "__Secure-…" + cờ Secure (trình duyệt không gửi qua HTTP thường);
        // vào bằng HTTP → tên thường như cũ. Hai tên khác nhau nên dùng xen kẽ http :8080 và https :8443 trên cùng máy không đè nhau.
        const string SecurePrefix = "__Secure-";
        internal static bool IsHttps(Ctx c) { try { return c.Http.Request.IsSecureConnection; } catch { return false; } }

        static string ReadCookie(HttpListenerRequest req, string name)
        {
            if (req.IsSecureConnection) { var s = req.Cookies[SecurePrefix + name]; if (s != null && s.Value != "") return s.Value; }
            var ck = req.Cookies[name];
            return ck == null || ck.Value == "" ? null : ck.Value;
        }

        static string MakeCookie(Ctx c, string name, string value, int maxAge)
        {
            bool https = IsHttps(c);
            return (https ? SecurePrefix : "") + name + "=" + value + "; Path=/; HttpOnly; SameSite=Strict; Max-Age=" + maxAge + (https ? "; Secure" : "");
        }

        /// <summary>Xóa cả 2 tên (thường + __Secure-) – đăng xuất trên HTTPS không để lại phiên HTTP cũ.</summary>
        static void ClearBoth(Ctx c, string name)
        {
            c.SetCookies.Add(name + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0");
            if (IsHttps(c)) c.SetCookies.Add(SecurePrefix + name + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0; Secure");
        }

        public static string SessionCookie(Ctx c, string token)
        {
            // Max-Age: app trên điện thoại (iOS) đóng/mở lại vẫn giữ đăng nhập; phiên ở server vẫn hết hạn sau SessionHours không dùng
            return MakeCookie(c, Cookie, token, 30 * 24 * 3600);
        }

        public static void ClearSessionCookie(Ctx c) { ClearBoth(c, Cookie); }

        const string RememberCookieName = "mes_rem";

        /// <summary>Cookie ghi nhớ đăng nhập: HttpOnly (JavaScript không đọc được), sống RememberTokens.Days ngày, đổi mã mới mỗi lần tự đăng nhập.</summary>
        public static string RememberCookie(Ctx c, string token)
        {
            return MakeCookie(c, RememberCookieName, token, RememberTokens.Days * 24 * 3600);
        }

        public static void ClearRememberCookie(Ctx c) { ClearBoth(c, RememberCookieName); }

        public static string RememberOf(Ctx c) { return ReadCookie(c.Http.Request, RememberCookieName); }

        public static string TokenOf(Ctx c) { return ReadCookie(c.Http.Request, Cookie); }

        // ------------------------------------------------------------------ file tĩnh
        void HandleStatic(HttpListenerContext http, string path)
        {
            var res = http.Response;
            if (http.Request.HttpMethod != "GET" && http.Request.HttpMethod != "HEAD") { res.StatusCode = 405; return; }
            if (path == "/" || path == "") path = "/index.html";
            string rel, full, ext;
            try
            {
                rel = Uri.UnescapeDataString(path).TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
                full = Path.GetFullPath(Path.Combine(_root, rel));
                ext = Path.GetExtension(full);
            }
            catch (Exception ex) when (ex is UriFormatException || ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                res.StatusCode = 400;
                return;
            }
            // chỉ phục vụ file nằm TRONG wwwroot và có đuôi cho phép
            if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !Mime.ContainsKey(ext) || !File.Exists(full))
            {
                res.StatusCode = 404;
                var nf = Encoding.UTF8.GetBytes("Không tìm thấy.");
                res.ContentType = "text/plain; charset=utf-8";
                res.ContentLength64 = nf.Length;
                if (http.Request.HttpMethod == "GET") res.OutputStream.Write(nf, 0, nf.Length);
                return;
            }
            var data = File.ReadAllBytes(full);
            res.ContentType = Mime[ext];
            res.Headers["Cache-Control"] = "no-cache";
            res.ContentLength64 = data.Length;
            if (http.Request.HttpMethod == "GET") res.OutputStream.Write(data, 0, data.Length);
        }
    }

    /// <summary>Trả file lớn dạng stream trực tiếp từ đĩa ra OutputStream (tránh nạp cả file vào RAM / LOH).</summary>
    internal class FileResult
    {
        public string Path, ContentType, FileName;
    }
}
