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
   using (var border = new Pen(Color.FromArgb(224, 228, 234))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
   double peak = 1024;
   foreach (var v in up) peak = Math.Max(peak, v);
   foreach (var v in down) peak = Math.Max(peak, v);
   using (var grid = new Pen(Color.FromArgb(238, 240, 243))) { g.DrawLine(grid, 0, Height / 2, Width, Height / 2); }
   Draw(g, down, peak, Color.FromArgb(37, 99, 235));
   Draw(g, up, peak, Color.FromArgb(14, 128, 112));
   using (var f = new Font("Microsoft JhengHei UI", 7F)) using (var b = new SolidBrush(Color.Gray)) {
    g.DrawString("藍：下載  青：上傳", f, b, Math.Max(2, Width - 106), 2);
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
  readonly LinkLabel brand = Branding.Link();
  readonly Font footerFont = new Font("Microsoft JhengHei UI", 8F);
  Font ownedFont;
  bool dark;
  public CornerPanel(Action openMain) {
   Text = "Wumetax 即時資訊"; FormBorderStyle = FormBorderStyle.None;
   AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual;
   ShowInTaskbar = false; TopMost = true;
   BackColor = Color.White; ForeColor = Color.FromArgb(31,41,55);
   Font = new Font("Microsoft JhengHei UI",9);
   reading.TextAlign = ContentAlignment.MiddleLeft; reading.AccessibleName = "即時流量與系統用量";
   reading.DoubleClick += delegate { openMain(); };
   brand.Font = footerFont; brand.TextAlign = ContentAlignment.MiddleRight;
   brand.LinkBehavior = LinkBehavior.HoverUnderline;
   Controls.Add(reading); Controls.Add(brand);
   reading.Text = "↑ —\n↓ —"; ResizeToContent();
   FormClosing += delegate(object sender, FormClosingEventArgs e) {
    if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
   };
  }
  protected override bool ShowWithoutActivation { get { return true; } }
  public void Configure(bool dock,bool isDark,int opacity,bool extra) {
   dark=isDark; FormBorderStyle=dock?FormBorderStyle.None:FormBorderStyle.FixedToolWindow;
   BackColor=dark?Color.FromArgb(36,39,46):Color.White;
   ForeColor=dark?Color.FromArgb(242,244,248):Color.FromArgb(31,41,55);
   reading.ForeColor=ForeColor;
   brand.LinkColor=dark?Color.FromArgb(194,204,218):Color.FromArgb(85,99,118);
   brand.ActiveLinkColor=dark?Color.White:Color.FromArgb(31,41,55);
   Opacity=opacity/100.0; ResizeToContent(); Invalidate();
  }
  public void SetReadingFont(int size) {
   if(reading.Font.Size!=size){var old=ownedFont;ownedFont=new Font("Microsoft JhengHei UI",size);reading.Font=ownedFont;if(old!=null)old.Dispose();}
   ResizeToContent();
  }
  void ResizeToContent(){
   if(IsDisposed)return;
   int dpi; using(var g=CreateGraphics())dpi=(int)Math.Round(g.DpiX);
   int pad=Math.Max(6,8*dpi/96), gap=Math.Max(2,3*dpi/96);
   var lines=reading.Text.Replace("\r","").Split('\n');
   var screen=Screen.FromControl(this).WorkingArea;
   int limit=Math.Max(100,Math.Min(screen.Width-2*pad,480*dpi/96));
   int width=Math.Min(limit,Math.Max(190*dpi/96,lines.Max(l=>TextRenderer.MeasureText(l,reading.Font).Width)+2*pad));
   int inner=Math.Max(1,width-2*pad);
   int rh=lines.Sum(line=>TextRenderer.MeasureText(line.Length==0?" ":line,reading.Font,new Size(inner,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height);
   int fh=TextRenderer.MeasureText(brand.Text,brand.Font).Height;
   Size target=new Size(width,rh+fh+2*pad+gap);
   if(ClientSize!=target)ClientSize=target;
   reading.SetBounds(pad,pad,inner,rh); brand.SetBounds(pad,pad+rh+gap,inner,fh);
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);using(var p=new Pen(dark?Color.FromArgb(72,77,87):Color.FromArgb(215,221,230)))e.Graphics.DrawRectangle(p,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));
  }
  protected override void Dispose(bool disposing){
   if(disposing){if(ownedFont!=null){reading.Font=Font;ownedFont.Dispose();ownedFont=null;}brand.Font=Font;footerFont.Dispose();}
   base.Dispose(disposing);
  }
  public void Reposition(){
   var area=Screen.FromControl(this).WorkingArea;
   Point p=new Point(Math.Max(area.Left,area.Right-Width-8),Math.Max(area.Top,area.Bottom-Height-6));
   if(Location!=p)Location=p;
  }
  public void Open(){
   var area=Screen.FromPoint(Cursor.Position).WorkingArea;
   Location=new Point(Math.Max(area.Left,area.Right-Width-8),Math.Max(area.Top,area.Bottom-Height-6));
   Show();
  }
  public void UpdateReadings(string rates,string system,string total){
   string content=String.Join("\n",new[]{rates,system,total}.Where(x=>!String.IsNullOrEmpty(x)).ToArray());
   if(reading.Text==content)return; reading.Text=content; ResizeToContent();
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
  readonly string dataDir = Branding.DataDirectory();
  readonly Dictionary<string, Snapshot> snapshots = new Dictionary<string, Snapshot>();
  long sessionUp, sessionDown, todayUp, todayDown;
  double peakUp, peakDown, lastUp, lastDown; bool hasRate;
  DateTime day = DateTime.Today;
  string selectedId = "", selectedName = "", savedId = "";
  bool quitting, updating, sampling;
  int rateUnit=0;
  int interval = 2000;
  long lastSave;
  bool panelEnabled, edgeMode = true, darkPanel = false, panelCpu = true, panelToday = false;
  int panelOpacity = 100;
  int mainFont = 9, panelFont = 9, mainColor = Color.FromArgb(31,41,55).ToArgb();
  bool mainCompact, panelHorizontal = true, panelTips = true, swapRates, showUnitSpace = true;
  NetworkInterface[] activeCache = new NetworkInterface[0];
  ToolStripMenuItem topItem, unitItem, autoItem;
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
  readonly Label title = new Label(), firstCaption = new Label(), secondCaption = new Label(), firstValue = new Label(), secondValue = new Label();
  readonly Panel firstCard = new Panel(), secondCard = new Panel();
  readonly LinkLabel footer = Branding.Link();
  readonly List<Button> actionButtons = new List<Button>();
  Font statsFont, rateFont, captionFont;
  CornerPanel corner;

  public MonitorForm() {
   corner = new CornerPanel(ShowWindow); Icon = Branding.AppIcon; corner.Icon = Branding.AppIcon;
   Text = "Wumetax Net Monitor"; AutoScaleMode=AutoScaleMode.None; ClientSize=new Size(388,365);
   FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
   Font=new Font("Microsoft JhengHei UI",9F); BackColor=Color.FromArgb(248,249,251);ForeColor=Color.FromArgb(31,41,55);
   LoadSettings();
   if(mainColor==Color.FromArgb(24,48,36).ToArgb())mainColor=Color.FromArgb(31,41,55).ToArgb();
   title.Text="即時網路";title.ForeColor=ForeColor;title.Font=new Font(Font.FontFamily,10,FontStyle.Bold);
   adapters.DropDownStyle=ComboBoxStyle.DropDownList;adapters.FlatStyle=FlatStyle.Flat;adapters.BackColor=Color.White;adapters.SelectedIndexChanged+=AdapterChanged;
   speed.Visible=false;speed.TextChanged+=delegate{UpdateRateCards();};
   firstCard.BackColor=Color.White;secondCard.BackColor=Color.White;
   foreach(var card in new[]{firstCard,secondCard})card.Paint+=delegate(object sender,PaintEventArgs e){var c=(Panel)sender;using(var pen=new Pen(Color.FromArgb(224,228,234)))e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,c.Width-1),Math.Max(0,c.Height-1));};
   firstCard.Controls.AddRange(new Control[]{firstCaption,firstValue});secondCard.Controls.AddRange(new Control[]{secondCaption,secondValue});
   firstCaption.ForeColor=Color.FromArgb(14,115,102);secondCaption.ForeColor=Color.FromArgb(37,99,190);
   status.ForeColor=Color.FromArgb(100,116,139);
   details.Text="連線詳細";details.Click+=ShowDetails;StyleButton(details);
   export.Text="匯出 CSV";export.Click+=ExportCsv;StyleButton(export);
   footer.LinkColor=Color.FromArgb(100,116,139);footer.LinkBehavior=LinkBehavior.HoverUnderline;
   Controls.AddRange(new Control[]{title,adapters,speed,firstCard,secondCard,graph,totals,status,export,details,system,footer});
   AddButton("電腦硬體資訊",0,0,0,delegate{HardwareReport.Open(this);});
   AddButton("程序網路活動",0,0,0,delegate{ProcessConnections.Open(this);});
   AddButton("顯示設定",0,0,0,delegate{ShowSettings();});
   AddButton("歷史流量",0,0,0,delegate{ShowHistory();});
   speed.Text="上傳 —\n下載 —"; totals.Text="今日上傳 —　下載 —";system.Text="CPU —　記憶體 —";
   ApplyMainStyle();

   var menu = new ContextMenuStrip();
   menu.Items.Add("顯示視窗", null, delegate { ShowWindow(); });
   menu.Items.Add("切換右下角即時資訊", null, delegate {
    panelEnabled = !panelEnabled; ApplyPanel(); SaveSettings();
   });
   topItem = new ToolStripMenuItem("視窗置頂") { CheckOnClick = true, Checked = TopMost };
   topItem.CheckedChanged += delegate { TopMost = topItem.Checked; SaveSettings(); };
   unitItem=new ToolStripMenuItem("網速單位");
   RefreshUnitMenu();
   autoItem = new ToolStripMenuItem("開機自動啟動") { CheckOnClick = true, Checked = GetAutoStart() };
   autoItem.CheckedChanged += delegate { try { SetAutoStart(autoItem.Checked); } catch { MessageBox.Show("無法變更開機啟動設定。"); } };
   var opacityMenu = new ToolStripMenuItem("透明度");
   foreach (int p in new int[] { 100, 90, 80, 70, 50 }) { int pct = p; opacityMenu.DropDownItems.Add(pct + "%", null, delegate { Opacity = pct / 100.0; SaveSettings(); }); }
   menu.Items.Add("電腦硬體資訊", null, delegate { HardwareReport.Open(this); });
   menu.Items.Add("程序網路活動", null, delegate { ProcessConnections.Open(this); });
   menu.Items.Add("顯示設定", null, delegate { ShowSettings(); });
   menu.Items.Add(topItem); menu.Items.Add(unitItem); menu.Items.Add(autoItem); menu.Items.Add(opacityMenu);
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("重設峰值", null, delegate { peakUp = peakDown = 0; });
   menu.Items.Add("開啟資料夾", null, delegate { try { Directory.CreateDirectory(dataDir); Process.Start(dataDir); } catch { } });
   menu.Items.Add("結束", null, delegate { quitting = true; Close(); });
   tray.Icon = Branding.AppIcon; tray.Text = "Wumetax Net Monitor"; tray.ContextMenuStrip = menu; tray.Visible = true; tray.DoubleClick += delegate { ShowWindow(); };

   Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
   FormClosing += delegate(object sender, FormClosingEventArgs e) {
    if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
    timer.Stop(); timer.Dispose(); corner.Dispose(); Persist(); SaveSettings(); tray.Visible = false; tray.Dispose();
   };
   timer.Interval = interval; timer.Tick += Tick; timer.Start(); Shown += delegate { LayoutMain(); ApplyPanel(); Tick(null, EventArgs.Empty); };
  }

  static void StyleButton(Button b){
   b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(218,224,232);
   b.FlatAppearance.MouseOverBackColor=Color.FromArgb(238,242,247);
   b.FlatAppearance.MouseDownBackColor=Color.FromArgb(226,232,240);
   b.BackColor=Color.White;b.ForeColor=Color.FromArgb(31,41,55);b.Cursor=Cursors.Hand;
  }
  void AddButton(string label,int x,int y,int width,EventHandler click){
   var b=new Button{Text=label};StyleButton(b);b.Click+=click;Controls.Add(b);actionButtons.Add(b);
  }
  void UpdateRateCards(){
   string[] lines=speed.Text.Split('\n');
   for(int idx=0;idx<2;idx++){
    var caption=idx==0?firstCaption:secondCaption;var value=idx==0?firstValue:secondValue;
    string line=idx<lines.Length?lines[idx]:"—";int split=line.IndexOf(' ');
    bool down=line.StartsWith("下載")||line.StartsWith("↓");
    caption.Text=down?"↓ 下載":"↑ 上傳";caption.ForeColor=down?Color.FromArgb(37,99,190):Color.FromArgb(14,115,102);
    value.Text=(split>=0?line.Substring(split+1):line).Replace(" · ","\n");
   }
  }
  void ApplyMainStyle(){
   var oldStats=statsFont;var oldRate=rateFont;var oldCaption=captionFont;
   statsFont=new Font("Microsoft JhengHei UI",mainFont);
   rateFont=new Font("Microsoft JhengHei UI",Math.Min(18,mainFont+5),FontStyle.Bold);
   captionFont=new Font("Microsoft JhengHei UI",Math.Max(8,mainFont-1));
   totals.Font=statsFont;system.Font=statsFont;firstValue.Font=rateFont;secondValue.Font=rateFont;firstCaption.Font=captionFont;secondCaption.Font=captionFont;footer.Font=captionFont;
   speed.ForeColor=totals.ForeColor=system.ForeColor=firstValue.ForeColor=secondValue.ForeColor=Color.FromArgb(mainColor);
   if(oldStats!=null)oldStats.Dispose();if(oldRate!=null)oldRate.Dispose();if(oldCaption!=null)oldCaption.Dispose();
   UpdateRateCards();LayoutMain();
  }
  void LayoutMain(){
   int dpi; using(var g=CreateGraphics())dpi=(int)Math.Round(g.DpiX);
   Func<int,int> px=n=>Math.Max(1,n*dpi/96);
   int width=px(mainFont>=12?440:384), pad=px(12), gap=px(7), inner=width-2*pad;
   int y=pad; int titleHeight=TextRenderer.MeasureText(title.Text,title.Font).Height+px(2);
   title.SetBounds(pad,y,inner,titleHeight);y+=titleHeight+gap;
   adapters.SetBounds(pad,y,inner,Math.Max(px(25),adapters.PreferredHeight));y+=adapters.Height+gap;
   int cardWidth=(inner-gap)/2, ch=TextRenderer.MeasureText("↑ 上傳",firstCaption.Font).Height,vh=TextRenderer.MeasureText("999.9 MB/s",firstValue.Font).Height;
   if(rateUnit==2)vh*=2;
   int cardHeight=ch+vh+px(13);
   firstCard.SetBounds(pad,y,cardWidth,cardHeight);secondCard.SetBounds(pad+cardWidth+gap,y,inner-cardWidth-gap,cardHeight);
   foreach(var c in new[]{firstCaption,secondCaption})c.SetBounds(px(8),px(5),cardWidth-px(18),ch);
   foreach(var v in new[]{firstValue,secondValue})v.SetBounds(px(8),px(6)+ch,cardWidth-px(18),vh);
   y+=cardHeight+gap;
   graph.SetBounds(pad,y,inner,px(66));y+=graph.Height+gap;
   int rowHeight=TextRenderer.MeasureText("今日上傳 0.0 GB　下載 0.0 GB",statsFont).Height+px(2);
   totals.SetBounds(pad,y,inner,rowHeight*(mainCompact?1:rateUnit==2?4:3));y+=totals.Height+px(4);
   system.SetBounds(pad,y,inner,rowHeight);y+=rowHeight+gap;
   int buttonH=px(29),bw=(inner-gap)/2;
   export.SetBounds(pad,y,bw,buttonH);details.SetBounds(pad+bw+gap,y,inner-bw-gap,buttonH);y+=buttonH+px(5);
   for(int k=0;k<actionButtons.Count;k++){actionButtons[k].SetBounds(pad+(k%2)*(bw+gap),y,bw,buttonH);if(k%2==1)y+=buttonH+px(5);}
   int fh=TextRenderer.MeasureText(footer.Text,footer.Font).Height;status.SetBounds(pad,y,inner/2,fh+px(3));footer.SetBounds(pad+inner/2,y,inner-inner/2,fh+px(3));footer.TextAlign=ContentAlignment.MiddleRight;
   ClientSize=new Size(width,y+fh+px(3)+pad);
  }
  void ApplyPanel(){corner.Configure(edgeMode,darkPanel,panelOpacity,panelCpu||panelToday);corner.SetReadingFont(panelFont);if(panelEnabled){if(!corner.Visible)corner.Open();corner.UpdateReadings(PanelRates(),panelCpu?system.Text:"",panelToday?"今日 ↑ "+Format(todayUp)+"   ↓ "+Format(todayDown):"");if(edgeMode)corner.Reposition();}else corner.Hide();}
  void RefreshUnitMenu(){unitItem.DropDownItems.Clear();string[] names={"B/s（位元組）","bit/s（位元）","兩種單位同時顯示"};for(int i=0;i<names.Length;i++){int unit=i;var item=new ToolStripMenuItem(names[i]){Checked=rateUnit==i};item.Click+=delegate{rateUnit=unit;RefreshUnitMenu();UpdateSpeed();ApplyMainStyle();ApplyPanel();SaveSettings();};unitItem.DropDownItems.Add(item);}}
  void ShowSettings() {
   using(var f=new Form { Text="設定選項 · WUMETAX",Icon=Branding.AppIcon,ClientSize=new Size(560,475),StartPosition=FormStartPosition.CenterParent,MinimumSize=new Size(500,420),Font=Font }) {
    var tabs=new TabControl {Dock=DockStyle.Fill};
    var main=new TabPage("主視窗"); var widget=new TabPage("浮動面板"); var general=new TabPage("一般設定");
    tabs.TabPages.AddRange(new[]{main,widget,general});
    var a=Branding.Options(main); var b=Branding.Options(widget); var c=Branding.Options(general);
    var compact=Branding.Check(a,"簡潔模式（只顯示上傳、下載及今日）",mainCompact);
    var swap=Branding.Check(a,"交換下載與上傳的排序",swapRates);
    var space=Branding.Check(a,"數字與單位用空格分隔",showUnitSpace);
    var top=Branding.Check(a,"主視窗保持置頂",TopMost);
    var size=Branding.Number(a,"主視窗字體大小",8,13,mainFont);
    var color=Branding.ColorButton(a,"文字色彩",Color.FromArgb(mainColor));
    a.Controls.Add(new Label{Text="網速單位（主視窗及浮動面板）",AutoSize=true});
    var units=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=245};units.Items.AddRange(new object[]{"B/s（位元組）","bit/s（位元）","B/s + bit/s（同時顯示）"});units.SelectedIndex=rateUnit;a.Controls.Add(units);
    var enable=Branding.Check(b,"啟用即時資訊面板",panelEnabled);
    var edge=Branding.Check(b,"面板貼齊工作區邊緣",edgeMode);
    var dark=Branding.Check(b,"深灰浮動面板（取消為白色）",darkPanel);
    var cpu=Branding.Check(b,"顯示 CPU / RAM（浮動面板）",panelCpu);
    var today=Branding.Check(b,"顯示今日流量（浮動面板）",panelToday);
    var horizontal=Branding.Check(b,"上傳／下載水平排列",panelHorizontal);
    var tips=Branding.Check(b,"系統匣顯示即時速率提示",panelTips);
    var font2=Branding.Number(b,"面板字體大小",8,12,panelFont);
    var alpha=Branding.Number(b,"浮動面板透明度 (%)",50,100,panelOpacity);
    var refresh=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=170};refresh.Items.AddRange(new object[]{"1 秒","2 秒","5 秒"});refresh.SelectedIndex=interval==1000?0:interval==5000?2:1;
    c.Controls.Add(new Label{Text="監測更新間隔",AutoSize=true});c.Controls.Add(refresh);
    var auto=Branding.Check(c,"登入 Windows 後自動啟動",GetAutoStart());
    c.Controls.Add(new Label {Text="資料位置："+dataDir,AutoSize=true,MaximumSize=new Size(490,0)});
    var folder=new Button{Text="開啟資料資料夾",Width=180,Height=30};folder.Click+=delegate{try{Directory.CreateDirectory(dataDir);Process.Start(dataDir);}catch{}};c.Controls.Add(folder);
    var updates=new Button{Text="查看 GitHub 最新版本",Width=180,Height=30};updates.Click+=delegate{Branding.Launch("https://github.com/jimmy-is-me/wumetax-net-monitor/releases");};c.Controls.Add(updates);
    c.Controls.Add(new Label{Text="便攜模式：同一資料夾建立 portable.flag，再重新啟動。舊資料留在原位置，可手動複製。",AutoSize=true,MaximumSize=new Size(485,0)});
    var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=44,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(5)};
    var ok=new Button{Text="確定",Width=95,Height=30};var cancel=new Button{Text="取消",Width=95,Height=30,DialogResult=DialogResult.Cancel};var apply=new Button{Text="套用",Width=95,Height=30};
    Action commit=delegate {
     mainCompact=compact.Checked;swapRates=swap.Checked;showUnitSpace=space.Checked;TopMost=top.Checked;topItem.Checked=top.Checked;
     mainFont=(int)size.Value;mainColor=color.BackColor.ToArgb();rateUnit=units.SelectedIndex;RefreshUnitMenu();UpdateSpeed();
     panelEnabled=enable.Checked;edgeMode=edge.Checked;darkPanel=dark.Checked;panelCpu=cpu.Checked;panelToday=today.Checked;panelHorizontal=horizontal.Checked;panelTips=tips.Checked;
     panelFont=(int)font2.Value;panelOpacity=(int)alpha.Value;interval=new int[]{1000,2000,5000}[refresh.SelectedIndex];timer.Interval=interval;snapshots.Clear();
     try{SetAutoStart(auto.Checked);autoItem.Checked=auto.Checked;}catch{MessageBox.Show("無法儲存自動啟動設定。");}
     ApplyMainStyle();ApplyPanel();SaveSettings();
    };
    apply.Click+=delegate{commit();};ok.Click+=delegate{commit();f.DialogResult=DialogResult.OK;f.Close();};
    actions.Controls.AddRange(new Control[]{apply,cancel,ok});f.Controls.Add(tabs);f.Controls.Add(actions);f.AcceptButton=ok;f.CancelButton=cancel;f.ShowDialog(this);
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
     else if (kv[0] == "bits" && rateUnit==0) rateUnit = kv[1]=="1"?1:0;
     else if(kv[0]=="rateUnit"){int n;if(int.TryParse(kv[1],out n)&&n>=0&&n<=2)rateUnit=n;}
     else if (kv[0] == "interval") { int n; if (int.TryParse(kv[1], out n) && (n == 1000 || n == 2000 || n == 5000)) interval = n; }
     else if (kv[0] == "panel") panelEnabled = kv[1] == "1";
     else if(kv[0]=="compact")mainCompact=kv[1]=="1"; else if(kv[0]=="horizontal")panelHorizontal=kv[1]=="1"; else if(kv[0]=="tips")panelTips=kv[1]=="1"; else if(kv[0]=="swap")swapRates=kv[1]=="1"; else if(kv[0]=="space")showUnitSpace=kv[1]=="1";
     else if(kv[0]=="mainFont"){int n;if(int.TryParse(kv[1],out n)&&n>=8&&n<=13)mainFont=n;} else if(kv[0]=="panelFont"){int n;if(int.TryParse(kv[1],out n)&&n>=8&&n<=12)panelFont=n;} else if(kv[0]=="mainColor"){int n;if(int.TryParse(kv[1],out n))mainColor=n;}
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
    Storage.AtomicLines(SettingsPath, new string[] { "rateUnit="+rateUnit,"compact="+(mainCompact?1:0),"horizontal="+(panelHorizontal?1:0),"tips="+(panelTips?1:0),"swap="+(swapRates?1:0),"space="+(showUnitSpace?1:0),"mainFont="+mainFont,"panelFont="+panelFont,"mainColor="+mainColor,"interval=" + interval, "panel=" + (panelEnabled ? 1 : 0), "edge=" + (edgeMode ? 1 : 0), "dark=" + (darkPanel ? 1 : 0), "cpu=" + (panelCpu ? 1 : 0), "today=" + (panelToday ? 1 : 0), "panelOpacity=" + panelOpacity, "top=" + (TopMost ? "1" : "0"), "bits=" + (rateUnit==1 ? "1" : "0"), "opacity=" + Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture), "adapter=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(selectedId ?? "")) });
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
    sessionUp = sessionDown = todayUp = todayDown = 0; peakUp = peakDown = 0; hasRate=false;UpdateSpeed();LoadToday(); SaveSettings();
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
     corner.UpdateReadings(PanelRates(), panelCpu ? system.Text : "", panelToday ? "今日 ↑ " + Format(todayUp) + "   ↓ " + Format(todayDown) : "");
     if (edgeMode) corner.Reposition();
    }
   } catch { if (!IsDisposed) { status.Text = "讀取失敗，稍後重試"; snapshots.Clear(); hasRate=false;UpdateSpeed(); } }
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
    lastUp=ru;lastDown=rd;hasRate=true;UpdateSpeed();
    if (Visible) graph.Push(ru, rd);
   } else {hasRate=false;UpdateSpeed();}
   string tip = panelTips ? speed.Text.Replace("\n", "  ") : "Wumetax Net Monitor"; tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
   totals.Text = "今日上傳 " + Format(todayUp) + "　下載 " + Format(todayDown) + (mainCompact ? "" : "\n本次上傳 " + Format(sessionUp) + "　下載 " + Format(sessionDown) + "\n最高速率 ↑ " + FormatRate(peakUp,rateUnit==1?1:0,showUnitSpace) + "　↓ " + FormatRate(peakDown,rateUnit==1?1:0,showUnitSpace) + (rateUnit==2?"\n最高速率 ↑ "+FormatRate(peakUp,1,showUnitSpace)+"　↓ "+FormatRate(peakDown,1,showUnitSpace):""));
   status.Text = targets.Length == 0 ? "網路未連線" : (interval / 1000) + " 秒更新";
   if (now - lastSave >= 30000) { lastSave = now; Persist(); }
  }

  void UpdateSpeed(){string u=hasRate?Rate(lastUp):"—",d=hasRate?Rate(lastDown):"—";speed.Text=swapRates?"下載 "+d+"\n上傳 "+u:"上傳 "+u+"\n下載 "+d;}
  string PanelRates(){return ComposePanelRates(lastUp,lastDown,rateUnit,showUnitSpace,swapRates,panelHorizontal,hasRate);}
  internal static string ComposePanelRates(double up,double down,int unit,bool space,bool swap,bool horizontal,bool valid){
   Func<double,int,string> fmt=(v,m)=>valid?FormatRate(v,m,space):"—";
   Func<int,string> row=m=>{string u="↑ "+fmt(up,m),d="↓ "+fmt(down,m);return swap?d+"    "+u:u+"    "+d;};
   if(horizontal)return unit==2?row(0)+"\n"+row(1):row(unit);
   string a="↑ "+fmt(up,unit),b="↓ "+fmt(down,unit);return swap?b+"\n"+a:a+"\n"+b;
  }
  string Rate(double bytesPerSec){return FormatRate(bytesPerSec,rateUnit,showUnitSpace);}
  internal static string FormatRate(double bytesPerSec,int mode,bool space){
   if(mode==2)return FormatRate(bytesPerSec,0,space)+" · "+FormatRate(bytesPerSec,1,space);
   if(mode==0){var value=Format((long)bytesPerSec)+"/s";return space?value:value.Replace(" ","");}
   string[] u={"bps","Kbps","Mbps","Gbps"};double n=Math.Max(0,bytesPerSec*8);int i=0;
   while(n>=1000&&i<u.Length-1){n/=1000;i++;}
   return n.ToString(i==0?"0":"0.0")+(space?" ":"")+u[i];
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
