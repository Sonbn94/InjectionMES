using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace MesWeb
{
    /// <summary>
    /// Gửi thông báo đẩy chuẩn Web Push (19/11/2026) – không cần thư viện ngoài:
    ///  - VAPID (RFC 8292): JWT ES256 ký bằng khóa P-256 của server.
    ///  - Mã hóa nội dung aes128gcm (RFC 8291 + RFC 8188): ECDH P-256 + HKDF-SHA256 + AES-128-GCM.
    /// .NET Framework 4.7 không có AesGcm và không trả khóa ECDH thô, nên:
    ///  - PRK_key = HMAC(auth_secret, ecdh_secret) lấy bằng ECDiffieHellman.DeriveKeyFromHmac (đúng công thức HKDF-Extract);
    ///  - AES-GCM tự ghép từ AES-ECB (đếm CTR) + GHASH.
    /// Kiểm bằng bộ số mẫu trong RFC 8291 phụ lục A: MesWeb.exe /pushtest.
    /// </summary>
    internal static class WebPush
    {
        // ------------------------------------------------------------------ base64url
        public static string B64u(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
        public static byte[] FromB64u(string s)
        {
            s = s.Replace(" ", "").Replace("\r", "").Replace("\n", "").Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4) { case 2: s += "=="; break; case 3: s += "="; break; }
            return Convert.FromBase64String(s);
        }
        static byte[] Cat(params byte[][] parts)
        {
            int n = 0; foreach (var p in parts) n += p.Length;
            var r = new byte[n]; int o = 0;
            foreach (var p in parts) { Buffer.BlockCopy(p, 0, r, o, p.Length); o += p.Length; }
            return r;
        }
        static byte[] Sub(byte[] b, int off, int len) { var r = new byte[len]; Buffer.BlockCopy(b, off, r, 0, len); return r; }

        // ------------------------------------------------------------------ khóa
        /// <summary>Tạo cặp khóa VAPID mới: (public 65 byte dạng 04|X|Y, private D 32 byte) – base64url.</summary>
        public static void NewVapid(out string publicKey, out string privateKey)
        {
            using (var k = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var p = k.ExportParameters(true);
                publicKey = B64u(Cat(new byte[] { 4 }, p.Q.X, p.Q.Y));
                privateKey = B64u(p.D);
            }
        }
        static ECParameters Params(byte[] pub65, byte[] d)
        {
            if (pub65.Length != 65 || pub65[0] != 4) throw new ArgumentException("Khóa công khai P-256 phải dài 65 byte (04|X|Y).");
            var p = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = Sub(pub65, 1, 32), Y = Sub(pub65, 33, 32) } };
            if (d != null) p.D = d;
            return p;
        }

        // ------------------------------------------------------------------ HKDF / AES-GCM
        static byte[] Hmac(byte[] key, byte[] data) { using (var h = new HMACSHA256(key)) return h.ComputeHash(data); }
        /// <summary>HKDF-Expand 1 khối (đủ cho độ dài ≤ 32).</summary>
        static byte[] Expand(byte[] prk, byte[] info, int len) { return Sub(Hmac(prk, Cat(info, new byte[] { 1 })), 0, len); }

        static void Mul(ref ulong xh, ref ulong xl, ulong hh, ulong hl)   // X = X·H trong GF(2^128) (GCM)
        {
            ulong zh = 0, zl = 0, vh = hh, vl = hl;
            for (int i = 0; i < 128; i++)
            {
                ulong bit = i < 64 ? (xh >> (63 - i)) & 1 : (xl >> (127 - i)) & 1;
                if (bit != 0) { zh ^= vh; zl ^= vl; }
                bool lsb = (vl & 1) != 0;
                vl = (vl >> 1) | (vh << 63); vh >>= 1;
                if (lsb) vh ^= 0xE100000000000000UL;
            }
            xh = zh; xl = zl;
        }
        static ulong U64(byte[] b, int o) { ulong v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i]; return v; }
        static void Put64(byte[] b, int o, ulong v) { for (int i = 7; i >= 0; i--) { b[o + i] = (byte)v; v >>= 8; } }

        /// <summary>AES-128-GCM, nonce 12 byte, không có dữ liệu kèm (AAD) – trả ciphertext|tag(16).</summary>
        public static byte[] AesGcmEncrypt(byte[] key, byte[] nonce, byte[] plain)
        {
            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None; aes.Key = key;
                using (var enc = aes.CreateEncryptor())
                {
                    Func<byte[], byte[]> E = blk => { var o = new byte[16]; enc.TransformBlock(blk, 0, 16, o, 0); return o; };
                    var H = E(new byte[16]); ulong hh = U64(H, 0), hl = U64(H, 8);
                    var j0 = Cat(nonce, new byte[] { 0, 0, 0, 1 });
                    var ctr = (byte[])j0.Clone();
                    var c = new byte[plain.Length];
                    for (int off = 0; off < plain.Length; off += 16)
                    {
                        for (int i = 15; i >= 12; i--) if (++ctr[i] != 0) break;          // inc32
                        var ks = E(ctr);
                        for (int i = 0; i < 16 && off + i < plain.Length; i++) c[off + i] = (byte)(plain[off + i] ^ ks[i]);
                    }
                    ulong xh = 0, xl = 0;
                    for (int off = 0; off < c.Length; off += 16)
                    {
                        var blk = new byte[16]; Buffer.BlockCopy(c, off, blk, 0, Math.Min(16, c.Length - off));
                        xh ^= U64(blk, 0); xl ^= U64(blk, 8); Mul(ref xh, ref xl, hh, hl);
                    }
                    xl ^= (ulong)c.Length * 8; Mul(ref xh, ref xl, hh, hl);          // độ dài: AAD = 0 (nửa đầu), C (nửa sau)
                    var s = new byte[16]; Put64(s, 0, xh); Put64(s, 8, xl);
                    var ej = E(j0); for (int i = 0; i < 16; i++) s[i] ^= ej[i];
                    return Cat(c, s);
                }
            }
        }

        // ------------------------------------------------------------------ mã hóa tin (RFC 8291)
        /// <summary>Mã hóa nội dung cho 1 thiết bị. asPub/asD/salt = null → tạo ngẫu nhiên (chỉ truyền khi tự kiểm).</summary>
        public static byte[] Encrypt(byte[] plain, byte[] uaPublic, byte[] authSecret, byte[] asPub = null, byte[] asD = null, byte[] salt = null)
        {
            if (salt == null) { salt = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(salt); }
            using (var asKey = asD != null ? ECDiffieHellman.Create(Params(asPub, asD)) : ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256))
            using (var ua = ECDiffieHellman.Create(Params(uaPublic, null)))
            {
                if (asD == null) { var p = asKey.ExportParameters(false); asPub = Cat(new byte[] { 4 }, p.Q.X, p.Q.Y); }
                byte[] prkKey = asKey.DeriveKeyFromHmac(ua.PublicKey, HashAlgorithmName.SHA256, authSecret);   // HMAC(auth, ecdh_secret)
                byte[] keyInfo = Cat(Encoding.ASCII.GetBytes("WebPush: info\0"), uaPublic, asPub);
                byte[] ikm = Expand(prkKey, keyInfo, 32);
                byte[] prk = Hmac(salt, ikm);
                byte[] cek = Expand(prk, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"), 16);
                byte[] nonce = Expand(prk, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"), 12);
                byte[] body = AesGcmEncrypt(cek, nonce, Cat(plain, new byte[] { 2 }));              // 0x02 = bản ghi cuối
                byte[] header = Cat(salt, new byte[] { 0, 0, 0x10, 0, 65 }, asPub);                 // rs = 4096, idlen = 65
                return Cat(header, body);
            }
        }

        // ------------------------------------------------------------------ VAPID + gửi
        static string Jwt(string aud, string sub, string vapidPub, string vapidPriv)
        {
            string h = B64u(Encoding.UTF8.GetBytes("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"));
            long exp = (long)(DateTime.UtcNow.AddHours(12) - new DateTime(1970, 1, 1)).TotalSeconds;
            string p = B64u(Encoding.UTF8.GetBytes("{\"aud\":\"" + aud + "\",\"exp\":" + exp + ",\"sub\":\"" + sub.Replace("\"", "") + "\"}"));
            using (var k = ECDsa.Create(Params(FromB64u(vapidPub), FromB64u(vapidPriv))))
                return h + "." + p + "." + B64u(k.SignData(Encoding.ASCII.GetBytes(h + "." + p), HashAlgorithmName.SHA256));
        }

        /// <summary>Kết quả gửi: Status HTTP (0 = lỗi mạng), Gone = thiết bị đã hủy đăng ký (xóa đi).</summary>
        public class Result { public int Status; public string Error; public bool Ok { get { return Status >= 200 && Status < 300; } } public bool Gone { get { return Status == 404 || Status == 410; } } }

        /// <summary>03/12/2026 (D2.6): chỉ gửi / nhận đăng ký tới dịch vụ push của trình duyệt (chống SSRF mù): https cổng 443, host FCM / Apple / Mozilla / Windows (WNS).</summary>
        public static bool AllowedEndpoint(Uri u)
        {
            if (u == null || u.Scheme != "https" || u.Port != 443 || !string.IsNullOrEmpty(u.UserInfo)) return false;
            string h = u.Host.ToLowerInvariant();
            return h == "fcm.googleapis.com" || h.EndsWith(".push.apple.com") || h.EndsWith(".push.services.mozilla.com") || h.EndsWith(".notify.windows.com");   // gồm wns2-*.notify.windows.com
        }

        public static Result Send(string endpoint, string p256dh, string auth, string json, string vapidPub, string vapidPriv, string sub, bool urgent, int ttlSec)
        {
            var res = new Result();
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var u = new Uri(endpoint);
                if (!AllowedEndpoint(u)) { res.Error = "Địa chỉ push không thuộc dịch vụ push được phép."; return res; }
                byte[] body = Encrypt(Encoding.UTF8.GetBytes(json), FromB64u(p256dh), FromB64u(auth));
                var req = (HttpWebRequest)WebRequest.Create(u);
                req.AllowAutoRedirect = false;
                req.Method = "POST"; req.Timeout = 5000; req.ReadWriteTimeout = 5000;   // 03/12/2026 (D4.7): 5 giây / thiết bị
                req.ContentType = "application/octet-stream"; req.ContentLength = body.Length;
                req.Headers["Content-Encoding"] = "aes128gcm";
                req.Headers["TTL"] = ttlSec.ToString();
                req.Headers["Urgency"] = urgent ? "high" : "normal";
                req.Headers["Authorization"] = "vapid t=" + Jwt(u.Scheme + "://" + u.Authority, sub, vapidPub, vapidPriv) + ", k=" + vapidPub;
                using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                using (var r = (HttpWebResponse)req.GetResponse()) res.Status = (int)r.StatusCode;
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null)
                {
                    res.Status = (int)r.StatusCode;
                    try { using (var sr = new StreamReader(r.GetResponseStream())) res.Error = sr.ReadToEnd(); } catch { }
                    if (string.IsNullOrEmpty(res.Error)) res.Error = r.StatusDescription;
                }
                else res.Error = ex.Message;
            }
            catch (Exception ex) { res.Error = ex.Message; }
            if (res.Error != null && res.Error.Length > 300) res.Error = res.Error.Substring(0, 300);
            return res;
        }

        // ------------------------------------------------------------------ tự kiểm (RFC 8291 phụ lục A)
        public static bool SelfTest(Action<string> log)
        {
            byte[] plain = FromB64u("V2hlbiBJIGdyb3cgdXAsIEkgd2FudCB0byBiZSBhIHdhdGVybWVsb24");
            byte[] asPub = FromB64u("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
            byte[] asD = FromB64u("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw");
            byte[] uaPub = FromB64u("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4");
            byte[] salt = FromB64u("DGv6ra1nlYgDCS1FRnbzlw");
            byte[] auth = FromB64u("BTBZMqHH6r4Tts7J_aSIgg");
            string expect = B64u(Cat(FromB64u("DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8"),   // tiêu đề 86 byte
                                     FromB64u("8pfeW0KbunFT06SuDKoJH9Ql87S1QUrdirN6GcG7sFz1y1sqLgVi1VhjVkHsUoEsbI_0LpXMuGvnzQ")));                                  // bản mã + tag
            string got = B64u(Encrypt(plain, uaPub, auth, asPub, asD, salt));
            bool ok1 = got == expect;
            log("RFC 8291 phụ lục A: " + (ok1 ? "ĐÚNG" : "SAI\n  được: " + got + "\n  cần : " + expect));
            string pub, priv; NewVapid(out pub, out priv);
            string jwt = Jwt("https://fcm.googleapis.com", "mailto:test@example.com", pub, priv);
            var parts = jwt.Split('.');
            bool ok2;
            using (var k = ECDsa.Create(Params(FromB64u(pub), null)))
                ok2 = k.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), FromB64u(parts[2]), HashAlgorithmName.SHA256) && FromB64u(parts[2]).Length == 64;
            log("VAPID JWT ES256 (ký + kiểm, chữ ký 64 byte): " + (ok2 ? "ĐÚNG" : "SAI"));
            return ok1 && ok2;
        }
    }
}
