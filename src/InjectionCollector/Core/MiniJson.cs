using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace InjectionCollector.Core
{
    /// <summary>
    /// Bộ đọc JSON nhỏ gọn (không cần thư viện ngoài cho .NET Framework 4.7).
    /// Hỗ trợ chú thích // và /* */, dấu phẩy thừa cuối danh sách.
    /// Kết quả: Dictionary&lt;string,object&gt; (không phân biệt hoa thường), List&lt;object&gt;, string, double, bool, null.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            int i = 0;
            object v = ReadValue(text, ref i);
            SkipWs(text, ref i);
            if (i < text.Length) throw Err(text, i, "Ký tự thừa sau JSON");
            return v;
        }

        static Exception Err(string s, int i, string msg)
        {
            int line = 1;
            for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
            return new FormatException("config.json dòng " + line + ": " + msg);
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = e < 0 ? s.Length : e + 2;
                    continue;
                }
                break;
            }
        }

        const int MaxDepth = 64;   // chống JSON lồng sâu làm tràn ngăn xếp (StackOverflow không bắt được → sập dịch vụ), 24/11/2026
        static object ReadValue(string s, ref int i, int depth = 0)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw Err(s, i, "Thiếu giá trị");
            char c = s[i];
            if (depth > MaxDepth) throw Err(s, i, "Lồng quá sâu");
            if (c == '{') return ReadObject(s, ref i, depth + 1);
            if (c == '[') return ReadArray(s, ref i, depth + 1);
            if (c == '"') return ReadString(s, ref i);
            if (Match(s, ref i, "true")) return true;
            if (Match(s, ref i, "false")) return false;
            if (Match(s, ref i, "null")) return null;
            return ReadNumber(s, ref i);
        }

        static bool Match(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) == 0) { i += word.Length; return true; }
            return false;
        }

        static Dictionary<string, object> ReadObject(string s, ref int i, int depth)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw Err(s, i, "Thiếu '}'");
                if (s[i] == '}') { i++; return d; }
                if (s[i] != '"') throw Err(s, i, "Cần tên thuộc tính trong ngoặc kép");
                string key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Err(s, i, "Thiếu ':' sau \"" + key + "\"");
                i++;
                d[key] = ReadValue(s, ref i, depth);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return d; }
                throw Err(s, i, "Thiếu ',' hoặc '}'");
            }
        }

        static List<object> ReadArray(string s, ref int i, int depth)
        {
            var list = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw Err(s, i, "Thiếu ']'");
                if (s[i] == ']') { i++; return list; }
                list.Add(ReadValue(s, ref i, depth));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return list; }
                throw Err(s, i, "Thiếu ',' hoặc ']'");
            }
        }

        static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // "
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;   // \" \\ \/
                }
            }
            throw Err(s, i, "Chuỗi thiếu dấu \" đóng");
        }

        static double ReadNumber(string s, ref int i)
        {
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double v;
            if (i == st || !double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw Err(s, st, "Giá trị không hợp lệ");
            return v;
        }

        // ---------- tiện ích đọc ----------
        public static string Str(Dictionary<string, object> d, string key, string def)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static double Num(Dictionary<string, object> d, string key, double def)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (double)v;
            double r;
            return double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out r) ? r : def;
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        public static List<object> Arr(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v as List<object> : null;
        }

        public static T Enum<T>(Dictionary<string, object> d, string key, T def) where T : struct
        {
            string s = Str(d, key, null);
            T r;
            if (s != null && System.Enum.TryParse(s, true, out r)) return r;
            if (s != null) throw new FormatException("config.json: giá trị \"" + s + "\" không hợp lệ cho " + key);
            return def;
        }
    }
}
