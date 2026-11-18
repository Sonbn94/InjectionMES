using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FanucMatcher
{
    /// <summary>
    /// Một địa chỉ PMC cần đối chiếu (1 dòng của DiaChi.csv).
    /// Giá trị = (raw × HeSo + Offset) × [hệ số trục vít nếu ApSuat], làm tròn SoLe chữ số.
    /// </summary>
    public class AddrItem
    {
        public static readonly string[] Types = { "Byte", "Word", "UWord", "Long", "MsSec", "Float", "Double", "Bit" };
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        public string Group = "KHÁC", Label = "", Tag = "", Area = "D";
        public int Address;
        public string Type = "Word";
        public int Bit = -1;
        public double Scale = 1, Offset = 0;
        public int Decimals = -1;                 // -1 = không làm tròn
        public string Unit = "", Map = "", Note = "", MachineValue = "";
        public bool Press;                        // tag áp suất => nhân hệ số trục vít

        // ----- kết quả đọc (chỉ dùng trên luồng giao diện) -----
        public bool HasValue;
        public double Raw, Value;
        public byte[] Bytes;                      // các byte thô từ địa chỉ (≥ kích thước kiểu, thường 4)
        public string Error;

        public string Key { get { return Area.ToUpperInvariant() + Address; } }
        public string AddrText { get { return Area.ToUpperInvariant() + Address + (Type == "Bit" ? "." + Math.Max(0, Bit) : ""); } }
        public string DisplayName { get { return Label != "" ? Label : (Tag != "" ? Tag : AddrText); } }

        public int Size
        {
            get
            {
                switch (Type)
                {
                    case "Byte": case "Bit": return 1;
                    case "Word": case "UWord": return 2;
                    case "Double": return 8;
                    default: return 4;            // Long, MsSec, Float
                }
            }
        }

        /// <summary>Giải mã từ byte thô; trả false nếu thiếu byte.</summary>
        public bool Decode(byte[] b, double pressFactor)
        {
            Bytes = b;
            if (b == null || b.Length < Size) { HasValue = false; return false; }
            double raw;
            switch (Type)
            {
                case "Byte": raw = b[0]; break;
                case "Bit": raw = (b[0] >> Math.Max(0, Math.Min(7, Bit))) & 1; break;
                case "Word": raw = BitConverter.ToInt16(b, 0); break;
                case "UWord": raw = BitConverter.ToUInt16(b, 0); break;
                case "Long": raw = BitConverter.ToInt32(b, 0); break;
                case "MsSec": raw = BitConverter.ToUInt16(b, 2) + BitConverter.ToUInt16(b, 0) / 1000.0; break;
                case "Float": raw = BitConverter.ToSingle(b, 0); break;
                case "Double": raw = BitConverter.ToDouble(b, 0); break;
                default: raw = BitConverter.ToInt16(b, 0); break;
            }
            Raw = raw;
            double v = raw * Scale + Offset;
            if (Press) v *= pressFactor;
            if (Decimals >= 0) v = Math.Round(v, Math.Min(15, Decimals));
            Value = v;
            HasValue = true;
            Error = null;
            return true;
        }

        public string RawText { get { return HasValue ? Raw.ToString("0.###", IC) : ""; } }

        public string NumText
        {
            get
            {
                if (!HasValue) return "";
                return Decimals >= 0 ? Value.ToString("F" + Decimals, IC) : Value.ToString("0.######", IC);
            }
        }

        /// <summary>Text hiển thị: theo Ánh xạ nếu có ("2=Bật"), ngược lại số đã quy đổi.</summary>
        public string ValueText
        {
            get
            {
                if (Error != null && !HasValue) return "ERR";
                if (!HasValue) return "-";
                string m = MapText(Raw);
                return m != null ? m + " (" + RawText + ")" : NumText;
            }
        }

        public string MapText(double raw)
        {
            if (string.IsNullOrWhiteSpace(Map) || raw != Math.Floor(raw)) return null;
            foreach (var part in Map.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                double k;
                if (double.TryParse(part.Substring(0, eq).Trim(), NumberStyles.Float, IC, out k) && k == raw)
                    return part.Substring(eq + 1).Trim();
            }
            return "?";
        }

        /// <summary>Các cách đọc khác của cùng địa chỉ để dễ dò: B / W / L / hex.</summary>
        public string AltText
        {
            get
            {
                var b = Bytes;
                if (b == null || b.Length == 0) return "";
                var sb = new StringBuilder();
                sb.Append("B=").Append(b[0]);
                if (b.Length >= 2) sb.Append(" W=").Append(BitConverter.ToInt16(b, 0));
                if (b.Length >= 4) sb.Append(" L=").Append(BitConverter.ToInt32(b, 0));
                sb.Append("  [");
                for (int i = 0; i < Math.Min(4, b.Length); i++) sb.Append(i == 0 ? "" : " ").Append(b[i].ToString("X2"));
                return sb.Append("]").ToString();
            }
        }

        /// <summary>So với giá trị người dùng đọc trên màn hình máy: null = chưa nhập / chưa đọc được.</summary>
        public bool? Matches(out string diff)
        {
            diff = "";
            string mv = (MachineValue ?? "").Trim();
            if (mv == "" || !HasValue) return null;
            string m = MapText(Raw);
            if (m != null && m != "?" && string.Equals(m, mv, StringComparison.OrdinalIgnoreCase)) return true;
            double x;
            if (!double.TryParse(mv.Replace(',', '.'), NumberStyles.Float, IC, out x))
                return m != null ? (bool?)false : null;
            double d = Value - x;
            diff = d.ToString("0.######", IC);
            // sai số cho phép = nửa đơn vị chữ số cuối mà màn hình máy hiển thị (gõ "1100" => ±0.5, "12.37" => ±0.005)
            int dot = mv.Replace(',', '.').IndexOf('.');
            int dec = dot < 0 ? 0 : mv.Length - dot - 1;
            double tol = 0.5 * Math.Pow(10, -dec) + 1e-9;
            return Math.Abs(d) <= tol;
        }

        public AddrItem Clone() { var c = (AddrItem)MemberwiseClone(); return c; }

        // =========================================================== CSV
        static readonly string[] Header = { "Nhom", "Ten", "Tag", "Vung", "DiaChi", "Kieu", "Bit", "HeSo", "Offset", "SoLe", "DonVi", "ApSuat", "AnhXa", "GhiChu", "GiaTriMay" };

        public static List<AddrItem> Load(string path)
        {
            var list = new List<AddrItem>();
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            Dictionary<string, int> col = null;
            foreach (var line in lines)
            {
                if (line.Trim() == "" || line.TrimStart().StartsWith("#")) continue;
                var f = SplitCsv(line);
                if (col == null)
                {
                    col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < f.Count; i++) col[f[i].Trim()] = i;
                    if (!col.ContainsKey("DiaChi")) throw new FormatException("Dòng đầu file phải là tiêu đề: " + string.Join(",", Header));
                    continue;
                }
                Func<string, string> g = n => { int i; return col.TryGetValue(n, out i) && i < f.Count ? f[i].Trim() : ""; };
                var it = new AddrItem
                {
                    Group = g("Nhom") == "" ? "KHÁC" : g("Nhom"),
                    Label = g("Ten"),
                    Tag = g("Tag"),
                    Area = g("Vung") == "" ? "D" : g("Vung").ToUpperInvariant(),
                    Address = ParseInt(g("DiaChi"), 0),
                    Type = NormType(g("Kieu")),
                    Bit = ParseInt(g("Bit"), -1),
                    Scale = ParseD(g("HeSo"), 1),
                    Offset = ParseD(g("Offset"), 0),
                    Decimals = ParseInt(g("SoLe"), -1),
                    Unit = g("DonVi"),
                    Press = IsTrue(g("ApSuat")),
                    Map = g("AnhXa"),
                    Note = g("GhiChu"),
                    MachineValue = g("GiaTriMay"),
                };
                list.Add(it);
            }
            return list;
        }

        public static void Save(string path, IEnumerable<AddrItem> items)
        {
            var sb = new StringBuilder();
            sb.Append(string.Join(",", Header)).Append("\r\n");
            foreach (var it in items)
            {
                var v = new[]
                {
                    it.Group, it.Label, it.Tag, it.Area, it.Address.ToString(IC), it.Type,
                    it.Bit >= 0 ? it.Bit.ToString(IC) : "", it.Scale.ToString("R", IC), it.Offset.ToString("R", IC),
                    it.Decimals >= 0 ? it.Decimals.ToString(IC) : "", it.Unit, it.Press ? "x" : "", it.Map, it.Note, it.MachineValue
                };
                for (int i = 0; i < v.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Q(v[i])); }
                sb.Append("\r\n");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));   // có BOM để Excel đọc đúng tiếng Việt
        }

        public static string Q(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        static List<string> SplitCsv(string line)
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; }
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == ',') { r.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            r.Add(sb.ToString());
            return r;
        }

        public static string NormType(string t)
        {
            foreach (var x in Types) if (string.Equals(x, (t ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return x;
            return "Word";
        }

        public static bool IsTrue(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant();
            return s == "x" || s == "1" || s == "true" || s == "co" || s == "có";
        }

        public static int ParseInt(string s, int def)
        {
            int v;
            return int.TryParse((s ?? "").Trim(), NumberStyles.Integer, IC, out v) ? v : def;
        }

        public static double ParseD(string s, double def)
        {
            double v;
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, IC, out v) ? v : def;
        }
    }
}
