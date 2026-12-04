using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WumetaxNetMonitor {
 static class Program {
  [STAThread] static void Main() {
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
  public void Open() {
   var area = Screen.FromPoint(Cursor.Position).WorkingArea;
   Location = new Point(Math.Max(area.Left, area.Right - Width - 12),
                        Math.Max(area.Top, area.Bottom - Height - 12));
   Show();
  }
  public void UpdateReadings(string rates, string system, string total) {
   reading.Text = rates + "\n" + system + "\n" + total;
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
  bool quitting, updating, useBits;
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
   Text = "Wumetax Net Monitor"; ClientSize = new Size(360, 324);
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

   var menu = new ContextMenuStrip();
   menu.Items.Add("顯示視窗", null, delegate { ShowWindow(); });
   menu.Items.Add("切換右下角即時資訊", null, delegate {
    if (corner.Visible) corner.Hide(); else corner.Open();
   });
   topItem = new ToolStripMenuItem("視窗置頂") { CheckOnClick = true, Checked = TopMost };
   topItem.CheckedChanged += delegate { TopMost = topItem.Checked; SaveSettings(); };
   bitsItem = new ToolStripMenuItem("以 bit/s 顯示（預設 Bytes/s）") { CheckOnClick = true, Checked = useBits };
   bitsItem.CheckedChanged += delegate { useBits = bitsItem.Checked; SaveSettings(); };
   autoItem = new ToolStripMenuItem("開機自動啟動") { CheckOnClick = true, Checked = GetAutoStart() };
   autoItem.CheckedChanged += delegate { try { SetAutoStart(autoItem.Checked); } catch { MessageBox.Show("無法變更開機啟動設定。"); } };
   var opacityMenu = new ToolStripMenuItem("透明度");
   foreach (int p in new int[] { 100, 90, 80, 70, 50 }) { int pct = p; opacityMenu.DropDownItems.Add(pct + "%", null, delegate { Opacity = pct / 100.0; SaveSettings(); }); }
   menu.Items.Add(topItem); menu.Items.Add(bitsItem); menu.Items.Add(autoItem); menu.Items.Add(opacityMenu);
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("重設峰值", null, delegate { peakUp = peakDown = 0; });
   menu.Items.Add("開啟資料夾", null, delegate { try { Directory.CreateDirectory(dataDir); Process.Start(dataDir); } catch { } });
   menu.Items.Add("結束", null, delegate { quitting = true; Close(); });
   tray.Icon = SystemIcons.Information; tray.Text = "Wumetax Net Monitor"; tray.ContextMenuStrip = menu; tray.Visible = true; tray.DoubleClick += delegate { ShowWindow(); };

   Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
   FormClosing += delegate(object sender, FormClosingEventArgs e) {
    if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
    timer.Stop(); corner.Dispose(); Persist(); SaveSettings(); tray.Visible = false; tray.Dispose();
   };
   RefreshAdapters(); timer.Interval = 1000; timer.Tick += Tick; timer.Start(); Tick(null, EventArgs.Empty);
  }

  void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

  void LoadSettings() {
   TopMost = true;
   try {
    if (!File.Exists(SettingsPath)) return;
    foreach (var line in File.ReadAllLines(SettingsPath)) {
     var kv = line.Split(new char[] { '=' }, 2); if (kv.Length != 2) continue;
     if (kv[0] == "top") TopMost = kv[1] == "1";
     else if (kv[0] == "bits") useBits = kv[1] == "1";
     else if (kv[0] == "opacity") { double o; if (double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out o) && o >= 0.3 && o <= 1) Opacity = o; }
     else if (kv[0] == "adapter") { try { savedId = Encoding.UTF8.GetString(Convert.FromBase64String(kv[1])); } catch { } }
    }
   } catch { }
  }
  void SaveSettings() {
   try {
    Directory.CreateDirectory(dataDir);
    File.WriteAllLines(SettingsPath, new string[] { "top=" + (TopMost ? "1" : "0"), "bits=" + (useBits ? "1" : "0"), "opacity=" + Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture), "adapter=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId ?? "")) });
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

  void RefreshAdapters() {
   string keep = selectedId;
   var list = Active();
   updating = true; adapters.Items.Clear();
   adapters.Items.Add(new Adapter(AllId, "全部網卡（合計）"));
   foreach (var n in list) adapters.Items.Add(new Adapter(n));
   updating = false;
   int index = -1;
   for (int i = 0; i < adapters.Items.Count; i++) if (((Adapter)adapters.Items[i]).Id == keep) index = i;
   if (index < 0 && String.IsNullOrEmpty(keep)) for (int i = 0; i < adapters.Items.Count; i++) if (((Adapter)adapters.Items[i]).Id == savedId) index = i;
   if (index < 0) index = list.Length > 0 ? 1 : 0;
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

  void Tick(object sender, EventArgs e) {
   system.Text = usage.Sample();
   try { ReadTraffic(); }
   finally {
    if (corner.Visible) corner.UpdateReadings(speed.Text, system.Text,
      "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown));
   }
  }

  void ReadTraffic() {
   try {
    if (DateTime.Today != day) { AppendHistory(); day = DateTime.Today; todayUp = todayDown = 0; snapshots.Clear(); }
    var all = Active();
    var shown = adapters.Items.Cast<Adapter>().Where(a => a.Net != null).Select(a => a.Id).ToArray();
    if (!shown.SequenceEqual(all.Select(n => n.Id))) RefreshAdapters();
    var targets = selectedId == AllId ? all : all.Where(n => n.Id == selectedId).ToArray();
    if (targets.Length == 0) { speed.Text = "↑ —\n↓ —"; status.Text = "找不到已連線網卡"; return; }
    long now = clock.ElapsedMilliseconds, du = 0, dd = 0; double seconds = 0; bool valid = false;
    foreach (var n in targets) {
     var s = n.GetIPv4Statistics(); long u = s.BytesSent, d = s.BytesReceived; Snapshot p;
     if (snapshots.TryGetValue(n.Id, out p) && now > p.Ms && u >= p.Up && d >= p.Down) { du += u - p.Up; dd += d - p.Down; seconds = Math.Max(seconds, (now - p.Ms) / 1000.0); valid = true; }
     snapshots[n.Id] = new Snapshot { Up = u, Down = d, Ms = now };
    }
    if (valid && seconds > 0) {
     double ru = du / seconds, rd = dd / seconds;
     sessionUp += du; sessionDown += dd; todayUp += du; todayDown += dd;
     peakUp = Math.Max(peakUp, ru); peakDown = Math.Max(peakDown, rd);
     speed.Text = "↑ " + Rate(ru) + "\n↓ " + Rate(rd);
     graph.Push(ru, rd);
     string tip = "↑ " + Rate(ru) + "  ↓ " + Rate(rd); tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
    } else speed.Text = "↑ —\n↓ —";
    totals.Text = "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown) + "\n本次 ↑ " + Format(sessionUp) + "   ↓ " + Format(sessionDown) + "\n峰值 ↑ " + Rate(peakUp) + "   ↓ " + Rate(peakDown);
    status.Text = "每秒更新 · " + DateTime.Now.ToString("HH:mm:ss");
    if (now % 30000 < 1100) Persist();
   } catch (Exception) { status.Text = "網卡讀取失敗，稍後重試"; speed.Text = "↑ —\n↓ —"; snapshots.Clear(); }
  }

  string Rate(double bytesPerSec) {
   if (!useBits) return Format((long)bytesPerSec) + "/s";
   string[] u = { "bps", "Kbps", "Mbps", "Gbps" }; double n = Math.Max(0, bytesPerSec * 8); int i = 0;
   while (n >= 1000 && i < u.Length - 1) { n /= 1000; i++; }
   return n.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
  }
  static string Format(long value) { string[] units = { "B", "KB", "MB", "GB", "TB" }; double n = Math.Max(0, value); int i = 0; while (n >= 1024 && i < units.Length - 1) { n /= 1024; i++; } return n.ToString(i == 0 ? "0" : "0.0") + " " + units[i]; }

  string StatePath { get { using (var sha = System.Security.Cryptography.SHA256.Create()) return Path.Combine(dataDir, Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(selectedId))).Replace("/", "_").Replace("+", "-") + ".txt"); } }
  void LoadToday() {
   try {
    var lines = File.ReadAllLines(StatePath);
    if (lines.Length >= 4 && lines[0] == day.ToString("yyyy-MM-dd") && Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])) == selectedId) { long.TryParse(lines[2], out todayUp); long.TryParse(lines[3], out todayDown); }
   } catch { }
  }
  void Persist() {
   if (String.IsNullOrEmpty(selectedId)) return;
   try {
    Directory.CreateDirectory(dataDir);
    File.WriteAllLines(StatePath, new string[] { day.ToString("yyyy-MM-dd"), Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId)), todayUp.ToString(), todayDown.ToString(), Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedName ?? "")) });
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
     if (Directory.Exists(dataDir)) foreach (var f in Directory.GetFiles(dataDir, "*.txt")) {
      var lines = File.ReadAllLines(f); if (lines.Length < 4) continue;
      string name = lines.Length >= 5 ? Encoding.UTF8.GetString(Convert.FromBase64String(lines[4])) : Encoding.UTF8.GetString(Convert.FromBase64String(lines[1]));
      sb.AppendLine(lines[0] + ",\"" + name.Replace("\"", "\"\"") + "\"," + lines[2] + "," + lines[3]);
     }
     File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
    }
   } catch { MessageBox.Show("匯出失敗。"); }
  }

  void ShowDetails(object sender, EventArgs e) {
   try {
    var n = Active().FirstOrDefault(x => x.Id == selectedId);
    if (n == null) { MessageBox.Show(selectedId == AllId ? "合計模式沒有單一網卡詳細資料，請選擇特定網卡。" : "請先選擇已連線的網卡。"); return; }
    var ip = n.GetIPProperties(); var v4 = ip.UnicastAddresses.Where(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToArray();
    var stat = n.GetIPv4Statistics(); var mac = BitConverter.ToString(n.GetPhysicalAddress().GetAddressBytes());
    var sb = new StringBuilder();
    sb.AppendLine("介面名稱： " + n.Name); sb.AppendLine("介面描述： " + n.Description); sb.AppendLine("連線類型： " + n.NetworkInterfaceType); sb.AppendLine("連線狀態： " + n.OperationalStatus);
    sb.AppendLine("連線速率： " + (n.Speed / 1000000.0).ToString("0.##") + " Mbps"); sb.AppendLine("實體位址： " + (mac.Length == 0 ? "—" : mac));
    sb.AppendLine("IPv4： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.Address.ToString()).ToArray())));
    sb.AppendLine("子網路遮罩： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.IPv4Mask == null ? "—" : x.IPv4Mask.ToString()).ToArray())));
    sb.AppendLine("預設閘道： " + String.Join(", ", ip.GatewayAddresses.Select(x => x.Address.ToString()).ToArray()));
    sb.AppendLine("DNS： " + String.Join(", ", ip.DnsAddresses.Select(x => x.ToString()).ToArray()));
    sb.AppendLine("MTU： " + SafeMtu(ip));
    sb.AppendLine("網卡累計接收： " + Format(stat.BytesReceived)); sb.AppendLine("網卡累計傳送： " + Format(stat.BytesSent));
    sb.AppendLine("丟棄封包（收/送）： " + stat.IncomingPacketsDiscarded + " / " + stat.OutgoingPacketsDiscarded);
    sb.AppendLine("錯誤封包（收/送）： " + stat.IncomingPacketsWithErrors + " / " + stat.OutgoingPacketsWithErrors);
    using (var f = new Form { Text = "連線詳細資料", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 380), MinimizeBox = false }) {
     var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = Font, Text = sb.ToString() };
     f.Controls.Add(box); box.Select(0, 0); f.ShowDialog(this);
    }
   } catch { MessageBox.Show("無法讀取網卡詳細資訊，請重新選擇網卡。"); }
  }
  static string SafeMtu(IPInterfaceProperties ip) { try { return ip.GetIPv4Properties().Mtu.ToString(); } catch { return "—"; } }
 }
}
