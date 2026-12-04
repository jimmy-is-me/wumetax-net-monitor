using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Windows.Forms;

namespace WumetaxNetMonitor {
 static class Program {
  [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MonitorForm()); }
 }
 sealed class MonitorForm : Form {
  readonly ComboBox adapters = new ComboBox();
  readonly Label speed = new Label(), totals = new Label(), status = new Label();
  readonly Button details = new Button();
  readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
  readonly NotifyIcon tray = new NotifyIcon();
  readonly Stopwatch clock = Stopwatch.StartNew();
  readonly string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WumetaxNetMonitor");
  readonly Dictionary<string, Snapshot> snapshots = new Dictionary<string, Snapshot>();
  long sessionUp, sessionDown, todayUp, todayDown;
  DateTime day = DateTime.Today;
  string selectedId = "", savedId = "";
  bool quitting, updating;
  sealed class Snapshot { public long Up, Down, Ms; }
  public MonitorForm() {
   Text = "Wumetax Net Monitor"; ClientSize = new Size(340, 205); MinimumSize = new Size(340, 205);
   FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
   Font = new Font("Microsoft JhengHei UI", 9F); BackColor = Color.FromArgb(246,250,247); TopMost = true;
   var title = new Label { Text = "●  NET MONITOR", ForeColor = Color.FromArgb(40,120,76), Font = new Font(Font.FontFamily, 11, FontStyle.Bold), AutoSize = true, Location = new Point(15,12) };
   adapters.DropDownStyle = ComboBoxStyle.DropDownList; adapters.SetBounds(16, 42, 308, 26); adapters.SelectedIndexChanged += AdapterChanged;
   speed.SetBounds(16, 76, 310, 35); speed.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
   totals.SetBounds(16, 116, 310, 42);
   status.SetBounds(16, 164, 210, 32); status.ForeColor = Color.DimGray;
   details.Text = "連線詳細資料"; details.SetBounds(216, 162, 108, 30); details.Click += ShowDetails;
   Controls.AddRange(new Control[] { title, adapters, speed, totals, status, details });
   var menu = new ContextMenuStrip(); menu.Items.Add("顯示視窗", null, delegate { ShowWindow(); }); menu.Items.Add("切換置頂", null, delegate { TopMost = !TopMost; }); menu.Items.Add("結束", null, delegate { quitting = true; Close(); });
   tray.Icon = SystemIcons.Information; tray.Text = "Wumetax Net Monitor"; tray.ContextMenuStrip = menu; tray.Visible = true; tray.DoubleClick += delegate { ShowWindow(); };
   Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
   FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; } timer.Stop(); Persist(); tray.Visible = false; tray.Dispose(); };
   RefreshAdapters(); timer.Interval = 1000; timer.Tick += Tick; timer.Start(); Tick(null, EventArgs.Empty);
  }
  void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }
  void RefreshAdapters() {
   string keep = selectedId;
   var list = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.OperationalStatus == OperationalStatus.Up).ToArray();
   updating = true; adapters.Items.Clear(); foreach (var n in list) adapters.Items.Add(new Adapter(n)); updating = false;
   int index = Array.FindIndex(list, n => n.Id == keep);
   if (index < 0 && String.IsNullOrEmpty(keep)) index = Array.FindIndex(list, n => n.Id == savedId);
   if (index < 0 && list.Length > 0) index = 0;
   if (index >= 0) adapters.SelectedIndex = index;
   else { selectedId = ""; speed.Text = "↑ —       ↓ —"; status.Text = "找不到已連線網卡"; }
  }
  sealed class Adapter { public NetworkInterface Net; public Adapter(NetworkInterface n) { Net = n; } public override string ToString() { return Net.Name; } }
  void AdapterChanged(object sender, EventArgs e) {
   if (updating || adapters.SelectedItem == null) return;
   var id = ((Adapter)adapters.SelectedItem).Net.Id;
   if (id != selectedId) { Persist(); selectedId = id; snapshots.Clear(); sessionUp = sessionDown = todayUp = todayDown = 0; LoadToday(); }
  }
  void Tick(object sender, EventArgs e) {
   try {
    if (DateTime.Today != day) { Persist(); day = DateTime.Today; todayUp = todayDown = 0; snapshots.Clear(); }
    var all = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.OperationalStatus == OperationalStatus.Up).ToArray();
    var shown = adapters.Items.Cast<Adapter>().Select(a => a.Net.Id).ToArray();
    if (!shown.SequenceEqual(all.Select(n => n.Id))) { RefreshAdapters(); all = NetworkInterface.GetAllNetworkInterfaces(); }
    var net = all.FirstOrDefault(n => n.Id == selectedId);
    if (net == null) { speed.Text = "↑ —       ↓ —"; return; }
    var stat = net.GetIPv4Statistics(); long now = clock.ElapsedMilliseconds; Snapshot prev;
    long up = stat.BytesSent, down = stat.BytesReceived;
    if (snapshots.TryGetValue(selectedId, out prev) && now > prev.Ms && up >= prev.Up && down >= prev.Down) {
     long du = up - prev.Up, dd = down - prev.Down; double seconds = (now - prev.Ms) / 1000.0;
     speed.Text = "↑ " + Format((long)(du / seconds)) + "/s   ↓ " + Format((long)(dd / seconds)) + "/s";
     sessionUp += du; sessionDown += dd; todayUp += du; todayDown += dd;
    } else speed.Text = "↑ —       ↓ —";
    snapshots[selectedId] = new Snapshot { Up = up, Down = down, Ms = now };
    totals.Text = "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown) + "\n本次 ↑ " + Format(sessionUp) + "   ↓ " + Format(sessionDown);
    status.Text = "每秒更新 · " + DateTime.Now.ToString("HH:mm:ss");
    if (now % 30000 < 1100) Persist();
   } catch (Exception) { status.Text = "網卡讀取失敗，稍後重試"; snapshots.Clear(); }
  }
  static string Format(long value) { string[] units = { "B", "KB", "MB", "GB", "TB" }; double n = Math.Max(0, value); int i = 0; while (n >= 1024 && i < units.Length - 1) { n /= 1024; i++; } return n.ToString(i == 0 ? "0" : "0.0") + " " + units[i]; }
  string StatePath { get { return Path.Combine(dataDir, Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(selectedId))).Replace("/", "_").Replace("+", "-") + ".txt"); } }
  void LoadState() { try { if (!File.Exists(StatePath)) return; var lines = File.ReadAllLines(StatePath); if (lines.Length >= 4 && lines[0] == day.ToString("yyyy-MM-dd")) { savedId = Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])); long.TryParse(lines[2], out todayUp); long.TryParse(lines[3], out todayDown); } } catch { todayUp = todayDown = 0; } }
  void LoadToday() { try { var lines = File.ReadAllLines(StatePath); if (lines.Length >= 4 && lines[0] == day.ToString("yyyy-MM-dd") && Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])) == selectedId) { long.TryParse(lines[2], out todayUp); long.TryParse(lines[3], out todayDown); } } catch { } }
  void Persist() { if (String.IsNullOrEmpty(selectedId)) return; try { Directory.CreateDirectory(dataDir); File.WriteAllLines(StatePath, new string[] { day.ToString("yyyy-MM-dd"), Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId)), todayUp.ToString(), todayDown.ToString() }); } catch { status.Text = "無法儲存今日統計"; } }
  void ShowDetails(object sender, EventArgs e) {
   try {
    var n = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x => x.Id == selectedId); if (n == null) { MessageBox.Show("請先選擇已連線的網卡。"); return; }
    var ip = n.GetIPProperties(); var v4 = ip.UnicastAddresses.Where(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToArray();
    var stat = n.GetIPv4Statistics(); var mac = BitConverter.ToString(n.GetPhysicalAddress().GetAddressBytes());
    var sb = new StringBuilder(); sb.AppendLine("介面名稱： " + n.Name); sb.AppendLine("介面描述： " + n.Description); sb.AppendLine("連線類型： " + n.NetworkInterfaceType); sb.AppendLine("連線狀態： " + n.OperationalStatus); sb.AppendLine("連線速率： " + (n.Speed / 1000000.0).ToString("0.##") + " Mbps");
    sb.AppendLine("實體位址： " + (mac.Length == 0 ? "—" : mac)); sb.AppendLine("IPv4： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.Address.ToString()).ToArray()))); sb.AppendLine("子網路遮罩： " + (v4.Length == 0 ? "—" : String.Join(", ", v4.Select(x => x.IPv4Mask == null ? "—" : x.IPv4Mask.ToString()).ToArray()))); sb.AppendLine("預設閘道： " + String.Join(", ", ip.GatewayAddresses.Select(x => x.Address.ToString()).ToArray())); sb.AppendLine("網卡累計接收： " + Format(stat.BytesReceived)); sb.AppendLine("網卡累計傳送： " + Format(stat.BytesSent));
    using (var f = new Form { Text = "連線詳細資料", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 350), MinimizeBox = false }) { var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = Font, Text = sb.ToString() }; f.Controls.Add(box); f.ShowDialog(this); }
   } catch { MessageBox.Show("無法讀取網卡詳細資訊，請重新選擇網卡。"); }
  }
 }
}


