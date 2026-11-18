using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FanucMatcher
{
    /// <summary>
    /// Công cụ đối chiếu (matching) địa chỉ PMC với màn hình máy FANUC ROBOSHOT.
    /// Chỉ FOCAS2, chỉ ĐỌC, không database. Danh sách địa chỉ lưu ở DiaChi.csv, log ở thư mục Log\.
    /// </summary>
    public class MainForm : Form
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        static readonly Color ScreenBg = Color.FromArgb(150, 205, 230);
        static readonly Color BoxBg = Color.FromArgb(175, 220, 240);
        static readonly Color RoBg = Color.FromArgb(235, 240, 245);
        static readonly Color OkBg = Color.FromArgb(200, 240, 200);
        static readonly Color BadBg = Color.FromArgb(255, 200, 200);

        readonly string _dir = Application.StartupPath;
        string IniPath { get { return Path.Combine(_dir, "FanucMatcher.ini"); } }
        string LogDir { get { return Path.Combine(_dir, "Log"); } }

        // ---- cấu hình (thanh trên) ----
        readonly TextBox _ip = new TextBox { Width = 110, Text = "192.168.1.35" };
        readonly NumericUpDown _port = new NumericUpDown { Width = 60, Minimum = 1, Maximum = 65535, Value = 8193 };
        readonly NumericUpDown _screw = new NumericUpDown { Width = 50, Minimum = 0, Maximum = 200, DecimalPlaces = 0, Value = 36 };
        readonly NumericUpDown _refD = new NumericUpDown { Width = 50, Minimum = 1, Maximum = 200, DecimalPlaces = 0, Value = 36 };
        readonly NumericUpDown _poll = new NumericUpDown { Width = 60, Minimum = 200, Maximum = 60000, Increment = 100, Value = 1000 };
        readonly Button _btnConn = new Button { Text = "Kết nối", Width = 80 };
        readonly CheckBox _chkChange = new CheckBox { Text = "Log khi đổi", AutoSize = true, Checked = true };
        readonly CheckBox _chkShot = new CheckBox { Text = "Log mỗi shot", AutoSize = true, Checked = false };
        readonly Button _btnSnap = new Button { Text = "Ghi bảng so khớp", AutoSize = true };
        readonly Button _btnLogDir = new Button { Text = "Mở thư mục Log", AutoSize = true };
        readonly Label _lblFactor = new Label { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        readonly Label _lblConn = new Label { AutoSize = true, Padding = new Padding(8, 6, 0, 0), ForeColor = Color.DarkRed, Text = "Chưa kết nối" };

        readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        readonly TabPage _tabScreen = new TabPage("Màn hình máy");
        readonly TabPage _tabGrid = new TabPage("Địa chỉ / So khớp");
        readonly TabPage _tabLog = new TabPage("Nhật ký");

        // ---- màn hình kiểu FANUC ----
        readonly FlowLayoutPanel _screen = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = ScreenBg, Padding = new Padding(4) };
        readonly Label _hdrShot = new Label { AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold) };
        readonly Label _hdrStatus = new Label { AutoSize = true, Font = new Font("Segoe UI", 10f), Padding = new Padding(20, 4, 0, 0) };
        readonly Label _hdrTime = new Label { AutoSize = true, Font = new Font("Segoe UI", 10f), Padding = new Padding(20, 4, 0, 0) };
        readonly Dictionary<AddrItem, TextBox> _boxes = new Dictionary<AddrItem, TextBox>();
        readonly ToolTip _tip = new ToolTip();
        bool _screenDirty = true;

        // ---- bảng địa chỉ ----
        readonly DataGridView _grid = new DataGridView();
        readonly Label _lblFile = new Label { AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
        string _file;
        bool _dirty;
        bool _filling;

        readonly TextBox _log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), WordWrap = false };

        List<AddrItem> _items = new List<AddrItem>();
        readonly Dictionary<AddrItem, double?> _prevRaw = new Dictionary<AddrItem, double?>();
        string _status = "";
        DateTime _lastRead;
        string _shotHeader;

        // ---- luồng đọc ----
        Thread _thread;
        volatile bool _run;
        volatile ReadKey[] _keys = new ReadKey[0];
        volatile int _pollMs = 1000;

        // cột bảng
        const int C_GROUP = 0, C_LABEL = 1, C_TAG = 2, C_AREA = 3, C_ADDR = 4, C_TYPE = 5, C_BIT = 6, C_SCALE = 7, C_OFFSET = 8,
                  C_DEC = 9, C_UNIT = 10, C_PRESS = 11, C_MAP = 12, C_RAW = 13, C_VALUE = 14, C_MACHINE = 15, C_DIFF = 16,
                  C_ALT = 17, C_NOTE = 18;

        public MainForm()
        {
            Text = "FANUC Matcher – đối chiếu địa chỉ PMC (FOCAS2, chỉ đọc)";
            Width = 1360; Height = 860;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            // ---------- thanh trên ----------
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4), WrapContents = true };
            Func<string, Label> L = t => new Label { Text = t, AutoSize = true, Padding = new Padding(6, 6, 0, 0) };
            top.Controls.AddRange(new Control[]
            {
                L("IP máy"), _ip, L("Cổng"), _port,
                L("Trục vít D"), _screw, L("Chuẩn D"), _refD, _lblFactor,
                L("Chu kỳ (ms)"), _poll, _btnConn, _lblConn,
                _chkChange, _chkShot, _btnSnap, _btnLogDir
            });
            _tip.SetToolTip(_screw, "Đường kính trục vít của máy (mm), xem màn hình THAY TRỤC XOẮN. 0 = không bù.\nMáy 192.168.10.11 = 32, các máy khác = 36.");
            _tip.SetToolTip(_refD, "Đường kính dùng khi hiệu chuẩn hệ số áp suất (2576.61) = 36. Không cần đổi.");
            _tip.SetToolTip(_chkChange, "Ghi Log\\ThayDoi_<ngày>.csv mỗi khi 1 địa chỉ đổi giá trị");
            _tip.SetToolTip(_chkShot, "Ghi Log\\TheoShot_<ngày>.csv 1 dòng (mọi địa chỉ) mỗi khi tag ShotCount tăng");
            _tip.SetToolTip(_btnSnap, "Ghi toàn bộ bảng (giá trị đọc được + giá trị máy anh nhập + lệch) ra Log\\SoKhop_<ngày giờ>.csv");

            // ---------- tab màn hình ----------
            var hdr = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = ScreenBg, Padding = new Padding(6, 4, 0, 4) };
            hdr.Controls.AddRange(new Control[] { _hdrShot, _hdrStatus, _hdrTime });
            _tabScreen.Controls.Add(_screen);
            _tabScreen.Controls.Add(hdr);

            // ---------- tab bảng ----------
            BuildGrid();
            var gbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(2) };
            gbar.Controls.AddRange(new Control[]
            {
                Btn("Thêm dòng", (s, e) => AddRow()),
                Btn("Thêm dải...", (s, e) => AddRange()),
                Btn("Xóa dòng", (s, e) => DeleteRows()),
                Btn("▲", (s, e) => MoveRow(-1)),
                Btn("▼", (s, e) => MoveRow(1)),
                Btn("Lưu", (s, e) => SaveFile(_file)),
                Btn("Lưu thành...", (s, e) => SaveAs()),
                Btn("Mở file...", (s, e) => OpenFile()),
                Btn("Xóa cột Giá trị máy", (s, e) => ClearMachine()),
                _lblFile
            });
            _tabGrid.Controls.Add(_grid);
            _tabGrid.Controls.Add(gbar);

            _tabLog.Controls.Add(_log);
            _tabs.TabPages.AddRange(new[] { _tabScreen, _tabGrid, _tabLog });
            Controls.Add(_tabs);
            Controls.Add(top);

            // ---------- sự kiện ----------
            _btnConn.Click += (s, e) => { if (_run) StopReader(); else StartReader(); };
            _btnSnap.Click += (s, e) => WriteSnapshot();
            _btnLogDir.Click += (s, e) => { Directory.CreateDirectory(LogDir); Process.Start("explorer.exe", LogDir); };
            _screw.ValueChanged += (s, e) => { UpdateFactor(); Redecode(); };
            _refD.ValueChanged += (s, e) => { UpdateFactor(); Redecode(); };
            _poll.ValueChanged += (s, e) => _pollMs = (int)_poll.Value;
            _tabs.SelectedIndexChanged += (s, e) => { if (_tabs.SelectedTab == _tabScreen && _screenDirty) BuildScreen(); };

            LoadIni();
            UpdateFactor();
            string f = _file;
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) f = Path.Combine(_dir, "DiaChi.csv");
            if (File.Exists(f)) LoadFile(f);
            else { _file = f; Log("Không có " + f + " – bảng trống, bấm 'Thêm dòng' để nhập địa chỉ."); }
            BuildScreen();
        }

        static Button Btn(string t, EventHandler h) { var b = new Button { Text = t, AutoSize = true }; b.Click += h; return b; }

        double PressFactor
        {
            get
            {
                double d = (double)_screw.Value, r = (double)_refD.Value;
                return d > 0 ? (r / d) * (r / d) : 1;
            }
        }

        void UpdateFactor()
        {
            _lblFactor.Text = "→ áp suất ×" + PressFactor.ToString("0.0000", IC);
            _lblFactor.ForeColor = PressFactor != 1 ? Color.DarkRed : Color.DimGray;
        }

        void Log(string m)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + m + "\r\n";
            if (_log.TextLength > 200000) _log.Text = _log.Text.Substring(100000);
            _log.AppendText(line);
            try
            {
                Directory.CreateDirectory(LogDir);
                File.AppendAllText(Path.Combine(LogDir, "NhatKy_" + DateTime.Now.ToString("yyyyMMdd") + ".txt"), DateTime.Now.ToString("yyyy-MM-dd ") + line, Encoding.UTF8);
            }
            catch { }
        }

        // ================================================================ BẢNG ĐỊA CHỈ
        void BuildGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.RowHeadersWidth = 30;
            _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            _grid.DefaultCellStyle.Font = new Font("Segoe UI", 9f);
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);

            Func<string, int, DataGridViewTextBoxColumn> T = (h, w) => new DataGridViewTextBoxColumn { HeaderText = h, Width = w, SortMode = DataGridViewColumnSortMode.NotSortable };
            var area = new DataGridViewComboBoxColumn { HeaderText = "Vùng", Width = 50, FlatStyle = FlatStyle.Flat };
            area.Items.AddRange(Focas2.Areas);
            var type = new DataGridViewComboBoxColumn { HeaderText = "Kiểu", Width = 65, FlatStyle = FlatStyle.Flat };
            type.Items.AddRange(AddrItem.Types);
            var press = new DataGridViewCheckBoxColumn { HeaderText = "Áp suất", Width = 50, ToolTipText = "Tick = tag áp suất, nhân hệ số trục vít" };

            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                T("Nhóm", 95), T("Tên hiển thị", 160), T("Tag", 110), area, T("Địa chỉ", 55), type, T("Bit", 32),
                T("Hệ số", 90), T("Offset", 80), T("Số lẻ", 40), T("Đơn vị", 60), press, T("Ánh xạ (giá trị=chữ;…)", 170),
                T("Raw", 80), T("Giá trị đọc", 120), T("Giá trị máy", 80), T("Lệch", 60), T("Byte/Word/Long [hex]", 230), T("Ghi chú", 260)
            });
            foreach (int c in new[] { C_RAW, C_VALUE, C_DIFF, C_ALT })
            {
                _grid.Columns[c].ReadOnly = true;
                _grid.Columns[c].DefaultCellStyle.BackColor = RoBg;
            }
            _grid.Columns[C_VALUE].DefaultCellStyle.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            _grid.Columns[C_RAW].DefaultCellStyle.Font = new Font("Consolas", 9f);
            _grid.Columns[C_ALT].DefaultCellStyle.Font = new Font("Consolas", 8.5f);
            _grid.Columns[C_MACHINE].DefaultCellStyle.BackColor = Color.LightYellow;
            _grid.Columns[C_MACHINE].ToolTipText = "Nhập giá trị đang hiện trên màn hình máy để so (số, hoặc chữ trong Ánh xạ)";
            _grid.Columns[C_LABEL].Frozen = true;

            _grid.CellValueChanged += Grid_CellValueChanged;
            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty && (_grid.CurrentCell is DataGridViewCheckBoxCell || _grid.CurrentCell is DataGridViewComboBoxCell))
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.DataError += (s, e) => { e.ThrowException = false; };
        }

        void FillGrid()
        {
            _filling = true;
            try
            {
                _grid.Rows.Clear();
                foreach (var it in _items)
                {
                    int r = _grid.Rows.Add();
                    _grid.Rows[r].Tag = it;
                    WriteRow(_grid.Rows[r], it);
                    UpdateRowValues(_grid.Rows[r], it);
                }
            }
            finally { _filling = false; }
        }

        void WriteRow(DataGridViewRow row, AddrItem it)
        {
            var c = row.Cells;
            c[C_GROUP].Value = it.Group; c[C_LABEL].Value = it.Label; c[C_TAG].Value = it.Tag;
            c[C_AREA].Value = Array.IndexOf(Focas2.Areas, it.Area) >= 0 ? it.Area : "D";
            c[C_ADDR].Value = it.Address.ToString(IC);
            c[C_TYPE].Value = it.Type;
            c[C_BIT].Value = it.Bit >= 0 ? it.Bit.ToString(IC) : "";
            c[C_SCALE].Value = it.Scale.ToString("R", IC);
            c[C_OFFSET].Value = it.Offset.ToString("R", IC);
            c[C_DEC].Value = it.Decimals >= 0 ? it.Decimals.ToString(IC) : "";
            c[C_UNIT].Value = it.Unit; c[C_PRESS].Value = it.Press; c[C_MAP].Value = it.Map;
            c[C_MACHINE].Value = it.MachineValue; c[C_NOTE].Value = it.Note;
        }

        static string S(object o) { return o == null ? "" : o.ToString(); }

        void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_filling || e.RowIndex < 0) return;
            var row = _grid.Rows[e.RowIndex];
            var it = row.Tag as AddrItem;
            if (it == null) return;
            var c = row.Cells;
            string old = it.Key + "/" + it.Type;
            switch (e.ColumnIndex)
            {
                case C_GROUP: it.Group = S(c[C_GROUP].Value).Trim(); if (it.Group == "") it.Group = "KHÁC"; break;
                case C_LABEL: it.Label = S(c[C_LABEL].Value).Trim(); break;
                case C_TAG: it.Tag = S(c[C_TAG].Value).Trim(); break;
                case C_AREA: it.Area = S(c[C_AREA].Value).Trim().ToUpperInvariant(); break;
                case C_ADDR: it.Address = AddrItem.ParseInt(S(c[C_ADDR].Value), it.Address); break;
                case C_TYPE: it.Type = AddrItem.NormType(S(c[C_TYPE].Value)); break;
                case C_BIT: it.Bit = AddrItem.ParseInt(S(c[C_BIT].Value), -1); break;
                case C_SCALE: it.Scale = AddrItem.ParseD(S(c[C_SCALE].Value), 1); break;
                case C_OFFSET: it.Offset = AddrItem.ParseD(S(c[C_OFFSET].Value), 0); break;
                case C_DEC: it.Decimals = AddrItem.ParseInt(S(c[C_DEC].Value), -1); break;
                case C_UNIT: it.Unit = S(c[C_UNIT].Value).Trim(); break;
                case C_PRESS: it.Press = c[C_PRESS].Value is bool && (bool)c[C_PRESS].Value; break;
                case C_MAP: it.Map = S(c[C_MAP].Value).Trim(); break;
                case C_MACHINE: it.MachineValue = S(c[C_MACHINE].Value).Trim(); break;
                case C_NOTE: it.Note = S(c[C_NOTE].Value).Trim(); break;
                default: return;
            }
            _dirty = true;
            UpdateTitle();
            if (it.Key + "/" + it.Type != old) { it.HasValue = false; it.Bytes = null; _prevRaw.Remove(it); UpdateKeys(); }
            else if (it.Bytes != null) it.Decode(it.Bytes, PressFactor);
            if (e.ColumnIndex == C_GROUP || e.ColumnIndex == C_LABEL || e.ColumnIndex == C_UNIT || e.ColumnIndex == C_TAG
                || e.ColumnIndex == C_ADDR || e.ColumnIndex == C_AREA || e.ColumnIndex == C_TYPE)
                _screenDirty = true;
            UpdateRowValues(row, it);
            TextBox tb;
            if (_boxes.TryGetValue(it, out tb)) tb.Text = it.ValueText;
        }

        void UpdateRowValues(DataGridViewRow row, AddrItem it)
        {
            var c = row.Cells;
            c[C_RAW].Value = it.HasValue ? it.RawText : (it.Error != null ? "ERR" : "");
            c[C_VALUE].Value = it.HasValue ? it.ValueText : (it.Error ?? "");
            c[C_ALT].Value = it.AltText;
            string diff;
            bool? m = it.Matches(out diff);
            c[C_DIFF].Value = m == null ? "" : (m.Value ? "✓ " : "✗ ") + diff;
            Color bg = m == null ? RoBg : (m.Value ? OkBg : BadBg);
            c[C_DIFF].Style.BackColor = bg;
            c[C_VALUE].Style.BackColor = m == null ? RoBg : bg;
        }

        void UpdateTitle()
        {
            _lblFile.Text = "File: " + (_file ?? "(chưa lưu)") + (_dirty ? "  *chưa lưu*" : "") + "   (" + _items.Count + " địa chỉ)";
            _lblFile.ForeColor = _dirty ? Color.DarkRed : Color.Black;
        }

        DataGridViewRow CurrentRow { get { return _grid.CurrentCell != null ? _grid.Rows[_grid.CurrentCell.RowIndex] : null; } }

        void AddRow()
        {
            var cur = CurrentRow != null ? CurrentRow.Tag as AddrItem : null;
            var it = new AddrItem { Group = cur != null ? cur.Group : "KHÁC", Area = cur != null ? cur.Area : "D", Type = cur != null ? cur.Type : "Word", Address = cur != null ? cur.Address + cur.Size : 0 };
            int idx = cur != null ? _items.IndexOf(cur) + 1 : _items.Count;
            _items.Insert(idx, it);
            AfterListChange(idx);
        }

        void AddRange()
        {
            using (var f = new RangeDialog())
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var cur = CurrentRow != null ? CurrentRow.Tag as AddrItem : null;
                int idx = cur != null ? _items.IndexOf(cur) + 1 : _items.Count, first = idx;
                var proto = new AddrItem { Type = f.Type };
                int step = Math.Max(1, f.Step > 0 ? f.Step : proto.Size);
                int n = 0;
                for (int a = f.From; a <= f.To && n < 500; a += step, n++)
                    _items.Insert(idx++, new AddrItem { Group = f.Group, Area = f.Area, Address = a, Type = f.Type, Label = f.Area + a });
                AfterListChange(first);
                Log("Đã thêm " + n + " địa chỉ " + f.Area + f.From + "–" + f.To + " (" + f.Type + ")");
            }
        }

        void DeleteRows()
        {
            var rows = _grid.SelectedCells.Cast<DataGridViewCell>().Select(c => c.RowIndex).Distinct().OrderByDescending(i => i).ToList();
            if (rows.Count == 0) return;
            if (MessageBox.Show(this, "Xóa " + rows.Count + " dòng đang chọn?", "Xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            foreach (int r in rows) { var it = _grid.Rows[r].Tag as AddrItem; _items.Remove(it); _prevRaw.Remove(it); }
            AfterListChange(Math.Min(rows.Last(), _items.Count - 1));
        }

        void MoveRow(int d)
        {
            var row = CurrentRow;
            if (row == null) return;
            var it = row.Tag as AddrItem;
            int i = _items.IndexOf(it), j = i + d;
            if (j < 0 || j >= _items.Count) return;
            _items[i] = _items[j]; _items[j] = it;
            int col = _grid.CurrentCell.ColumnIndex;
            AfterListChange(j, col);
        }

        void AfterListChange(int selectRow, int col = C_LABEL)
        {
            _dirty = true;
            _screenDirty = true;
            FillGrid();
            UpdateKeys();
            UpdateTitle();
            if (selectRow >= 0 && selectRow < _grid.Rows.Count)
            {
                _grid.CurrentCell = _grid.Rows[selectRow].Cells[col];
            }
        }

        void ClearMachine()
        {
            foreach (var it in _items) it.MachineValue = "";
            FillGrid();
            _dirty = true; UpdateTitle();
        }

        // ---------------------------------------------------------------- file
        void LoadFile(string f)
        {
            try
            {
                _items = AddrItem.Load(f);
                _file = f;
                _dirty = false;
                _prevRaw.Clear();
                FillGrid();
                UpdateKeys();
                _screenDirty = true;
                UpdateTitle();
                Log("Đã mở " + f + " (" + _items.Count + " địa chỉ)");
            }
            catch (Exception ex) { MessageBox.Show(this, "Không đọc được " + f + ":\n" + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        bool SaveFile(string f)
        {
            if (string.IsNullOrEmpty(f)) return SaveAs();
            try
            {
                _grid.EndEdit();
                AddrItem.Save(f, _items);
                _file = f; _dirty = false;
                UpdateTitle();
                SaveIni();
                Log("Đã lưu " + f);
                if (_screenDirty && _tabs.SelectedTab == _tabScreen) BuildScreen();
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, "Không lưu được:\n" + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
        }

        bool SaveAs()
        {
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = Path.GetFileName(_file ?? "DiaChi.csv"), InitialDirectory = _dir })
                return d.ShowDialog(this) == DialogResult.OK && SaveFile(d.FileName);
        }

        void OpenFile()
        {
            if (!ConfirmDiscard()) return;
            using (var d = new OpenFileDialog { Filter = "CSV (*.csv)|*.csv|Tất cả|*.*", InitialDirectory = _dir })
                if (d.ShowDialog(this) == DialogResult.OK) { LoadFile(d.FileName); BuildScreen(); SaveIni(); }
        }

        bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            var r = MessageBox.Show(this, "Bảng địa chỉ đã sửa nhưng chưa lưu. Lưu lại?", "Chưa lưu", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            return r == DialogResult.No || SaveFile(_file);
        }

        // ================================================================ MÀN HÌNH KIỂU FANUC
        void BuildScreen()
        {
            _screen.SuspendLayout();
            _screen.Controls.Clear();
            _boxes.Clear();
            foreach (var grp in _items.GroupBy(i => i.Group))      // GroupBy giữ thứ tự xuất hiện
            {
                var tbl = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, BackColor = BoxBg, Font = new Font("Segoe UI", 9f) };
                for (int c = 0; c < 3; c++) tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                int row = 0;
                foreach (var it in grp)
                {
                    var lbl = new Label { Text = it.DisplayName, AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 9.5f) };
                    var tb = new TextBox
                    {
                        ReadOnly = true, Width = string.IsNullOrWhiteSpace(it.Map) ? 90 : 170, TextAlign = HorizontalAlignment.Right,
                        Font = new Font("Consolas", 10f, FontStyle.Bold), BackColor = Color.White, TabStop = false, Text = it.ValueText, Cursor = Cursors.Hand
                    };
                    _tip.SetToolTip(tb, it.AddrText + " " + it.Type + (it.Tag != "" ? "  [" + it.Tag + "]" : "") + (it.Press ? "  (áp suất – bù trục vít)" : "")
                        + (it.Note != "" ? "\n" + it.Note : "") + "\nBấm đúp để tới dòng trong bảng địa chỉ");
                    var item = it;
                    tb.DoubleClick += (s, e) => GoToRow(item);
                    var unit = new Label { Text = it.Unit, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Color.DimGray };
                    tbl.Controls.Add(lbl, 0, row); tbl.Controls.Add(tb, 1, row); tbl.Controls.Add(unit, 2, row);
                    _boxes[it] = tb;
                    row++;
                }
                var g = new GroupBox { Text = grp.Key, AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), BackColor = BoxBg, Margin = new Padding(4), Padding = new Padding(6) };
                g.Controls.Add(tbl);
                _screen.Controls.Add(g);
            }
            _screen.ResumeLayout(true);
            _screenDirty = false;
            UpdateHeader();
        }

        void GoToRow(AddrItem it)
        {
            foreach (DataGridViewRow r in _grid.Rows)
                if (r.Tag == it)
                {
                    _tabs.SelectedTab = _tabGrid;
                    _grid.CurrentCell = r.Cells[C_MACHINE];
                    _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, r.Index - 5);
                    return;
                }
        }

        void UpdateHeader()
        {
            var shot = _items.FirstOrDefault(i => string.Equals(i.Tag, "ShotCount", StringComparison.OrdinalIgnoreCase));
            _hdrShot.Text = "Số SHOT: " + (shot != null && shot.HasValue ? shot.NumText : "-");
            _hdrStatus.Text = (_run ? _status : "Chưa kết nối") + "    Trục vít D" + _screw.Value + " → áp ×" + PressFactor.ToString("0.0000", IC);
            _hdrTime.Text = _lastRead == DateTime.MinValue ? "" : "Cập nhật: " + _lastRead.ToString("HH:mm:ss");
        }

        // ================================================================ ĐỌC (luồng riêng)
        class ReadKey { public string Area; public int Address, Len; public string Key { get { return Area + Address; } } }

        class ReadResult
        {
            public readonly Dictionary<string, byte[]> Bytes = new Dictionary<string, byte[]>();
            public readonly Dictionary<string, string> Errors = new Dictionary<string, string>();
            public string Status;
            public int Calls;
            public DateTime Time = DateTime.Now;
        }

        /// <summary>Mỗi địa chỉ đọc ít nhất 4 byte (để hiện B/W/L); kiểu Double đọc 8.</summary>
        void UpdateKeys()
        {
            var d = new Dictionary<string, ReadKey>();
            foreach (var it in _items)
            {
                if (Focas2.AreaCode(it.Area) < 0) continue;
                int len = Math.Max(4, it.Size);
                ReadKey k;
                if (d.TryGetValue(it.Key, out k)) k.Len = Math.Max(k.Len, len);
                else d[it.Key] = new ReadKey { Area = it.Area.ToUpperInvariant(), Address = it.Address, Len = len };
            }
            _keys = d.Values.ToArray();
        }

        void StartReader()
        {
            string ip = _ip.Text.Trim();
            if (ip == "") { MessageBox.Show(this, "Nhập IP máy."); return; }
            ushort port = (ushort)_port.Value;
            _pollMs = (int)_poll.Value;
            _run = true;
            _prevRaw.Clear();
            _btnConn.Text = "Ngắt";
            _ip.Enabled = _port.Enabled = false;
            _lblConn.Text = "Đang kết nối " + ip + "...";
            _lblConn.ForeColor = Color.DarkOrange;
            SaveIni();
            _thread = new Thread(() => ReaderLoop(ip, port)) { IsBackground = true, Name = "FOCAS" };
            _thread.Start();
        }

        void StopReader()
        {
            _run = false;
            _btnConn.Enabled = false;
            var t = _thread;
            if (t != null && !t.Join(8000)) Log("Luồng đọc chưa dừng kịp (đang chờ máy trả lời).");
            _thread = null;
            _btnConn.Enabled = true;
            _btnConn.Text = "Kết nối";
            _ip.Enabled = _port.Enabled = true;
            _lblConn.Text = "Đã ngắt";
            _lblConn.ForeColor = Color.DarkRed;
            UpdateHeader();
        }

        void Post(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void ReaderLoop(string ip, ushort port)
        {
            var conn = new FocasConn();
            while (_run)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    if (!conn.Connected)
                    {
                        conn.Connect(ip, port, 5);
                        string sys;
                        try { sys = conn.ReadSysInfo(); } catch (Exception ex) { sys = "sysinfo lỗi: " + ex.Message; }
                        Post(() => { Log("Đã kết nối " + ip + ":" + port + " – " + sys); _lblConn.Text = "Đã kết nối " + ip; _lblConn.ForeColor = Color.DarkGreen; });
                    }
                    var res = ReadAll(conn, _keys);
                    try { res.Status = conn.ReadStatus(); res.Calls++; } catch (FocasError ex) { if (!conn.Connected) throw; res.Status = ex.Message; }
                    Post(() => OnResult(res));
                }
                catch (FocasError ex)
                {
                    bool lost = !conn.Connected;
                    string msg = ex.Message;
                    Post(() =>
                    {
                        Log("FOCAS: " + msg + (lost ? " – thử lại sau 3 s" : ""));
                        if (lost) { _lblConn.Text = "Mất kết nối – đang thử lại"; _lblConn.ForeColor = Color.DarkRed; }
                    });
                    if (lost) { for (int i = 0; i < 30 && _run; i++) Thread.Sleep(100); continue; }
                }
                catch (DllNotFoundException)
                {
                    Post(() => { Log("Không tìm thấy Fwlib32.dll cạnh FanucMatcher.exe – chép các file Fwlib*.dll vào cùng thư mục."); StopReader(); });
                    break;
                }
                catch (Exception ex)
                {
                    string msg = ex.Message;
                    Post(() => Log("Lỗi: " + msg));
                }
                int wait = _pollMs - (int)sw.ElapsedMilliseconds;
                while (wait > 0 && _run) { Thread.Sleep(Math.Min(100, wait)); wait -= 100; }
            }
            conn.Disconnect();
            Post(() => Log("Đã ngắt kết nối."));
        }

        /// <summary>Gộp các địa chỉ gần nhau cùng vùng thành dải (≤128 byte, khe ≤32); dải lỗi thì đọc lẻ từng địa chỉ.</summary>
        static ReadResult ReadAll(FocasConn conn, ReadKey[] keys)
        {
            var res = new ReadResult();
            foreach (var g in keys.GroupBy(k => k.Area))
            {
                var list = g.OrderBy(k => k.Address).ToList();
                int i = 0;
                while (i < list.Count)
                {
                    int start = list[i].Address, end = start + list[i].Len, j = i + 1;
                    while (j < list.Count && list[j].Address - end <= 32 && Math.Max(end, list[j].Address + list[j].Len) - start <= 128)
                    {
                        end = Math.Max(end, list[j].Address + list[j].Len);
                        j++;
                    }
                    byte[] data = null;
                    try { data = conn.ReadBytes(g.Key, start, end - start); res.Calls++; }
                    catch (FocasError) { if (!conn.Connected) throw; }
                    for (int k = i; k < j; k++)
                    {
                        var key = list[k];
                        if (data != null)
                        {
                            var b = new byte[key.Len];
                            Buffer.BlockCopy(data, key.Address - start, b, 0, key.Len);
                            res.Bytes[key.Key] = b;
                            continue;
                        }
                        // đọc lẻ: thử đủ độ dài, không được thì thử 2 rồi 1 byte (địa chỉ cuối vùng)
                        foreach (int len in new[] { key.Len, 2, 1 })
                        {
                            if (len > key.Len) continue;
                            try { res.Bytes[key.Key] = conn.ReadBytes(g.Key, key.Address, len); res.Calls++; res.Errors.Remove(key.Key); break; }
                            catch (FocasError ex) { if (!conn.Connected) throw; res.Errors[key.Key] = ex.Message; }
                        }
                    }
                    i = j;
                }
            }
            return res;
        }

        // ================================================================ KẾT QUẢ (luồng giao diện)
        void OnResult(ReadResult res)
        {
            if (!_run) return;
            _status = res.Status ?? "";
            _lastRead = res.Time;
            double pf = PressFactor;
            var changes = new List<string>();
            var shot = _items.FirstOrDefault(i => string.Equals(i.Tag, "ShotCount", StringComparison.OrdinalIgnoreCase));
            double? shotBefore = shot != null && shot.HasValue ? (double?)shot.Raw : null;

            foreach (var it in _items)
            {
                byte[] b; string err;
                if (res.Bytes.TryGetValue(it.Key, out b) && it.Decode(b, pf)) { }
                else
                {
                    it.HasValue = false;
                    it.Bytes = b;
                    it.Error = res.Errors.TryGetValue(it.Key, out err) ? err : "không đọc được";
                }
                double? prev;
                bool had = _prevRaw.TryGetValue(it, out prev);
                double? now = it.HasValue ? (double?)it.Raw : null;
                if (had && prev != null && now != null && prev.Value != now.Value)
                    changes.Add(ChangeLine(res.Time, it, prev.Value));
                _prevRaw[it] = now;
            }

            // giao diện
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var it = r.Tag as AddrItem;
                if (it != null) UpdateRowValues(r, it);
            }
            foreach (var kv in _boxes)
            {
                string txt = kv.Key.ValueText;
                var tb = kv.Value;
                if (tb.Text != txt)
                {
                    bool first = tb.Text == "-" || tb.Text == "" || tb.Text == "ERR";
                    tb.BackColor = first ? Color.White : Color.Yellow;      // ô vừa đổi: vàng 10 giây
                    tb.Tag = first ? null : (object)res.Time;
                    tb.Text = txt;
                }
                else if (tb.Tag is DateTime && (res.Time - (DateTime)tb.Tag).TotalSeconds > 10) { tb.BackColor = Color.White; tb.Tag = null; }
            }
            UpdateHeader();

            if (changes.Count > 0)
            {
                foreach (var c in changes) Log("ĐỔI " + c.Replace(",", "  "));
                if (_chkChange.Checked) WriteChanges(changes);
            }
            if (_chkShot.Checked && shot != null && shot.HasValue && shotBefore != null && shot.Raw != shotBefore.Value)
                WriteShotRow(res.Time);
        }

        static string ChangeLine(DateTime t, AddrItem it, double prevRaw)
        {
            string prevVal = (prevRaw * it.Scale + it.Offset).ToString("0.###", IC);
            return string.Join(",", new[]
            {
                t.ToString("yyyy-MM-dd HH:mm:ss"), AddrItem.Q(it.AddrText), AddrItem.Q(it.Tag), AddrItem.Q(it.DisplayName),
                prevRaw.ToString("0.###", IC), it.RawText, AddrItem.Q(it.ValueText), AddrItem.Q(it.Unit)
            });
        }

        void WriteChanges(List<string> lines)
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                string f = Path.Combine(LogDir, "ThayDoi_" + DateTime.Now.ToString("yyyyMMdd") + ".csv");
                var sb = new StringBuilder();
                if (!File.Exists(f)) sb.Append("ThoiGian,DiaChi,Tag,Ten,RawCu,RawMoi,GiaTriMoi,DonVi\r\n");
                foreach (var l in lines) sb.Append(l).Append("\r\n");
                File.AppendAllText(f, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception ex) { Log("Không ghi được log thay đổi: " + ex.Message); }
        }

        void WriteShotRow(DateTime t)
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                string f = Path.Combine(LogDir, "TheoShot_" + DateTime.Now.ToString("yyyyMMdd") + ".csv");
                string header = "ThoiGian," + string.Join(",", _items.Select(i => AddrItem.Q((i.Tag != "" ? i.Tag : i.DisplayName) + " " + i.AddrText)));
                var sb = new StringBuilder();
                if (!File.Exists(f) || header != _shotHeader) sb.Append(header).Append("\r\n");
                _shotHeader = header;
                sb.Append(t.ToString("yyyy-MM-dd HH:mm:ss"));
                foreach (var i in _items) sb.Append(',').Append(i.HasValue ? i.NumText : "");
                sb.Append("\r\n");
                File.AppendAllText(f, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception ex) { Log("Không ghi được log theo shot: " + ex.Message); }
        }

        void WriteSnapshot()
        {
            _grid.EndEdit();
            try
            {
                Directory.CreateDirectory(LogDir);
                string f = Path.Combine(LogDir, "SoKhop_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                var sb = new StringBuilder();
                sb.Append("# May," + AddrItem.Q(_ip.Text.Trim()) + ",TrucVit D," + _screw.Value + ",Chuan D," + _refD.Value
                    + ",He so ap," + PressFactor.ToString("0.0000", IC) + ",Doc luc," + (_lastRead == DateTime.MinValue ? "chua doc" : _lastRead.ToString("yyyy-MM-dd HH:mm:ss"))
                    + ",Trang thai," + AddrItem.Q(_status) + "\r\n");
                sb.Append("Nhom,Ten,Tag,DiaChi,Kieu,Raw,GiaTriDoc,DonVi,GiaTriMay,Lech,Khop,HeSo,Offset,ApSuat,ByteWordLong,GhiChu\r\n");
                int ok = 0, bad = 0;
                foreach (var it in _items)
                {
                    string diff;
                    bool? m = it.Matches(out diff);
                    if (m == true) ok++; else if (m == false) bad++;
                    sb.Append(string.Join(",", new[]
                    {
                        AddrItem.Q(it.Group), AddrItem.Q(it.Label), AddrItem.Q(it.Tag), it.AddrText, it.Type, it.RawText,
                        AddrItem.Q(it.HasValue ? it.ValueText : (it.Error ?? "")), AddrItem.Q(it.Unit), AddrItem.Q(it.MachineValue), diff,
                        m == null ? "" : (m.Value ? "OK" : "SAI"), it.Scale.ToString("R", IC), it.Offset.ToString("R", IC), it.Press ? "x" : "",
                        AddrItem.Q(it.AltText), AddrItem.Q(it.Note)
                    })).Append("\r\n");
                }
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true));
                Log("Đã ghi bảng so khớp: " + f + " (khớp " + ok + ", sai " + bad + ")");
                MessageBox.Show(this, "Đã ghi " + f + "\nKhớp: " + ok + "   Sai: " + bad, "Bảng so khớp", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, "Không ghi được:\n" + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        /// <summary>Đổi đường kính trục vít: giải mã lại từ byte đã đọc.</summary>
        void Redecode()
        {
            double pf = PressFactor;
            foreach (var it in _items) if (it.Bytes != null) it.Decode(it.Bytes, pf);
            foreach (DataGridViewRow r in _grid.Rows) { var it = r.Tag as AddrItem; if (it != null) UpdateRowValues(r, it); }
            foreach (var kv in _boxes) kv.Value.Text = kv.Key.ValueText;
            UpdateHeader();
        }

        // ================================================================ INI
        void LoadIni()
        {
            if (!File.Exists(IniPath)) return;
            try
            {
                foreach (var line in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "Ip": _ip.Text = v; break;
                        case "Port": _port.Value = Clamp(_port, AddrItem.ParseD(v, 8193)); break;
                        case "ScrewDiameter": _screw.Value = Clamp(_screw, AddrItem.ParseD(v, 36)); break;
                        case "PressRefDiameter": _refD.Value = Clamp(_refD, AddrItem.ParseD(v, 36)); break;
                        case "PollMs": _poll.Value = Clamp(_poll, AddrItem.ParseD(v, 1000)); break;
                        case "LogOnChange": _chkChange.Checked = AddrItem.IsTrue(v); break;
                        case "LogEachShot": _chkShot.Checked = AddrItem.IsTrue(v); break;
                        case "AddressFile": _file = Path.IsPathRooted(v) ? v : Path.Combine(_dir, v); break;
                    }
                }
            }
            catch (Exception ex) { Log("Không đọc được FanucMatcher.ini: " + ex.Message); }
        }

        static decimal Clamp(NumericUpDown n, double v) { return Math.Max(n.Minimum, Math.Min(n.Maximum, (decimal)v)); }

        void SaveIni()
        {
            try
            {
                string file = _file ?? "DiaChi.csv";
                if (file.StartsWith(_dir + "\\", StringComparison.OrdinalIgnoreCase)) file = file.Substring(_dir.Length + 1);
                File.WriteAllText(IniPath,
                    "; FANUC Matcher – tự lưu khi kết nối / lưu bảng\r\n" +
                    "Ip=" + _ip.Text.Trim() + "\r\n" +
                    "Port=" + _port.Value + "\r\n" +
                    "ScrewDiameter=" + _screw.Value + "\r\n" +
                    "PressRefDiameter=" + _refD.Value + "\r\n" +
                    "PollMs=" + _poll.Value + "\r\n" +
                    "LogOnChange=" + (_chkChange.Checked ? 1 : 0) + "\r\n" +
                    "LogEachShot=" + (_chkShot.Checked ? 1 : 0) + "\r\n" +
                    "AddressFile=" + file + "\r\n", new UTF8Encoding(false));
            }
            catch (Exception ex) { Log("Không lưu được FanucMatcher.ini: " + ex.Message); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _grid.EndEdit();
            if (!ConfirmDiscard()) { e.Cancel = true; return; }
            _run = false;
            SaveIni();
            base.OnFormClosing(e);
        }
    }

    /// <summary>Hộp thoại thêm nhiều địa chỉ liên tiếp (dò vùng chưa biết).</summary>
    internal class RangeDialog : Form
    {
        readonly ComboBox _area = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 60 };
        readonly NumericUpDown _from = new NumericUpDown { Maximum = 65535, Width = 80 };
        readonly NumericUpDown _to = new NumericUpDown { Maximum = 65535, Width = 80 };
        readonly NumericUpDown _step = new NumericUpDown { Maximum = 64, Width = 60 };
        readonly ComboBox _type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
        readonly TextBox _group = new TextBox { Width = 140, Text = "DÒ" };

        public string Area { get { return (string)_area.SelectedItem; } }
        public int From { get { return (int)_from.Value; } }
        public int To { get { return (int)_to.Value; } }
        public int Step { get { return (int)_step.Value; } }
        public string Type { get { return (string)_type.SelectedItem; } }
        public string Group { get { return _group.Text.Trim() == "" ? "DÒ" : _group.Text.Trim(); } }

        public RangeDialog()
        {
            Text = "Thêm dải địa chỉ";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9f);
            _area.Items.AddRange(Focas2.Areas); _area.SelectedIndex = 0;
            _type.Items.AddRange(AddrItem.Types); _type.SelectedItem = "Word";
            _from.Value = 5500; _to.Value = 5620; _step.Value = 0;

            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(10) };
            Action<string, Control> add = (l, c) => { t.Controls.Add(new Label { Text = l, AutoSize = true, Anchor = AnchorStyles.Left }); t.Controls.Add(c); };
            add("Vùng", _area); add("Từ địa chỉ", _from); add("Đến địa chỉ", _to);
            add("Bước (0 = theo kiểu)", _step); add("Kiểu", _type); add("Nhóm", _group);
            var ok = new Button { Text = "Thêm", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Hủy", DialogResult = DialogResult.Cancel };
            var p = new FlowLayoutPanel { AutoSize = true };
            p.Controls.AddRange(new Control[] { ok, cancel });
            t.Controls.Add(new Label { Text = "Tối đa 500 dòng mỗi lần.", AutoSize = true, ForeColor = Color.DimGray });
            t.Controls.Add(p);
            Controls.Add(t);
            AcceptButton = ok; CancelButton = cancel;
        }
    }
}
