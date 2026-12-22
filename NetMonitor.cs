using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Net.NetworkInformation;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WumetaxNetMonitor {
 static class Program {
  [STAThread] static void Main(string[] args) {
   if (args.Contains("--self-test")) { Environment.ExitCode = MonitorTests.Run(); return; }
   bool created;
   using (var mutex = new Mutex(true, "WumetaxNetMonitor.SingleInstance", out created)) {
    if (!created) { MessageBox.Show("Wumetax Net Monitor 已在執行，請從系統匣開啟。"); return; }
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new MonitorForm());
   }
  }
 }

 sealed class GraphPanel : Panel {
  public const int Max = 60;
  readonly List<double> up = new List<double>(), down = new List<double>();
  public GraphPanel() { DoubleBuffered = true; BackColor = Color.White; }
  public void Push(double u, double d) {
   up.Add(u); down.Add(d);
   if (up.Count > Max) { up.RemoveAt(0); down.RemoveAt(0); }
   Invalidate();
  }
  public void Clear() { up.Clear(); down.Clear(); Invalidate(); }
  protected override void OnPaint(PaintEventArgs e) {
   var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
   g.Clear(Color.White);
   using (var border = new Pen(Color.FromArgb(220, 228, 222))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
   double peak = 1024;
   foreach (var v in up) peak = Math.Max(peak, v);
   foreach (var v in down) peak = Math.Max(peak, v);
   using (var grid = new Pen(Color.FromArgb(238, 242, 239))) { g.DrawLine(grid, 0, Height / 2, Width, Height / 2); }
   Draw(g, down, peak, Color.FromArgb(40, 120, 76));
   Draw(g, up, peak, Color.FromArgb(220, 120, 40));
   using (var f = new Font("Microsoft JhengHei UI", 7F)) using (var b = new SolidBrush(Color.Gray)) {
    g.DrawString("綠=下載  橘=上傳", f, b, Width - 90, 1);
   }
  }
  void Draw(Graphics g, List<double> data, double peak, Color color) {
   if (data.Count < 2) return;
   float step = (Width - 4) / (float)(Max - 1);
   float x0 = Width - 2 - step * (data.Count - 1);
   var pts = new PointF[data.Count];
   for (int i = 0; i < data.Count; i++) pts[i] = new PointF(x0 + step * i, (float)(Height - 4 - (data[i] / peak) * (Height - 18)));
   using (var p = new Pen(color, 1.8F)) g.DrawLines(p, pts);
  }
 }

 sealed class CornerPanel : Form {
  readonly Label reading = new Label();
  public CornerPanel(Action openMain) {
   Text = "Wumetax 即時資訊";
   FormBorderStyle = FormBorderStyle.FixedToolWindow;
   StartPosition = FormStartPosition.Manual;
   ShowInTaskbar = false;
   TopMost = true;
   ClientSize = new Size(280, 105);
   BackColor = Color.FromArgb(20, 44, 36);
   ForeColor = Color.White;
   Font = new Font("Microsoft JhengHei UI", 9);
   reading.Dock = DockStyle.Fill;
   reading.Padding = new Padding(10, 7, 6, 4);
   reading.AccessibleName = "即時流量與系統用量";
   reading.DoubleClick += delegate { openMain(); };
   Controls.Add(reading);
   FormClosing += delegate(object sender, FormClosingEventArgs e) {
    if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
   };
  }
  protected override bool ShowWithoutActivation { get { return true; } }
  public void Configure(bool dock, bool dark, int opacity, bool extra) {
   FormBorderStyle = dock ? FormBorderStyle.None : FormBorderStyle.FixedToolWindow;
   BackColor = dark ? Color.FromArgb(20,44,36) : Color.White;
   ForeColor = dark ? Color.White : Color.FromArgb(20,44,36);
   ClientSize = new Size(310, extra ? 94 : 58); Opacity = opacity / 100.0;
  }
  public void Reposition() {
   var area = Screen.FromControl(this).WorkingArea;
   Point p = new Point(Math.Max(area.Left,area.Right-Width-6),Math.Max(area.Top,area.Bottom-Height-2));
   if (Location != p) Location = p;
  }
  public void Open() {
   var area = Screen.FromPoint(Cursor.Position).WorkingArea;
   Location = new Point(Math.Max(area.Left, area.Right - Width - 12),
                        Math.Max(area.Top, area.Bottom - Height - 12));
   Show();
  }
  public void UpdateReadings(string rates, string system, string total) {
   reading.Text = String.Join("\n", new string[] {rates.Replace("\n","    "),system,total}.Where(x=>!String.IsNullOrEmpty(x)).ToArray());
  }
 }

 sealed class SystemUsage {
  [DllImport("kernel32.dll")]
  static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

  [StructLayout(LayoutKind.Sequential)]
  struct MemoryStatus {
   public uint Length, Load;
   public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
                TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
  }

  [DllImport("kernel32.dll")]
  static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

  long lastIdle, lastTotal;
  public string Sample() {
   long idle, kernel, user;
   string cpu = "—", memory = "—";
   if (GetSystemTimes(out idle, out kernel, out user)) {
    long total = kernel + user;
    if (lastTotal > 0 && total > lastTotal) {
     double busy = 1.0 - (double)(idle - lastIdle) / (total - lastTotal);
     cpu = (100 * Math.Max(0, Math.Min(1, busy))).ToString("0") + "%";
    }
    lastTotal = total;
    lastIdle = idle;
   }
   var status = new MemoryStatus();
   status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
   if (GlobalMemoryStatusEx(ref status)) {
    double used = (status.TotalPhysical - status.AvailablePhysical) / 1073741824.0;
    memory = used.ToString("0.0") + " GB (" + status.Load + "%)";
   }
   return "CPU " + cpu + "   記憶體 " + memory;
  }
 }
 sealed class MonitorForm : Form {
  const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
  const string AllId = "ALL";
  readonly ComboBox adapters = new ComboBox();
  readonly Label speed = new Label(), totals = new Label(), status = new Label();
  readonly Button details = new Button(), export = new Button();
  readonly GraphPanel graph = new GraphPanel();
  readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
  readonly NotifyIcon tray = new NotifyIcon();
  readonly Stopwatch clock = Stopwatch.StartNew();
  readonly string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WumetaxNetMonitor");
  readonly Dictionary<string, Snapshot> snapshots = new Dictionary<string, Snapshot>();
  long sessionUp, sessionDown, todayUp, todayDown;
  double peakUp, peakDown;
  DateTime day = DateTime.Today;
  string selectedId = "", selectedName = "", savedId = "";
  bool quitting, updating, useBits, sampling;
  int interval = 2000;
  long lastSave;
  bool panelEnabled, edgeMode = true, darkPanel = true, panelCpu = true, panelToday = false;
  int panelOpacity = 100;
  NetworkInterface[] activeCache = new NetworkInterface[0];
  ToolStripMenuItem topItem, bitsItem, autoItem;
  sealed class Snapshot { public long Up, Down, Ms; }
  sealed class Adapter {
   public NetworkInterface Net; public string Id, Name;
   public Adapter(NetworkInterface n) { Net = n; Id = n.Id; Name = n.Name; }
   public Adapter(string id, string name) { Id = id; Name = name; }
   public override string ToString() { return Name; }
  }

  string SettingsPath { get { return Path.Combine(dataDir, "settings.txt"); } }
  string HistoryPath { get { return Path.Combine(dataDir, "history.csv"); } }

  readonly SystemUsage usage = new SystemUsage();
  readonly Label system = new Label();
  CornerPanel corner;

  public MonitorForm() {
   corner = new CornerPanel(ShowWindow);
   Text = "Wumetax Net Monitor"; ClientSize = new Size(360, 406);
   FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
   Font = new Font("Microsoft JhengHei UI", 9F); BackColor = Color.FromArgb(246, 250, 247);
   LoadSettings();
   var title = new Label { Text = "●  NET MONITOR", ForeColor = Color.FromArgb(40, 120, 76), Font = new Font(Font.FontFamily, 11, FontStyle.Bold), AutoSize = true, Location = new Point(15, 10) };
   adapters.DropDownStyle = ComboBoxStyle.DropDownList; adapters.SetBounds(16, 38, 328, 26); adapters.SelectedIndexChanged += AdapterChanged;
   speed.SetBounds(16, 70, 328, 50); speed.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
   graph.SetBounds(16, 124, 328, 72);
   totals.SetBounds(16, 202, 328, 52);
   status.SetBounds(16, 266, 140, 24); status.ForeColor = Color.DimGray;
   details.Text = "連線詳細資料"; details.SetBounds(224, 258, 120, 30); details.Click += ShowDetails;
   export.Text = "匯出"; export.SetBounds(160, 258, 56, 30); export.Click += ExportCsv;
   system.SetBounds(16, 296, 328, 22);
   Controls.AddRange(new Control[] { title, adapters, speed, graph, totals, status, export, details, system });
   AddButton("電腦硬體資訊", 16, 328, 158, delegate { HardwareReport.Open(this); });
   AddButton("程序網路活動", 186, 328, 158, delegate { ProcessConnections.Open(this); });
   AddButton("顯示設定", 16, 366, 158, delegate { ShowSettings(); });
   AddButton("歷史流量", 186, 366, 158, delegate { ShowHistory(); });

   var menu = new ContextMenuStrip();
   menu.Items.Add("顯示視窗", null, delegate { ShowWindow(); });
   menu.Items.Add("切換右下角即時資訊", null, delegate {
    panelEnabled = !corner.Visible; ApplyPanel(); SaveSettings();
   });
   topItem = new ToolStripMenuItem("視窗置頂") { CheckOnClick = true, Checked = TopMost };
   topItem.CheckedChanged += delegate { TopMost = topItem.Checked; SaveSettings(); };
   bitsItem = new ToolStripMenuItem("以 bit/s 顯示（預設 Bytes/s）") { CheckOnClick = true, Checked = useBits };
   bitsItem.CheckedChanged += delegate { useBits = bitsItem.Checked; SaveSettings(); };
   autoItem = new ToolStripMenuItem("開機自動啟動") { CheckOnClick = true, Checked = GetAutoStart() };
   autoItem.CheckedChanged += delegate { try { SetAutoStart(autoItem.Checked); } catch { MessageBox.Show("無法變更開機啟動設定。"); } };
   var opacityMenu = new ToolStripMenuItem("透明度");
   foreach (int p in new int[] { 100, 90, 80, 70, 50 }) { int pct = p; opacityMenu.DropDownItems.Add(pct + "%", null, delegate { Opacity = pct / 100.0; SaveSettings(); }); }
   menu.Items.Add("電腦硬體資訊", null, delegate { HardwareReport.Open(this); });
   menu.Items.Add("程序網路活動", null, delegate { ProcessConnections.Open(this); });
   menu.Items.Add("顯示設定", null, delegate { ShowSettings(); });
   menu.Items.Add(topItem); menu.Items.Add(bitsItem); menu.Items.Add(autoItem); menu.Items.Add(opacityMenu);
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("重設峰值", null, delegate { peakUp = peakDown = 0; });
   menu.Items.Add("開啟資料夾", null, delegate { try { Directory.CreateDirectory(dataDir); Process.Start(dataDir); } catch { } });
   menu.Items.Add("結束", null, delegate { quitting = true; Close(); });
   tray.Icon = SystemIcons.Information; tray.Text = "Wumetax Net Monitor"; tray.ContextMenuStrip = menu; tray.Visible = true; tray.DoubleClick += delegate { ShowWindow(); };

   Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
   FormClosing += delegate(object sender, FormClosingEventArgs e) {
    if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
    timer.Stop(); timer.Dispose(); corner.Dispose(); Persist(); SaveSettings(); tray.Visible = false; tray.Dispose();
   };
   timer.Interval = interval; timer.Tick += Tick; timer.Start(); Shown += delegate { ApplyPanel(); Tick(null, EventArgs.Empty); };
  }

  void AddButton(string label,int x,int y,int width,EventHandler click) {
   var b = new Button {Text=label}; b.SetBounds(x,y,width,32); b.Click+=click; Controls.Add(b);
  }
  void ApplyPanel() { corner.Configure(edgeMode,darkPanel,panelOpacity,panelCpu||panelToday); if(panelEnabled) {if(!corner.Visible) corner.Open(); if(edgeMode) corner.Reposition();} else corner.Hide(); }
  void ShowSettings() {
   using(var f=new Form {Text="顯示設定",ClientSize=new Size(380,365),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,Font=Font}) {
    var l=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12),AutoScroll=true};
    var enable=new CheckBox {Text="顯示即時資訊面板",Checked=panelEnabled,AutoSize=true};
    var edge=new CheckBox {Text="貼齊工作列邊緣（非嵌入）",Checked=edgeMode,AutoSize=true};
    var dark=new CheckBox {Text="深色面板",Checked=darkPanel,AutoSize=true};
    var cpu=new CheckBox {Text="顯示 CPU / RAM",Checked=panelCpu,AutoSize=true};
    var today=new CheckBox {Text="顯示今日流量",Checked=panelToday,AutoSize=true};
    var bits=new CheckBox {Text="速度使用 bit/s",Checked=useBits,AutoSize=true};
    var refresh=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=150}; refresh.Items.AddRange(new object[]{"1 秒","2 秒","5 秒"}); refresh.SelectedIndex=interval==1000?0:interval==5000?2:1;
    var alpha=new NumericUpDown {Minimum=50,Maximum=100,Value=panelOpacity,Width=100};
    var save=new Button {Text="儲存設定",Width=150,Height=32,DialogResult=DialogResult.OK};
    l.Controls.AddRange(new Control[]{enable,edge,dark,cpu,today,bits,new Label{Text="更新間隔",AutoSize=true},refresh,new Label{Text="面板透明度 (%)",AutoSize=true},alpha,save}); f.Controls.Add(l); f.AcceptButton=save;
    if(f.ShowDialog(this)!=DialogResult.OK)return;
    panelEnabled=enable.Checked;edgeMode=edge.Checked;darkPanel=dark.Checked;panelCpu=cpu.Checked;panelToday=today.Checked;panelOpacity=(int)alpha.Value;useBits=bits.Checked;bitsItem.Checked=useBits;
    interval=new int[]{1000,2000,5000}[refresh.SelectedIndex];timer.Interval=interval;snapshots.Clear();ApplyPanel();SaveSettings();
   }
  }
  void ShowHistory(){Persist();ReportWindow.Open(this,"歷史流量（最近資料）",()=>Storage.History(dataDir));}
  void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

  void LoadSettings() {
   TopMost = true;
   try {
    if (!File.Exists(SettingsPath)) return;
    foreach (var line in File.ReadAllLines(SettingsPath)) {
     var kv = line.Split(new char[] { '=' }, 2); if (kv.Length != 2) continue;
     if (kv[0] == "top") TopMost = kv[1] == "1";
     else if (kv[0] == "bits") useBits = kv[1] == "1";
     else if (kv[0] == "interval") { int n; if (int.TryParse(kv[1], out n) && (n == 1000 || n == 2000 || n == 5000)) interval = n; }
     else if (kv[0] == "panel") panelEnabled = kv[1] == "1";
     else if (kv[0] == "edge") edgeMode = kv[1] == "1";
     else if (kv[0] == "dark") darkPanel = kv[1] == "1";
     else if (kv[0] == "cpu") panelCpu = kv[1] == "1";
     else if (kv[0] == "today") panelToday = kv[1] == "1";
     else if (kv[0] == "panelOpacity") { int n; if (int.TryParse(kv[1], out n) && n >= 50 && n <= 100) panelOpacity = n; }
     else if (kv[0] == "opacity") { double o; if (double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out o) && o >= 0.3 && o <= 1) Opacity = o; }
     else if (kv[0] == "adapter") { try { savedId = Encoding.UTF8.GetString(Convert.FromBase64String(kv[1])); } catch { } }
    }
   } catch { }
  }
  void SaveSettings() {
   try {
    Directory.CreateDirectory(dataDir);
    Storage.AtomicLines(SettingsPath, new string[] { "interval=" + interval, "panel=" + (panelEnabled ? 1 : 0), "edge=" + (edgeMode ? 1 : 0), "dark=" + (darkPanel ? 1 : 0), "cpu=" + (panelCpu ? 1 : 0), "today=" + (panelToday ? 1 : 0), "panelOpacity=" + panelOpacity, "top=" + (TopMost ? "1" : "0"), "bits=" + (useBits ? "1" : "0"), "opacity=" + Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture), "adapter=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId ?? "")) });
   } catch { }
  }
  static bool GetAutoStart() { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) { return k != null && k.GetValue("WumetaxNetMonitor") != null; } } catch { return false; } }
  static void SetAutoStart(bool on) {
   using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) {
    if (k == null) return;
    if (on) k.SetValue("WumetaxNetMonitor", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("WumetaxNetMonitor", false);
   }
  }

  static NetworkInterface[] Active() {
   return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && n.OperationalStatus == OperationalStatus.Up).ToArray();
  }

  void RefreshAdapters(NetworkInterface[] list) {
   string keep = selectedId;
   updating = true; adapters.Items.Clear();
   adapters.Items.Add(new Adapter(AllId, "全部網卡（合計）"));
   foreach (var n in list) adapters.Items.Add(new Adapter(n));
   if (!String.IsNullOrEmpty(keep) && keep != AllId && !list.Any(n => n.Id == keep)) adapters.Items.Add(new Adapter(keep, selectedName));
   updating = false;
   int index = -1;
   for (int i = 0; i < adapters.Items.Count; i++) if (((Adapter)adapters.Items[i]).Id == keep) index = i;
   if (index < 0 && String.IsNullOrEmpty(keep)) for (int i = 0; i < adapters.Items.Count; i++) if (((Adapter)adapters.Items[i]).Id == savedId) index = i;
   if (index < 0 && !String.IsNullOrEmpty(savedId) && savedId != AllId && String.IsNullOrEmpty(keep)) { adapters.Items.Add(new Adapter(savedId,"上次使用網卡（未連線）")); index=adapters.Items.Count-1; }
   if (index < 0) index = 0;
   adapters.SelectedIndex = index;
   if (index == adapters.SelectedIndex && ((Adapter)adapters.SelectedItem).Id != selectedId) AdapterChanged(null, EventArgs.Empty);
  }

  void AdapterChanged(object sender, EventArgs e) {
   if (updating || adapters.SelectedItem == null) return;
   var a = (Adapter)adapters.SelectedItem;
   if (a.Id != selectedId) {
    Persist(); selectedId = a.Id; selectedName = a.Name; snapshots.Clear(); graph.Clear();
    sessionUp = sessionDown = todayUp = todayDown = 0; peakUp = peakDown = 0; LoadToday(); SaveSettings();
   }
  }

  sealed class Reading { public NetworkInterface Net; public long Up, Down; }
  async void Tick(object sender, EventArgs e) {
   if (sampling || IsDisposed || quitting) return;
   sampling = true;
   try {
    var readings = await Task.Run(() => {
     var rows = new List<Reading>();
     foreach (var n in Active()) try {
      var stat = n.GetIPStatistics();
      rows.Add(new Reading { Net = n, Up = stat.BytesSent, Down = stat.BytesReceived });
     } catch { }
     return rows.ToArray();
    });
    if (IsDisposed || quitting) return;
    system.Text = usage.Sample();
    ReadTraffic(readings);
    if (corner.Visible) {
     corner.UpdateReadings(speed.Text, panelCpu ? system.Text : "", panelToday ? "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown) : "");
     if (edgeMode) corner.Reposition();
    }
   } catch { if (!IsDisposed) { status.Text = "讀取失敗，稍後重試"; snapshots.Clear(); speed.Text = "↑ —\n↓ —"; } }
   finally { sampling = false; }
  }

  void ReadTraffic(Reading[] readings) {
   if (DateTime.Today != day) {
    Persist(); day = DateTime.Today; todayUp = todayDown = 0; snapshots.Clear(); LoadToday();
   }
   activeCache = readings.Select(r => r.Net).ToArray();
   var shown = adapters.Items.Cast<Adapter>().Where(a => a.Net != null).Select(a => a.Id).ToArray();
   if (adapters.Items.Count == 0 || !shown.SequenceEqual(activeCache.Select(n => n.Id))) RefreshAdapters(activeCache);
   var targets = readings.Where(r => selectedId == AllId || r.Net.Id == selectedId).ToArray();
   long now = clock.ElapsedMilliseconds, du = 0, dd = 0;
   double ru = 0, rd = 0; bool valid = false;
   var ids = new HashSet<string>(targets.Select(r => r.Net.Id));
   foreach (string id in snapshots.Keys.Where(id => !ids.Contains(id)).ToArray()) snapshots.Remove(id);
   foreach (var r in targets) {
    Snapshot p;
    if (snapshots.TryGetValue(r.Net.Id, out p) && Storage.ValidSample(p.Ms, now, interval, p.Up, r.Up, p.Down, r.Down)) {
     long u = r.Up - p.Up, d = r.Down - p.Down;
     double seconds = (now - p.Ms) / 1000.0;
     du += u; dd += d; ru += u / seconds; rd += d / seconds; valid = true;
    }
    snapshots[r.Net.Id] = new Snapshot { Up = r.Up, Down = r.Down, Ms = now };
   }
   if (valid) {
    sessionUp += du; sessionDown += dd; todayUp += du; todayDown += dd;
    peakUp = Math.Max(peakUp, ru); peakDown = Math.Max(peakDown, rd);
    speed.Text = "↑ " + Rate(ru) + "\n↓ " + Rate(rd);
    if (Visible) graph.Push(ru, rd);
   } else speed.Text = "↑ —\n↓ —";
   string tip = speed.Text.Replace("\n", "  "); tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
   totals.Text = "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown) + "\n本次 ↑ " + Format(sessionUp) + "   ↓ " + Format(sessionDown) + "\n峰值 ↑ " + Rate(peakUp) + "   ↓ " + Rate(peakDown);
   status.Text = targets.Length == 0 ? "網路未連線" : (interval / 1000) + " 秒更新";
   if (now - lastSave >= 30000) { lastSave = now; Persist(); }
  }

  string Rate(double bytesPerSec) {
   if (!useBits) return Format((long)bytesPerSec) + "/s";
   string[] u = { "bps", "Kbps", "Mbps", "Gbps" }; double n = Math.Max(0, bytesPerSec * 8); int i = 0;
   while (n >= 1000 && i < u.Length - 1) { n /= 1000; i++; }
   return n.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
  }
  static string Format(long value) { string[] units = { "B", "KB", "MB", "GB", "TB" }; double n = Math.Max(0, value); int i = 0; while (n >= 1024 && i < units.Length - 1) { n /= 1024; i++; } return n.ToString(i == 0 ? "0" : "0.0") + " " + units[i]; }

  string LegacyStatePath { get { using (var sha = System.Security.Cryptography.SHA256.Create()) return Path.Combine(dataDir, Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(selectedId))).Replace("/", "_").Replace("+", "-") + ".txt"); } }
  string StatePath { get { return Path.Combine(dataDir, "daily", day.ToString("yyyy-MM-dd"), Path.GetFileName(LegacyStatePath)); } }
  void LoadToday() {
   try {
    var lines = File.ReadAllLines(File.Exists(StatePath) ? StatePath : LegacyStatePath);
    if (lines.Length >= 4 && lines[0] == day.ToString("yyyy-MM-dd") && Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])) == selectedId) { long.TryParse(lines[2], out todayUp); long.TryParse(lines[3], out todayDown); }
   } catch { }
  }
  void Persist() {
   if (String.IsNullOrEmpty(selectedId)) return;
   try {
    Directory.CreateDirectory(dataDir);
    Storage.AtomicLines(StatePath, new string[] { day.ToString("yyyy-MM-dd"), Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId)), todayUp.ToString(), todayDown.ToString(), Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedName ?? "")) });
   } catch { status.Text = "無法儲存今日統計"; }
  }
  void AppendHistory() {
   if (String.IsNullOrEmpty(selectedId) || (todayUp == 0 && todayDown == 0)) return;
   try {
    Directory.CreateDirectory(dataDir);
    if (!File.Exists(HistoryPath)) File.WriteAllText(HistoryPath, "date,adapter,upload_bytes,download_bytes\r\n", new UTF8Encoding(true));
    File.AppendAllText(HistoryPath, day.ToString("yyyy-MM-dd") + ",\"" + (selectedName ?? "").Replace("\"", "\"\"") + "\"," + todayUp + "," + todayDown + "\r\n", new UTF8Encoding(true));
   } catch { }
  }

  void ExportCsv(object sender, EventArgs e) {
   try {
    Persist();
    using (var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "wumetax-net-" + DateTime.Today.ToString("yyyyMMdd") + ".csv" }) {
     if (dlg.ShowDialog(this) != DialogResult.OK) return;
     var sb = new StringBuilder("date,adapter,upload_bytes,download_bytes\r\n");
     if (File.Exists(HistoryPath)) foreach (var l in File.ReadAllLines(HistoryPath).Skip(1)) sb.AppendLine(l);
     if (Directory.Exists(dataDir)) foreach (var f in Storage.ReportFiles(dataDir)) {
      var lines = File.ReadAllLines(f); DateTime date; if (lines.Length < 4 || !DateTime.TryParseExact(lines[0], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) continue;
      string name = lines.Length >= 5 ? Encoding.UTF8.GetString(Convert.FromBase64String(lines[4])) : Encoding.UTF8.GetString(Convert.FromBase64String(lines[1]));
      sb.AppendLine(lines[0] + ",\"" + name.Replace("\"", "\"\"") + "\"," + lines[2] + "," + lines[3]);
     }
     File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
    }
   } catch { MessageBox.Show("匯出失敗。"); }
  }

  void ShowDetails(object sender, EventArgs e) {
   try {
    var n = activeCache.FirstOrDefault(x => x.Id == selectedId);
    if (n == null) { if(selectedId==AllId) { var list=activeCache; ReportWindow.Open(this,"全部網卡資訊（含 IP）",()=>String.Join("\r\n\r\n",list.Select(x=>{try{return x.Name+"\r\n"+x.Description+"\r\n"+x.Speed/1000000+" Mbps\r\n"+String.Join(", ",x.GetIPProperties().UnicastAddresses.Select(a=>a.Address.ToString()).ToArray());}catch{return x.Name+"：無法讀取";}}).ToArray())); } else MessageBox.Show("請先選擇已連線的網卡。"); return; }
    var ip = n.GetIPProperties(); var v4 = ip.UnicastAddresses.Where(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToArray();
    var stat = n.GetIPStatistics(); var mac = BitConverter.ToString(n.GetPhysicalAddress().GetAddressBytes());
    var sb = new StringBuilder();
    sb.AppendLine("介面名稱： " + n.Name); sb.AppendLine("介面描述： " + n.Description); sb.AppendLine("連線類型： " + n.NetworkInterfaceType); sb.AppendLine("連線狀態： " + n.OperationalStatus);
    sb.AppendLine("連線速率： " + (n.Speed / 1000000.0).ToString("0.##") + " Mbps"); sb.AppendLine("實體位址： " + (mac.Length == 0 ? "—" : mac));
    sb.AppendLine("IPv4： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.Address.ToString()).ToArray())));
    sb.AppendLine("子網路遮罩： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.IPv4Mask == null ? "—" : x.IPv4Mask.ToString()).ToArray())));
    sb.AppendLine("IPv6： " + String.Join(", ",ip.UnicastAddresses.Where(x=>x.Address.AddressFamily==System.Net.Sockets.AddressFamily.InterNetworkV6).Select(x=>x.Address.ToString()).ToArray()));
    sb.AppendLine("預設閘道： " + String.Join(", ", ip.GatewayAddresses.Select(x => x.Address.ToString()).ToArray()));
    sb.AppendLine("DNS： " + String.Join(", ", ip.DnsAddresses.Select(x => x.ToString()).ToArray()));
    sb.AppendLine("MTU： " + SafeMtu(ip));
    sb.AppendLine("網卡累計接收： " + Format(stat.BytesReceived)); sb.AppendLine("網卡累計傳送： " + Format(stat.BytesSent));
    sb.AppendLine("丟棄封包（收/送）： " + stat.IncomingPacketsDiscarded + " / " + stat.OutgoingPacketsDiscarded);
    sb.AppendLine("錯誤封包（收/送）： " + stat.IncomingPacketsWithErrors + " / " + stat.OutgoingPacketsWithErrors);
    using (var f = new Form { Text = "連線詳細資料", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 380), MinimizeBox = false }) {
     var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = Font, Text = sb.ToString() };
     var copy = new Button { Text = "複製連線資訊（含 IP / MAC）", Dock = DockStyle.Bottom, Height = 36 }; copy.Click += delegate { ReportWindow.Copy(box.Text); };
     f.Controls.Add(box); f.Controls.Add(copy); box.Select(0, 0); f.ShowDialog(this);
    }
   } catch { MessageBox.Show("無法讀取網卡詳細資訊，請重新選擇網卡。"); }
  }
  static string SafeMtu(IPInterfaceProperties ip) { try { return ip.GetIPv4Properties().Mtu.ToString(); } catch { return "—"; } }
 }
}
