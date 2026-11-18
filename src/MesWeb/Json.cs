using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text;

namespace MesWeb
{
    /// <summary>Ghi JSON (không dùng thư viện ngoài). Thời gian ghi dạng "yyyy-MM-ddTHH:mm:ss" theo giờ của server.</summary>
    internal static class Json
    {
        public static string Write(object o)
        {
            var sb = new StringBuilder(256);
            Write(sb, o);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object o)
        {
            if (o == null || o is DBNull) { sb.Append("null"); return; }
            if (o is string) { Str(sb, (string)o); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            if (o is DateTime) { sb.Append('"').Append(((DateTime)o).ToString("yyyy-MM-ddTHH:mm:ss")).Append('"'); return; }
            if (o is TimeSpan) { var t = (TimeSpan)o; sb.Append('"').Append(t.Hours.ToString("00")).Append(':').Append(t.Minutes.ToString("00")).Append('"'); return; }
            if (o is double || o is float)
            {
                double d = Convert.ToDouble(o);
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (o is decimal || o is int || o is long || o is short || o is byte || o is uint || o is ulong || o is ushort || o is sbyte)
            { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); return; }
            if (o is byte[]) { sb.Append("null"); return; }
            if (o is Enum) { Str(sb, o.ToString()); return; }
            var table = o as DataTable;
            if (table != null)
            {
                sb.Append('[');
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    if (r > 0) sb.Append(',');
                    sb.Append('{');
                    for (int c = 0; c < table.Columns.Count; c++)
                    {
                        if (c > 0) sb.Append(',');
                        Str(sb, table.Columns[c].ColumnName); sb.Append(':');
                        Write(sb, table.Rows[r][c]);
                    }
                    sb.Append('}');
                }
                sb.Append(']');
                return;
            }
            var dict = o as IDictionary;
            if (dict != null)
            {
                sb.Append('{'); bool first = true;
                foreach (DictionaryEntry e in dict)
                {
                    if (!first) sb.Append(','); first = false;
                    Str(sb, Convert.ToString(e.Key)); sb.Append(':'); Write(sb, e.Value);
                }
                sb.Append('}');
                return;
            }
            var list = o as IEnumerable;
            if (list != null)
            {
                sb.Append('['); bool first = true;
                foreach (var x in list) { if (!first) sb.Append(','); first = false; Write(sb, x); }
                sb.Append(']');
                return;
            }
            Str(sb, o.ToString());
        }

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32 || c == '<' || c == '>' || c == '&' || c == (char)0x2028 || c == (char)0x2029) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>Tạo object JSON nhanh: Json.Obj("a", 1, "b", "x").</summary>
        public static Dictionary<string, object> Obj(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }
    }
}
