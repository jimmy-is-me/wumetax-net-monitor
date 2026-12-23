using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Wumetax Net Monitor")]
[assembly: AssemblyCompany("WUMETAX / 末特數位科技有限公司")]
[assembly: AssemblyProduct("Wumetax Net Monitor")]
[assembly: AssemblyCopyright("Copyright © 2026 WUMETAX")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace WumetaxNetMonitor {
 static class Branding {
  internal static readonly Icon AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
  internal static string DataDirectory() {
   var folder=Path.GetDirectoryName(Application.ExecutablePath);
   if(File.Exists(Path.Combine(folder,"portable.flag")))return Path.Combine(folder,"WumetaxNetMonitor-data");
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WumetaxNetMonitor");
  }
  internal static void Launch(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show("無法開啟連結。");}}
  internal static LinkLabel Link(){
   var link=new LinkLabel{Text="Powered by Wumetax",TextAlign=ContentAlignment.MiddleCenter,LinkColor=Color.FromArgb(33,110,70),AutoSize=false};
   link.LinkClicked+=delegate{Launch("https://wumetax.com/");};return link;
  }
  internal static FlowLayoutPanel Options(TabPage page){
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(14)};page.Controls.Add(p);return p;
  }
  internal static CheckBox Check(FlowLayoutPanel p,string text,bool value){var c=new CheckBox{Text=text,Checked=value,AutoSize=true,Margin=new Padding(3,5,3,5)};p.Controls.Add(c);return c;}
  internal static NumericUpDown Number(FlowLayoutPanel p,string text,int min,int max,int value){
   var r=new FlowLayoutPanel{Width=475,Height=34,WrapContents=false};r.Controls.Add(new Label{Text=text,Width=245,TextAlign=ContentAlignment.MiddleLeft,Height=25});var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,Width=85};r.Controls.Add(n);p.Controls.Add(r);return n;
  }
  internal static Button ColorButton(FlowLayoutPanel p,string text,Color initial){
   var r=new FlowLayoutPanel{Width=475,Height=35};r.Controls.Add(new Label{Text=text,Width=245,Height=25,TextAlign=ContentAlignment.MiddleLeft});
   var c=new Button{Width=85,Height=25,BackColor=initial,UseVisualStyleBackColor=false};c.Click+=delegate{using(var d=new ColorDialog{Color=c.BackColor})if(d.ShowDialog()==DialogResult.OK)c.BackColor=d.Color;};r.Controls.Add(c);p.Controls.Add(r);return c;
  }
 }
 // A child STATIC control hosted in an identifiable empty native taskbar gap.
 // No shell injection, no resizing of shell-owned controls, no Explorer restart.
 // Unsupported layouts (including some Windows 11 builds) fall back to the floating panel.
 sealed class TaskbarWidget : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct RECT {public int L,T,R,B;}
  [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
  delegate bool EnumProc(IntPtr hwnd,IntPtr lparam);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string c,string t);
  [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr p,EnumProc callback,IntPtr param);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int max);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r);
  [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr h,ref POINT p);
  [DllImport("user32.dll")]static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SetWindowText(IntPtr h,string text);
  [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,uint flags);
  [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
  [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
  IntPtr hwnd,parent,font;
  int lastFont; string lastText="";
  public bool Embedded {get{return hwnd!=IntPtr.Zero && IsWindow(hwnd);}}
  public bool TryShow(string text,int size){
   try{
    var bar=FindWindow("Shell_TrayWnd",null); RECT bounds;
    if(bar==IntPtr.Zero||!IsWindowVisible(bar)||!GetWindowRect(bar,out bounds)||bounds.R-bounds.L<350||bounds.B-bounds.T<24||bounds.B-bounds.T>110){Dispose();return false;}
    IntPtr tray=IntPtr.Zero, tasks=IntPtr.Zero;
    EnumChildWindows(bar,delegate(IntPtr h,IntPtr param){
     var name=new StringBuilder(128);GetClassName(h,name,name.Capacity);
     if(name.ToString()=="TrayNotifyWnd"&&IsWindowVisible(h))tray=h;
     if(name.ToString()=="MSTaskListWClass"&&IsWindowVisible(h))tasks=h;
     return true;
    },IntPtr.Zero);
    RECT tr,ta;
    if(tray==IntPtr.Zero||tasks==IntPtr.Zero||!GetWindowRect(tray,out tr)||!GetWindowRect(tasks,out ta)){Dispose();return false;}
    int width=Math.Max(152,size*19),height=bounds.B-bounds.T;
    // Require an actual unused gap, and never move or reserve space from other shell windows.
    int gap=tr.L-ta.R;
    if(gap<width+10||tr.L>bounds.R||ta.R<bounds.L){Dispose();return false;}
    POINT pos=new POINT{X=tr.L-width-5,Y=bounds.T};if(!ScreenToClient(bar,ref pos)){Dispose();return false;}
    if(parent!=bar||!Embedded||lastFont!=size){
     Dispose();parent=bar;
     hwnd=CreateWindowEx(0x00000004|0x08000000,"STATIC","",unchecked((int)0x50000001),pos.X,pos.Y,width,height,bar,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
     if(hwnd==IntPtr.Zero){Dispose();return false;}
     using(var f=new Font("Segoe UI",size,FontStyle.Regular))font=f.ToHfont();
     SendMessage(hwnd,0x0030,font,new IntPtr(1));lastFont=size;
    }
    if(!SetWindowPos(hwnd,IntPtr.Zero,pos.X,pos.Y,width,height,0x0010|0x0040)){Dispose();return false;}
    string normalized=text.Replace("\n","\r\n");
    if(lastText!=normalized){if(!SetWindowText(hwnd,normalized)){Dispose();return false;}lastText=normalized;}
    return true;
   }catch{Dispose();return false;}
  }
  public void Dispose(){
   if(hwnd!=IntPtr.Zero){if(IsWindow(hwnd))DestroyWindow(hwnd);hwnd=IntPtr.Zero;}
   if(font!=IntPtr.Zero){DeleteObject(font);font=IntPtr.Zero;}
   parent=IntPtr.Zero;lastFont=0;lastText="";
  }
 }
}
