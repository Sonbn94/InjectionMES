using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>
    /// Giải mã bản ghi lịch sử lỗi ROBOSHOT từ gói MOLD 24i (0x0002) và tra tên lỗi tiếng Việt (16/12/2026).
    /// </summary>
    public static class FanucAlarm
    {
        const int RecordSize = 36;
        static readonly Lazy<Dictionary<int, string>> Names = new Lazy<Dictionary<int, string>>(LoadNames);

        static Dictionary<int, string> LoadNames()
        {
            var dict = new Dictionary<int, string>();
            try
            {
                var asm = typeof(FanucAlarm).Assembly;
                Stream st = asm.GetManifestResourceStream("InjectionCollector.Resources.FanucAlarmVi.txt");
                if (st == null)
                {
                    foreach (string resName in asm.GetManifestResourceNames())
                    {
                        if (resName.EndsWith("FanucAlarmVi.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            st = asm.GetManifestResourceStream(resName);
                            break;
                        }
                    }
                }
                if (st == null) return dict;
                using (st)
                using (var sr = new StreamReader(st, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        string[] parts = line.Split(new[] { '\t' }, 2);
                        int no;
                        if (parts.Length == 2 && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out no))
                        {
                            string name = parts[1].Trim();
                            if (name.Length > 0) dict[no] = name;
                        }
                    }
                }
            }
            catch { }
            return dict;
        }

        public static string Name(int no)
        {
            string s;
            return Names.Value.TryGetValue(no, out s) ? s : "Lỗi ROBOSHOT";
        }

        public static string Message(int no)
        {
            return "[HMI] " + Name(no);   // số lỗi đã có ở cột AlarmNo
        }

        public static List<HmiAlarm> Parse(byte[] data, TimeSpan clockOffset, DateTime now)
        {
            var list = new List<HmiAlarm>();
            if (data == null || data.Length == 0 || data.Length % RecordSize != 0) return list;

            DateTime maxFuture = now.AddHours(1);
            DateTime minPast = now.AddDays(-30);

            for (int o = 0; o + RecordSize <= data.Length; o += RecordSize)
            {
                try
                {
                    ushort recType = BitConverter.ToUInt16(data, o);
                    if (recType != 0 && recType != 1) continue;
                    ushort no = BitConverter.ToUInt16(data, o + 2);
                    if (no == 0 || no == 999) continue;

                    string sStart = Encoding.ASCII.GetString(data, o + 4, 16).Trim('\0', ' ');
                    DateTime start;
                    if (!DateTime.TryParseExact(sStart, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
                        continue;
                    start = start + clockOffset;
                    if (start > maxFuture || start < minPast) continue;

                    DateTime? end = null;
                    string sEnd = Encoding.ASCII.GetString(data, o + 20, 16).Trim('\0', ' ');
                    if (sEnd.Length > 0)
                    {
                        DateTime parsedEnd;
                        if (DateTime.TryParseExact(sEnd, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedEnd))
                        {
                            parsedEnd = parsedEnd + clockOffset;
                            if (parsedEnd < start) parsedEnd = start;
                            end = parsedEnd;
                        }
                    }

                    list.Add(new HmiAlarm
                    {
                        No = no,
                        Message = Message(no),
                        Start = start,
                        End = end,
                        IsClose = recType == 0
                    });
                }
                catch { }
            }
            return list;
        }
    }
}
