using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.IO;using System.Linq;using System.Runtime.InteropServices;using System.Threading;using System.Threading.Tasks;using System.Windows.Forms;using Microsoft.Win32;

public class Panel1:Form{
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int n);
 readonly float k;DateTime hidden=DateTime.MinValue;bool busy;string note="";
 readonly Color Bg=Color.FromArgb(243,243,243),Card=Color.White,Ink=Color.FromArgb(27,27,27),Sub=Color.FromArgb(96,96,96),Acc=Color.FromArgb(0,95,184);
 // Ticked = stays running in the meeting. Never-seen programs: work ones stay, the rest stop.
 readonly Dictionary<string,bool> keep=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
 bool Keep(AppItem a){bool k;return keep.TryGetValue(a.Path,out k)?k:Core.IsWork(a);}
 string PickFile{get{return Path.Combine(Core.Dir,"keep.txt");}}
 public bool Real;
 public Panel1(){
  using(var g=CreateGraphics())k=g.DpiX/96f;
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;BackColor=Bg;AutoScaleMode=AutoScaleMode.None;RightToLeft=Core.Ar?RightToLeft.Yes:RightToLeft.No;Font=new Font("Segoe UI",10f);Text=Core.T("وضع الاجتماع","Meeting mode");DoubleBuffered=true;
  if(File.Exists(PickFile))foreach(var s in File.ReadAllLines(PickFile))if(s.Length>1)keep[s.Substring(1)]=s[0]=='+';
  Deactivate+=(s,e)=>{if(Real&&!busy){hidden=DateTime.Now;Hide();}};
 }
 // Opened from the Quick Settings button (or by running the exe again); no icon by the clock.
 public void StartHidden(){Real=true;var h=Handle;
  var m=new ContextMenuStrip{RightToLeft=Core.Ar?RightToLeft.Yes:RightToLeft.No};m.Items.Add(Core.T("رجّع كل حاجة","Bring everything back"),null,(s,e)=>Run(End));m.Items.Add(Core.T("اقفل البرنامج","Close this program"),null,(s,e)=>Run(End,()=>Application.Exit()));ContextMenuStrip=m;
  SystemEvents.SessionEnding+=(s,e)=>{Core.Thaw(null);};
  if(!Core.InMeeting&&Core.State().Count>0){Core.Thaw(null);Core.Log("thawed leftovers at start");}
 }
 public void Pop(){Build();Core.CloseQuickSettings();var a=Screen.PrimaryScreen.WorkingArea;Location=new Point(a.Right-Width-S(12),a.Bottom-Height-S(12));int r=2;DwmSetWindowAttribute(Handle,33,ref r,4);fgAtPop=GetForegroundWindow();GetAsyncKeyState(1);GetAsyncKeyState(2);Show();Activate();SetForegroundWindow(Handle);}
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int k);
 IntPtr fgAtPop;
 // Close like Quick Settings does, even when the panel opened without taking focus.
 public void HideIfLeft(){if(!Visible||busy)return;if((GetAsyncKeyState(1)!=0||GetAsyncKeyState(2)!=0)&&!Bounds.Contains(Cursor.Position)){hidden=DateTime.Now;Hide();return;}var f=GetForegroundWindow();if(f==Handle){fgAtPop=IntPtr.Zero;return;}if(f!=IntPtr.Zero&&f!=fgAtPop){hidden=DateTime.Now;Hide();}}
 int S(int v){return(int)Math.Round(v*k);}
 Label Lab(Control p,string t,int x,int y,int w,int h,float sz,Color c,bool bold=false){var l=new Label{Text=t,ForeColor=c,BackColor=Color.Transparent,Font=new Font("Segoe UI",sz,bold?FontStyle.Bold:FontStyle.Regular),Bounds=new Rectangle(S(x),S(y),S(w),S(h)),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,RightToLeft=Core.Ar?RightToLeft.Yes:RightToLeft.No};p.Controls.Add(l);return l;}
 Button Btn(Control p,string t,int x,int y,int w,int h,bool main,Action f){var b=new Button{Text=t,FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(S(x),S(y),S(w),S(h)),BackColor=main?Acc:Card,ForeColor=main?Color.White:Ink,Font=new Font("Segoe UI",main?11f:9.5f,main?FontStyle.Bold:FontStyle.Regular),Enabled=!busy,RightToLeft=Core.Ar?RightToLeft.Yes:RightToLeft.No};b.FlatAppearance.BorderColor=main?Acc:Color.FromArgb(215,215,215);b.Click+=(s,e)=>f();p.Controls.Add(b);return b;}
 static string Size1(long mb){return mb>=1024?(mb/1024.0).ToString("0.0")+Core.T(" جيجا"," GB"):mb+Core.T(" ميجا"," MB");}
 public void Build(){
  SuspendLayout();foreach(Control c in Controls.Cast<Control>().ToList())c.Dispose();Controls.Clear();
  var apps=Core.List();bool on=Core.InMeeting;const int W=372;int y=12;
  Lab(this,on?Core.T("وضع الاجتماع شغال","Meeting mode is on"):Core.T("وضع الاجتماع","Meeting mode"),56,y,W-72,28,13f,Ink,true);
  // Closes the panel only: starts nothing and changes nothing. Esc does the same.
  var x=Btn(this,"\uE8BB",10,y-2,34,30,false,()=>{hidden=DateTime.Now;Hide();});x.Font=new Font("Segoe MDL2 Assets",8.5f);x.BackColor=Bg;x.FlatAppearance.BorderSize=0;x.FlatAppearance.MouseOverBackColor=Color.FromArgb(225,225,225);x.AccessibleName=Core.T("اقفل","Close");x.TabStop=false;CancelButton=x;y+=28;
  Lab(this,Core.T("الرام الفاضية: ","Free memory: ")+Size1(Core.FreeMB())+(note==""?"":"  •  "+note),16,y,W-32,22,9f,Sub);y+=30;
  var st=Core.State();Func<AppItem,bool> stoppedNow=a=>st.Any(q=>string.Equals(q.Path,a.Path,StringComparison.OrdinalIgnoreCase));
  var pick=on?apps.Where(a=>stoppedNow(a)||a.Browser).ToList():apps;var work=on?apps.Where(a=>!pick.Contains(a)).ToList():new List<AppItem>();
  Lab(this,on?Core.T("البرامج اللي وقفتها","Programs you stopped"):Core.T("علّم على اللي عايزه يفضل شغال، والباقي هيقف","Tick what should keep running; the rest will stop"),16,y,W-32,22,9.5f,Sub);y+=26;
  int rows=Math.Min(pick.Count,8);var box=new Panel{Bounds=new Rectangle(S(12),S(y),S(W-24),S(rows*46+4)),BackColor=Card,AutoScroll=pick.Count>8,RightToLeft=RightToLeft.No};Controls.Add(box);
  int ry=2,iw=W-24-(pick.Count>8?20:0);
  foreach(var a0 in pick){var a=a0;bool stopped=stoppedNow(a);
   string sub=a.Browser?(on?(stopped?Core.T("التابات القديمة متهدّية","Old tabs are slowed down"):Core.T("شغال عادي","Running normally")):Core.T("لو مش متعلّم: تاباته تتهدّى بس","If not ticked, its tabs only slow down")):(stopped?Core.T("واقف مكانه","Stopped where it was"):a.Title);
   if(on){Lab(box,a.Name,96,ry,iw-106,25,10f,Ink);Lab(box,sub,96,ry+24,iw-106,18,8.5f,Sub);
    if(a.Browser)Btn(box,Core.T("شباك جديد","New window"),8,ry+8,84,28,false,()=>{Hide();Core.OpenBrowser(a.Path);});
    else if(stopped)Btn(box,Core.T("رجّعه","Resume"),8,ry+8,84,28,false,()=>Run(()=>{Core.Thaw(a.Path);}));}
   else{var cb=new CheckBox{Bounds=new Rectangle(S(iw-34),S(ry+10),S(24),S(24)),Checked=Keep(a),CheckAlign=ContentAlignment.MiddleCenter,AccessibleName=a.Name,Tag=a.Path};cb.CheckedChanged+=(s,e)=>{Remember(pick,box);};box.Controls.Add(cb);
    EventHandler t=(s,e)=>cb.Checked=!cb.Checked;Lab(box,a.Name,84,ry,iw-124,25,10f,Ink).Click+=t;Lab(box,sub,84,ry+24,iw-124,18,8.5f,Sub).Click+=t;Lab(box,Size1(a.MB),8,ry+12,72,20,9f,Sub).Click+=t;}
   ry+=46;}
  y+=rows*46+12;
  if(work.Count>0){Lab(this,Core.T("شغالين عادي: ","Running normally: ")+string.Join(Core.T("، ",", "),work.Select(a=>a.Name)),16,y,W-32,22,9f,Sub);y+=26;}
  if(!on){Lab(this,Core.T("احفظ شغلك المفتوح الأول.","Save your open work first."),16,y,W-32,20,9f,Color.FromArgb(157,93,0));y+=26;}
  if(busy)Lab(this,Core.T("ثانية واحدة...","One moment..."),16,y+6,W-32,28,11f,Ink,true);else if(on)Btn(this,Core.T("خلصت الاجتماع","End meeting"),12,y,W-24,42,true,()=>Run(End));
  else Btn(this,Core.T("ابدأ اجتماع","Start meeting"),12,y,W-24,42,true,()=>{Remember(pick,box);var sel=pick.Where(a=>!Keep(a)).ToList();Run(()=>Begin(sel));});
  y+=54;ClientSize=new Size(S(W),S(y));
  // Laid out right to left above; mirrored when Windows is in a left-to-right language.
  if(!Core.Ar){foreach(Control c in box.Controls)c.Left=S(iw)-c.Left-c.Width;foreach(Control c in Controls)c.Left=S(W)-c.Left-c.Width;}
  ResumeLayout();
 }
 void Remember(List<AppItem> all,Panel box){foreach(var c in box.Controls.OfType<CheckBox>())keep[(string)c.Tag]=c.Checked;try{File.WriteAllLines(PickFile,keep.Select(x=>(x.Value?"+":"-")+x.Key));}catch{}}
 void Begin(List<AppItem> sel){long b=Core.FreeMB();if(!Core.NewDesktop()){note=Core.T("ما قدرتش أفتح سطح مكتب جديد","Could not open a new desktop");Core.Log("desktop failed");return;}
  int bad=0;foreach(var a in sel){bad+=Core.Freeze(a);Core.Log("stopped "+a.Name+" "+a.Pids.Count);}Thread.Sleep(1500);long f=Core.FreeMB()-b;note=(f>50?Core.T("اتوفر ","Freed ")+Size1(f):"")+(bad>0?Core.T(" (فيه جزء ما وقفش)"," (some parts did not stop)"):"");Core.Log("begin free+"+f+" bad "+bad);}
 void End(){int bad=Core.Thaw(null);Core.EndDesktop();note=bad>0?Core.T("فيه برنامج ما رجعش، دوس تاني","A program did not come back, press again"):"";Core.Log("end bad "+bad);}
 void Run(Action f,Action after=null){if(busy)return;busy=true;Hide();Task.Factory.StartNew(()=>{try{f();}catch(Exception e){note=Core.T("حصلت مشكلة","Something went wrong");Core.Log(e.ToString());}}).ContinueWith(t=>{BeginInvoke((Action)(()=>{busy=false;if(after!=null)after();else if(Core.InMeeting==false&&note!="")Pop();}));});}
}
static class Program{
 [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr c);
 [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int p);
 [STAThread]static int Main(string[] a){SetProcessDpiAwarenessContext((IntPtr)(-2));Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(a.Length>2&&a[0]=="--shot")Core.Ar=a[2]=="ar";
  if(a.Length>1&&a[0]=="--shot"){var p=new Panel1();var h=p.Handle;p.Build();p.Location=new Point(-5000,0);p.Show();Application.DoEvents();using(var b=new Bitmap(p.Width,p.Height)){p.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(a[1]);}return 0;}
  if(a.Length>1&&a[0]=="--freeze"){var x=Core.List().FirstOrDefault(i=>i.Path.EndsWith(a[1],StringComparison.OrdinalIgnoreCase));return x==null?2:Core.Freeze(x);}
  if(a.Length>0&&a[0]=="--thaw")return Core.Thaw(null);
  if(a.Length>0&&a[0]=="--desk")return Core.NewDesktop()?0:3;
  if(a.Length>0&&a[0]=="--enddesk"){Core.EndDesktop();return 0;}
  if(a.Length>0&&a[0]=="--list"){File.WriteAllLines(Path.Combine(Core.Dir,"list.txt"),Core.List().Select(i=>i.Name+" | "+i.MB+" | "+i.Pids.Count+" | work="+Core.IsWork(i)+" | "+i.Path));return 0;}
  bool first;using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,"MeetingModeAlyShow"))using(var m=new Mutex(true,"MeetingModeAly",out first)){if(!first){AllowSetForegroundWindow(-1);ev.Set();return 0;}
   var p=new Panel1();p.StartHidden();var t=new System.Windows.Forms.Timer{Interval=200};t.Tick+=(x,y)=>{if(ev.WaitOne(0)){if(!p.Visible)p.Pop();}else p.HideIfLeft();};t.Start();p.Pop();Application.Run();GC.KeepAlive(p);}return 0;}
}
