using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using InjectionCollector.Core;

namespace InjectionCollector.Drivers
{
    /// <summary>Nơi trao đổi file EM63: thư mục (local/UNC) hoặc FTP.</summary>
    public interface IEm63Transport
    {
        void Write(string file, string content);
        string ReadOrNull(string file);
        void Delete(string file);
    }

    public class FolderTransport : IEm63Transport
    {
        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        readonly string _dir;
        public FolderTransport(string dir) { _dir = dir; Directory.CreateDirectory(dir); }

        public void Write(string f, string c)
        {
            // Ghi file tạm rồi đổi tên => máy không đọc phải file đang ghi dở
            string tmp = Path.Combine(_dir, f + ".tmp"), dst = Path.Combine(_dir, f);
            File.WriteAllText(tmp, c, Encoding.ASCII);
            // 03/12/2026: máy / chương trình khác đang giữ file đích → thử lại 3 lần, cách 200 ms
            for (int i = 1; ; i++)
            {
                try
                {
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(tmp, dst);
                    return;
                }
                catch (IOException) when (i < 3) { Thread.Sleep(200); }
            }
        }

        public string ReadOrNull(string f)
        {
            string p = Path.Combine(_dir, f);
            if (!File.Exists(p)) return null;
            try
            {
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Latin1))
                    return sr.ReadToEnd();
            }
            catch (IOException) { return null; }   // máy đang ghi, đọc lại lần sau
        }

        public void Delete(string f) { try { File.Delete(Path.Combine(_dir, f)); } catch { } }
    }

    public class FtpTransport : IEm63Transport
    {
        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        readonly string _base; readonly NetworkCredential _cred;

        public FtpTransport(string url, string user, string pass)
        { _base = url.TrimEnd('/') + "/"; _cred = new NetworkCredential(user, pass); }

        FtpWebRequest Req(string f, string method)
        {
            var r = (FtpWebRequest)WebRequest.Create(_base + f);
            r.Method = method; r.Credentials = _cred; r.UseBinary = true; r.UsePassive = true;
            r.KeepAlive = false; r.Timeout = 10000;
            return r;
        }

        public void Write(string f, string c)
        {
            var r = Req(f, WebRequestMethods.Ftp.UploadFile);
            var data = Encoding.ASCII.GetBytes(c);
            using (var s = r.GetRequestStream()) s.Write(data, 0, data.Length);
            r.GetResponse().Dispose();
        }

        public string ReadOrNull(string f)
        {
            try
            {
                using (var resp = Req(f, WebRequestMethods.Ftp.DownloadFile).GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Latin1))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                var fr = ex.Response as FtpWebResponse;
                if (fr != null && fr.StatusCode == FtpStatusCode.ActionNotTakenFileUnavailable) return null;
                throw;
            }
        }

        public void Delete(string f)
        {
            try { Req(f, WebRequestMethods.Ftp.DeleteFile).GetResponse().Dispose(); } catch { }
        }
    }

    /// <summary>
    /// Máy có option Euromap 63 (Sumitomo, Niigata, FANUC...). Trao đổi file qua thư mục chia sẻ hoặc FTP.
    /// ConfigJson:
    /// { "SessionPath":"D:\\EM63\\IM-21", "FtpUser":"", "FtpPassword":"", "MachineSidePath":"",
    ///   "ResponseTimeoutSec":30, "ShotInterval":1,
    ///   "ShotCounterTag":"ActCntCyc", "CycleTimeTag":"ActTimCyc", "AlarmTag":"",
    ///   "Parameters":["DATE","TIME","ActCntCyc","ActTimCyc","ActTimFill","ActStrCsh"] }
    /// </summary>
    public class Em63Driver : IMachineDriver
    {
        const string JobName = "COLLECT";
        readonly IEm63Transport _tr;
        readonly string _machineSidePath, _shotTag, _cycleTag, _alarmTag;
        readonly int _timeout, _shotInterval;
        readonly List<string> _params = new List<string>();
        readonly HashSet<string> _setpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int _session;
        string _lastDat;                            // nội dung COLLECT.DAT lần đọc trước (nhận biết dữ liệu shot mới – 03/12/2026)
        /// <summary>MachineRunner đặt: trả true khi luồng đang bị yêu cầu dừng → ExecuteJob thoát sớm thay vì chờ hết ResponseTimeoutSec (03/12/2026).</summary>
        public Func<bool> StopCheck;

        public bool IsConnected { get; private set; }

        public Em63Driver(string configJson)
        {
            var cfg = MiniJson.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson) as Dictionary<string, object>;
            string path = MiniJson.Str(cfg, "SessionPath", "");
            if (path == "") throw new ArgumentException("Euromap63: thiếu SessionPath trong ConfigJson");
            _tr = path.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)
                ? (IEm63Transport)new FtpTransport(path, MiniJson.Str(cfg, "FtpUser", "anonymous"), MiniJson.Str(cfg, "FtpPassword", ""))
                : new FolderTransport(path);
            _machineSidePath = MiniJson.Str(cfg, "MachineSidePath", "");
            _timeout = (int)MiniJson.Num(cfg, "ResponseTimeoutSec", 30);
            _shotInterval = Math.Max(1, (int)MiniJson.Num(cfg, "ShotInterval", 1));
            _shotTag = MiniJson.Str(cfg, "ShotCounterTag", "ActCntCyc");
            _cycleTag = MiniJson.Str(cfg, "CycleTimeTag", "ActTimCyc");
            _alarmTag = MiniJson.Str(cfg, "AlarmTag", "");
            var ps = MiniJson.Arr(cfg, "Parameters");
            if (ps != null) foreach (var p in ps) if (p != null) _params.Add(p.ToString());
            if (_params.Count == 0) _params.AddRange(new[] { "DATE", "TIME", "ActCntCyc", "ActTimCyc" });
            if (!_params.Contains(_shotTag)) _params.Add(_shotTag);
            // Thông số cài đặt: tên bắt đầu bằng "Set" (quy ước Euromap 63) hoặc liệt kê trong "SetpointTags"
            foreach (var p in _params) if (p.StartsWith("Set", StringComparison.OrdinalIgnoreCase)) _setpoints.Add(p);
            var sp = MiniJson.Arr(cfg, "SetpointTags");
            if (sp != null) foreach (var p in sp) if (p != null) { _setpoints.Add(p.ToString()); if (!_params.Contains(p.ToString())) _params.Add(p.ToString()); }
        }

        string MPath(string f) { return string.IsNullOrWhiteSpace(_machineSidePath) ? f : Path.Combine(_machineSidePath, f); }

        public void Connect()
        {
            string job =
                "JOB " + JobName + " RESPONSE \"" + MPath(JobName + ".LOG") + "\";\r\n" +
                "REPORT " + JobName + " REWRITE \"" + MPath(JobName + ".DAT") + "\"\r\n" +
                "  START IMMEDIATE\r\n  STOP NEVER\r\n  CYCLIC SHOT " + _shotInterval + "\r\n" +
                "  PARAMETERS\r\n    " + string.Join(", ", _params) + ";\r\n";
            ExecuteJob(JobName, job, _timeout, false);
            _lastDat = null;
            IsConnected = true;
        }

        void ExecuteJob(string jobName, string jobText, int timeoutSec, bool ignoreStop)
        {
            _session = (_session + 1) % 10000;
            string sess = "SESS" + _session.ToString("0000");
            _tr.Delete(sess + ".RSP");
            _tr.Write(jobName + ".JOB", jobText);
            _tr.Write(sess + ".REQ", _session.ToString("00000000") + " EXECUTE \"" + MPath(jobName + ".JOB") + "\";\r\n");
            DateTime until = DateTime.Now.AddSeconds(timeoutSec);
            while (DateTime.Now < until)
            {
                if (!ignoreStop && StopCheck != null && StopCheck()) throw new OperationCanceledException("EM63: dừng khi đang chờ máy trả lời");
                string rsp = _tr.ReadOrNull(sess + ".RSP");
                if (rsp != null)
                {
                    _tr.Delete(sess + ".RSP");
                    if (rsp.IndexOf("ERROR", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new Exception("EM63 lỗi job " + jobName + ": " + rsp.Trim() + " " + _tr.ReadOrNull(jobName + ".LOG"));
                    return;
                }
                Thread.Sleep(300);
            }
            throw new TimeoutException("EM63: máy không trả lời " + sess + ".RSP sau " + timeoutSec + "s");
        }

        public Reading Read()
        {
            var r = new Reading { Setpoints = _setpoints, SlowRefreshed = false };
            string txt = _tr.ReadOrNull(JobName + ".DAT");
            if (string.IsNullOrWhiteSpace(txt)) return r;

            r.SlowRefreshed = txt != _lastDat;       // chỉ coi là "đã đọc mới" khi file COLLECT.DAT đổi (có shot mới) – 03/12/2026
            _lastDat = txt;
            var lines = txt.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return r;
            var names = SplitCsv(lines[0]);
            var vals = SplitCsv(lines[lines.Length - 1]);
            for (int i = 0; i < names.Count && i < vals.Count; i++)
            {
                double d;
                if (double.TryParse(vals[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    r.Values[names[i]] = d;
            }
            double v;
            if (r.Values.TryGetValue(_shotTag, out v)) r.ShotCounter = (long)Math.Round(v);
            if (_cycleTag != "" && r.Values.TryGetValue(_cycleTag, out v) && v > 0) r.CycleTimeSec = v;
            if (_alarmTag != "" && r.Values.TryGetValue(_alarmTag, out v)) { r.Alarm = v != 0; if (v != 0) r.AlarmText = _alarmTag; }
            return r;
        }

        static List<string> SplitCsv(string line)
        {
            var res = new List<string>(); var sb = new StringBuilder(); bool q = false;
            foreach (char c in line)
            {
                if (c == '"') q = !q;
                else if (c == ',' && !q) { res.Add(sb.ToString().Trim()); sb.Clear(); }
                else if (c != ';') sb.Append(c);
            }
            res.Add(sb.ToString().Trim());
            return res;
        }

        public void Disconnect()
        {
            if (!IsConnected) return;
            try { ExecuteJob("STOPREP", "JOB STOPREP RESPONSE \"" + MPath("STOPREP.LOG") + "\";\r\nABORT REPORT " + JobName + ";\r\n", Math.Min(_timeout, 3), true); }   // 03/12/2026: chờ tối đa 3 s
            catch { }
            IsConnected = false;
        }

        public void Dispose() { Disconnect(); }
    }
}
