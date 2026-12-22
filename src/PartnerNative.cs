using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using Drawing = System.Drawing;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

internal static class PartnerNative
{
    internal sealed class WindowTarget
    {
        public string Id {get; internal set;}
        public string Title {get; internal set;}
        public string App {get; internal set;}
        public bool CanClick {get; internal set;}
        internal IntPtr Hwnd;
        internal uint Pid;
        internal long Start;
        internal string Role;
        internal string NavigationPath;
        internal CalculatorHostChild CalculatorChild;
    }

    internal sealed class ScreenControl
    {
        public string Id {get; internal set;}
        public string Name {get; internal set;}
        public string Kind {get; internal set;}
        public bool CanClick {get; internal set;}
        internal int[] Runtime;
    }

    internal sealed class Snapshot
    {
        private readonly WindowTarget target;
        private readonly DateTime expires = DateTime.UtcNow.AddSeconds(90);
        private readonly ScreenControl[] controls;
        private int clicking;
        internal Snapshot(WindowTarget target, ScreenControl[] controls) { this.target=target;this.controls=controls; }
        public string WindowId {get{return target.Id;}}
        public string Title {get{return target.Title;}}
        public string App {get{return target.App;}}
        public bool CanClick {get{return target.CanClick;}}
        internal bool IsNavigationOnly {get{return target.Role=="navigation";}}
        public ScreenControl[] Controls {get{return (ScreenControl[])controls.Clone();}}
        public string Diagnostic {get{return controls.Length==0
            ?"No visible, named controls were exposed by this app. Open a visible dialog or menu, or try a standard Windows app such as Calculator."
            :controls.Length.ToString(CultureInfo.InvariantCulture)+" visible control labels. Field values and password controls are not read.";}}

        public ScreenControl Control(string id)
        {
            if (DateTime.UtcNow > expires) throw Fail("This scan expired. Scan the selected window again.");
            var result=controls.FirstOrDefault(c=>String.Equals(c.Id,id,StringComparison.Ordinal));
            if(result==null) throw Fail("Choose a control from the current scan.");
            return result;
        }

        public void ShowGuide(string id)
        {
            var c=Control(id);
            var active=Resolve(target,c);
            var fore=GetForegroundWindow();
            if(fore!=target.Hwnd && PidFor(fore)!=(uint)Process.GetCurrentProcess().Id)
                throw Fail("Bring the chosen window to the front, then try Guide again.");
            if(fore!=target.Hwnd&&!SetForegroundWindow(target.Hwnd))
                throw Fail("Windows did not let Partner focus that app. Bring it to the front and retry.");
            RequireForeground(target);
            var rect=RectFor(active,target);
            var midpoint=new NativePoint{X=(int)Math.Round(rect.Left+rect.Width/2),Y=(int)Math.Round(rect.Top+rect.Height/2)};
            if(GetAncestor(WindowFromPoint(midpoint),2)!=target.Hwnd)
                throw Fail("Another window is covering this control. Bring the chosen window to the front.");
            ShowOutline(rect,target.Hwnd);
        }

        public async Task<bool> ClickAsync(string id,CancellationToken cancel,Func<bool> authorizationStillCurrent=null)
        {
            if(Interlocked.CompareExchange(ref clicking,1,0)!=0) throw Fail("A click is already awaiting execution.");
            try
            {
                cancel.ThrowIfCancellationRequested();
                if(authorizationStillCurrent!=null&&!authorizationStillCurrent())return false;
                var wanted=Control(id);
                if(!wanted.CanClick) throw Fail("This control is read-only in Partner.");
                HideGuide();
                if(!IdentityMatches(target) || IsIconic(target.Hwnd))
                    throw Fail("The selected window is not available. Restore it and scan again.");
                var before=GetForegroundWindow();
                if(before!=target.Hwnd && PidFor(before)!=(uint)Process.GetCurrentProcess().Id)
                    throw Fail("Focus moved to another app. No click was sent.");
                var hand=Pointer();
                var inputStamp=LastInput();
                for(int i=0;i<5;i++){
                    await Task.Delay(100,cancel);
                    EnsureQuiet(hand,inputStamp);
                    var front=GetForegroundWindow();
                    if(front!=before && front!=target.Hwnd)throw Fail("You switched windows. No click was sent.");
                }
                cancel.ThrowIfCancellationRequested();
                if(authorizationStillCurrent!=null&&!authorizationStillCurrent())return false;
                if(!IdentityMatches(target)) throw Fail("The selected window changed. Scan again.");
                if(GetForegroundWindow()!=target.Hwnd)
                {
                    if(!SetForegroundWindow(target.Hwnd))throw Fail("Windows did not let Partner focus that app. Bring it to the front and retry.");
                    await Task.Delay(90,cancel);
                }
                EnsureQuiet(hand,inputStamp);
                RequireForeground(target);
                var active=Resolve(target,wanted);
                var rect=RectFor(active,target);
                Point px;
                if(!active.TryGetClickablePoint(out px) || !Finite(px.X) || !Finite(px.Y) || !rect.Contains(px))
                    throw Fail("Windows could not verify a clickable point inside this control.");
                var pixel=new NativePoint{X=(int)Math.Round(px.X),Y=(int)Math.Round(px.Y)};
                var hit=WindowFromPoint(pixel);
                if(hit==IntPtr.Zero || GetAncestor(hit,2)!=target.Hwnd)
                    throw Fail("Another window is covering the action. No click was sent.");
                var atPoint=AutomationElement.FromPoint(px);
                if(atPoint==null || !HostedProviderMatches(target,atPoint) || !IsControlOrChild(atPoint,wanted.Runtime))throw Fail("The pointer would land on a different control. No click was sent.");
                RequireForeground(target);
                EnsureQuiet(hand,inputStamp);
                cancel.ThrowIfCancellationRequested();
                if(authorizationStillCurrent!=null&&!authorizationStillCurrent())return false;
                SendOneClick(pixel);
                return true;
            }
            finally{Interlocked.Exchange(ref clicking,0);}
        }
    }

    // Snapshot the foreground HWND once, and do not silently substitute another app.
    public static WindowTarget ForegroundTarget(bool allowNavigation=false){return TargetAtForeground(GetForegroundWindow,allowNavigation);}
    internal static WindowTarget TargetAtForeground(Func<IntPtr> current,bool allowNavigation=false)
    {
        IntPtr seen=current();
        if(seen==IntPtr.Zero)return null;
        var root=GetAncestor(seen,2);
        if(root==IntPtr.Zero)return null;
        var target=TryTarget(root,allowNavigation);
        return target!=null&&IdentityMatches(target)&&current()==seen?target:null;
    }

    private static WindowTarget TryTarget(IntPtr h,bool allowNavigation=false)
    {
        try{
            var owner=GetWindow(h,4);
            if(!IsWindow(h)||!IsWindowVisible(h)||IsIconic(h)||(owner!=IntPtr.Zero&&IsWindowVisible(owner))||DesktopCloaked(h))return null;
            var pid=PidFor(h);
            if(pid==0||pid==(uint)Process.GetCurrentProcess().Id)return null;
            var title=WindowTitle(h);
            if(String.IsNullOrWhiteSpace(title))return null;
            using(var p=Process.GetProcessById((int)pid)){
                var app=p.ProcessName;
                if(IsSensitiveSurface(app,title))return null;
                string path=null;
                try{path=p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                var role=GuessRole(app,path,title);
                CalculatorHostChild calcChild=null;
                if(role==null&&IsTrustedFrameHost(h,app,path)){
                    try{calcChild=VerifyHostedCalculator(h,pid);}catch(Exception){calcChild=null;}
                    if(calcChild!=null)role="calculator";
                }
                string navPath=null;
                if(role==null&&allowNavigation&&!String.Equals(app,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&&IsTrustedNavigationPath(path)){role="navigation";navPath=path;}
                var start=p.StartTime.ToUniversalTime().Ticks;
                return new WindowTarget{
                    Hwnd=h,Pid=pid,Start=start,App=app,Title=title,Role=role,CanClick=role!=null,CalculatorChild=calcChild,NavigationPath=navPath,
                    Id=h.ToInt64().ToString("x",CultureInfo.InvariantCulture)+":"+pid.ToString(CultureInfo.InvariantCulture)+":"+start.ToString(CultureInfo.InvariantCulture)
                };
            }
        }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(System.ComponentModel.Win32Exception){return null;}
    }

    public static WindowTarget[] ListWindows()
    {
        var list=new List<WindowTarget>();
        EnumWindows((h,arg)=>{
            if(list.Count>=40)return false;
            var t=TryTarget(h);
            if(t!=null)list.Add(t);
            return true;
        },IntPtr.Zero);
        return list.ToArray();
    }

    public static Snapshot Scan(string windowId,bool allowNavigation=false)
    {
        long handle;
        int split=String.IsNullOrEmpty(windowId)?-1:windowId.IndexOf(':');
        if(split<1 || !Int64.TryParse(windowId.Substring(0,split),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out handle)||handle==0)
            throw Fail("Choose a supported window, then try Scan again.");
        var target=TryTarget(new IntPtr(handle),allowNavigation);
        if(target==null || !String.Equals(target.Id,windowId,StringComparison.Ordinal) || !IdentityMatches(target))
            throw Fail("This window closed, changed, or is no longer available. Refresh the list and choose it again.");
        var root=Root(target);
        var walk=TreeWalker.ControlViewWalker;
        var pending=new Queue<Tuple<AutomationElement,int,bool>>();
        EnqueueChildren(walk,root,1,false,pending);
        var found=new List<ScreenControl>();
        var sw=Stopwatch.StartNew();
        int inspected=0;
        while(pending.Count>0 && inspected++<240 && found.Count<70 && sw.ElapsedMilliseconds<1800)
        {
            var item=pending.Dequeue();
            try{
                var e=item.Item1;
                if(e.Current.IsPassword)continue;
                string kind=e.Current.ControlType.ProgrammaticName.Replace("ControlType.","");
                var document=item.Item3||kind=="Document";
                if(item.Item2<8)EnqueueChildren(walk,e,item.Item2+1,document,pending);
                if(e.Current.IsOffscreen||!ReadableKind(kind)||(document && kind=="Text"))continue;
                string name=ControlLabel(e,kind);
                if(String.IsNullOrWhiteSpace(name)||SensitiveLabel(name))continue;
                var rect=e.Current.BoundingRectangle;
                if(rect.IsEmpty||rect.Width<1||rect.Height<1)continue;
                var runtime=e.GetRuntimeId();
                if(runtime==null||runtime.Length==0)continue;
                found.Add(new ScreenControl{
                    Id=Guid.NewGuid().ToString("N"),Name=name,Kind=kind,Runtime=runtime,
                    CanClick=IsSafeClick(target.Role,kind,name)&&e.Current.IsEnabled&&HostedProviderMatches(target,e)&&IsNavigationControl(target,e,document)
                });
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
        }
        if(!IdentityMatches(target))throw Fail("The selected window closed while it was being read.");
        return new Snapshot(target,found.ToArray());
    }

    private static void EnqueueChildren(TreeWalker walk,AutomationElement parent,int depth,bool document,Queue<Tuple<AutomationElement,int,bool>> pending)
    {
        try{
            int count=0;
            var cur=walk.GetFirstChild(parent);
            while(cur!=null && count++<60 && pending.Count<220){
                pending.Enqueue(Tuple.Create(cur,depth,document));
                cur=walk.GetNextSibling(cur);
            }
        }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
    }
    private static bool IsControlOrChild(AutomationElement e,int[] runtime)
    {
        var walker=TreeWalker.RawViewWalker;
        for(int i=0;e!=null && i<12;i++)
        {
            if(e.Current.IsPassword)return false;
            if(runtime.SequenceEqual(e.GetRuntimeId()))return true;
            e=walker.GetParent(e);
        }
        return false;
    }
    private static AutomationElement Resolve(WindowTarget t, ScreenControl old)
    {
        var root=Root(t);
        var walker=TreeWalker.ControlViewWalker;
        var work=new Queue<Tuple<AutomationElement,int,bool>>();
        EnqueueChildren(walker,root,1,false,work);
        var sw=Stopwatch.StartNew();
        int count=0;
        while(work.Count>0 && count++<240 && sw.ElapsedMilliseconds<1800)
        {
            var row=work.Dequeue();
            try{
                var e=row.Item1;
                if(e.Current.IsPassword)continue;
                if(old.Runtime.SequenceEqual(e.GetRuntimeId())){
                    var kind=e.Current.ControlType.ProgrammaticName.Replace("ControlType.","");
                    var label=ControlLabel(e,kind);
                    if(kind!=old.Kind||label!=old.Name||e.Current.IsOffscreen||(old.CanClick&&(!e.Current.IsEnabled||!IsSafeClick(t.Role,kind,label)||!HostedProviderMatches(t,e)||!IsNavigationControl(t,e,row.Item3))))
                        throw Fail("The control changed. Scan again before using it.");
                    return e;
                }
                if(row.Item2<8)EnqueueChildren(walker,e,row.Item2+1,row.Item3||e.Current.ControlType==ControlType.Document,work);
            }catch(ElementNotAvailableException){}catch(COMException){}
        }
        throw Fail("The control moved or disappeared. Scan the selected window again.");
    }

    private static AutomationElement Root(WindowTarget t)
    {
        if(!IdentityMatches(t))throw Fail("The selected window changed. Scan again.");
        var node=AutomationElement.FromHandle(t.Hwnd);
        if(node==null || node.Current.NativeWindowHandle!=t.Hwnd.ToInt64() || node.Current.ProcessId!=(int)t.Pid)
            throw Fail("Could not verify the accessibility tree for this window.");
        return node;
    }
    private static Rect RectFor(AutomationElement e,WindowTarget target)
    {
        var r=e.Current.BoundingRectangle;
        NativeRect f;
        if(!GetWindowRect(target.Hwnd,out f) || !Finite(r.Left)||!Finite(r.Top)||!Finite(r.Width)||!Finite(r.Height)||r.IsEmpty||r.Width<2||r.Height<2)
            throw Fail("This control is not visible.");
        Rect limit;
        if(f.Right<=f.Left||f.Bottom<=f.Top)throw Fail("This window has no visible bounds.");
        limit=new Rect(f.Left,f.Top,f.Right-f.Left,f.Bottom-f.Top);
        if(!limit.Contains(r))throw Fail("The control is not fully within the selected window.");
        var virtualArea=SystemInformation.VirtualScreen;
        if(r.Left<virtualArea.Left || r.Top<virtualArea.Top || r.Right>virtualArea.Right || r.Bottom>virtualArea.Bottom)
            throw Fail("Move the selected window fully onto the screen first.");
        return r;
    }

    private static uint PidFor(IntPtr h){uint p;GetWindowThreadProcessId(h,out p);return p;}
    private static bool IdentityMatches(WindowTarget t)
    {
        if(!IsWindow(t.Hwnd)||!IsWindowVisible(t.Hwnd)||IsIconic(t.Hwnd)||PidFor(t.Hwnd)!=t.Pid||DesktopCloaked(t.Hwnd))return false;
        try{
            using(var p=Process.GetProcessById((int)t.Pid)){
                if(p.StartTime.ToUniversalTime().Ticks!=t.Start)return false;
                string title=WindowTitle(t.Hwnd);
                if(IsSensitiveSurface(p.ProcessName,title))return false;
                if(t.CalculatorChild!=null){
                    if(!IsTrustedFrameHost(t.Hwnd,p.ProcessName,p.MainModule.FileName))return false;
                    var child=VerifyHostedCalculator(t.Hwnd,t.Pid);
                    return child!=null&&child.Hwnd==t.CalculatorChild.Hwnd&&child.Pid==t.CalculatorChild.Pid&&child.Start==t.CalculatorChild.Start;
                }
                if(t.Role=="navigation"){var path=p.MainModule.FileName;return IsTrustedNavigationPath(path)&&String.Equals(path,t.NavigationPath,StringComparison.OrdinalIgnoreCase);}
                if(t.CanClick)return GuessRole(p.ProcessName,p.MainModule.FileName,title)==t.Role;
                return true;
            }
        }catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}catch(System.ComponentModel.Win32Exception){return false;}
    }
    private static void RequireForeground(WindowTarget target)
    {
        if(GetForegroundWindow()!=target.Hwnd || !IdentityMatches(target))throw Fail("The approved window is no longer in front. No click was sent.");
    }
    private static string Clean(string s,int max)
    {
        if(String.IsNullOrEmpty(s))return "";
        var tidy=new string(s.Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(max).ToArray()).Trim();
        return tidy;
    }
    private static string WindowTitle(IntPtr h)
    {
        var s=new System.Text.StringBuilder(161);
        GetWindowText(h,s,s.Capacity);
        return Clean(s.ToString(),160);
    }
    private static bool DesktopCloaked(IntPtr h){int cloaked;try{return DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0;}catch{return false;}}
    private static bool ReadableKind(string k)
    {
        switch(k){
            case "Button":case "CheckBox":case "RadioButton":case "TabItem":case "MenuItem":
            case "ComboBox":case "Edit":case "Text":case "Hyperlink":case "ListItem":case "TreeItem":case "Slider":
            case "ToolBar":case "Group":return true;
            default:return false;
        }
    }
    private static string ControlLabel(AutomationElement e,string kind)
    {
        if(kind!="Edit")return Clean(e.Current.Name,100);
        // UIA providers sometimes use editor contents as Name; only take a separate accessibility label.
        var label=e.Current.LabeledBy;
        if(label==null || label.Current.IsPassword || label.Current.ControlType!=ControlType.Text)return "Text field (unlabeled)";
        var name=Clean(label.Current.Name,60);
        return String.IsNullOrWhiteSpace(name)?"Text field (unlabeled)":name;
    }
    private static bool SensitiveLabel(string name)
    {
        return new[]{"password","passcode","credential","security code","verification code","one-time code","contraseña","credencial","código de seguridad","código de verificación"}.Any(s=>name.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0);
    }
    private static bool IsSensitiveSurface(string app,string title)
    {
        if(SensitiveLabel(title))return true;
        return new[]{"consent","credentialuibroker","logonui","lockapp","keepass","1password","bitwarden","lastpass"}.Any(x=>app.Equals(x,StringComparison.OrdinalIgnoreCase));
    }
    internal sealed class CalculatorHostChild{
        internal IntPtr Hwnd;
        internal uint Pid;
        internal long Start;
    }
    private static bool IsTrustedFrameHost(IntPtr hwnd,string app,string path){
        if(!String.Equals(app,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)||
           !String.Equals(path,Path.Combine(Environment.SystemDirectory,"ApplicationFrameHost.exe"),StringComparison.OrdinalIgnoreCase))return false;
        return ExactWindowClass(hwnd,"ApplicationFrameWindow");
    }
    private static bool ExactWindowClass(IntPtr hwnd,string expected){
        var name=new System.Text.StringBuilder(128);
        return GetClassName(hwnd,name,name.Capacity)>0&&String.Equals(name.ToString(),expected,StringComparison.Ordinal);
    }
    private static CalculatorHostChild VerifyHostedCalculator(IntPtr root,uint hostPid){
        IntPtr single=IntPtr.Zero;
        bool ambiguous=false;
        EnumChildWindows(root,(child,args)=>{
            if(IsWindowVisible(child)&&ExactWindowClass(child,"Windows.UI.Core.CoreWindow")){
                if(single!=IntPtr.Zero){ambiguous=true;return false;}
                single=child;
            }
            return true;
        },IntPtr.Zero);
        if(ambiguous||single==IntPtr.Zero||GetAncestor(single,2)!=root)return null;
        uint pid=PidFor(single);
        if(pid==0||pid==hostPid)return null;
        using(var p=Process.GetProcessById((int)pid)){
            if(!String.Equals(p.ProcessName,"CalculatorApp",StringComparison.OrdinalIgnoreCase)||
               !IsCalculatorPackagePath(p.MainModule.FileName)||!IsMicrosoftCalculatorPackage(pid))return null;
            long start=p.StartTime.ToUniversalTime().Ticks;
            if(PidFor(single)!=pid||GetAncestor(single,2)!=root||!IsWindowVisible(single))return null;
            return new CalculatorHostChild{Hwnd=single,Pid=pid,Start=start};
        }
    }
    private static bool IsCalculatorPackagePath(string path){
        if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return false;
        string folder=Path.GetDirectoryName(path);
        string parent=folder==null?null:Path.GetDirectoryName(folder);
        string parentExpected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
        if(!String.Equals(parent,parentExpected,StringComparison.OrdinalIgnoreCase)||!String.Equals(Path.GetFileName(path),"CalculatorApp.exe",StringComparison.OrdinalIgnoreCase))return false;
        return System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder),
            @"\AMicrosoft\.WindowsCalculator_\d+\.\d+\.\d+\.\d+_(?:x64|x86|arm64)__8wekyb3d8bbwe\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
    private static bool IsMicrosoftCalculatorPackage(uint pid){
        var process=OpenProcess(0x1000,false,pid);
        if(process==IntPtr.Zero)return false;
        try{
            uint length=0;
            if(GetPackageFamilyName(process,ref length,null)!=122||length==0||length>128)return false;
            var family=new System.Text.StringBuilder((int)length);
            return GetPackageFamilyName(process,ref length,family)==0&&
               String.Equals(family.ToString(),"Microsoft.WindowsCalculator_8wekyb3d8bbwe",StringComparison.Ordinal);
        }finally{CloseHandle(process);}
    }
    private static bool HostedProviderMatches(WindowTarget t,AutomationElement element){
        if(t.CalculatorChild!=null)return element.Current.ProcessId==(int)t.CalculatorChild.Pid;
        return t.Role!="navigation"||element.Current.ProcessId==(int)t.Pid;
    }
    private static bool IsNavigationControl(WindowTarget t,AutomationElement e,bool insideDocument){
        if(t.Role!="navigation")return true;
        if(insideDocument)return false;
        object supported;
        return e.TryGetCurrentPattern(InvokePattern.Pattern,out supported);
    }
    private static bool IsTrustedNavigationPath(string path){
        if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path)||
           !String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)||
           !String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase))return false;
        foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.Windows}){
            string root=Environment.GetFolderPath(folder);
            if(String.IsNullOrEmpty(root)||!Path.IsPathRooted(root))continue;
            if(folder==Environment.SpecialFolder.Windows)root=Environment.SystemDirectory;
            string prefix=root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
            var at=path;
            while(!String.Equals(at,root,StringComparison.OrdinalIgnoreCase)){
                // Do not trust a junction or symlink under a normally protected installation root.
                try{if((File.GetAttributes(at)&FileAttributes.ReparsePoint)!=0)return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
                at=Path.GetDirectoryName(at);
                if(String.IsNullOrEmpty(at))return false;
            }
            return true;
        }
        return false;
    }
    private static string GuessRole(string app,string path,string title)
    {
        if(String.IsNullOrEmpty(path) || !Path.IsPathRooted(path))return null;
        var systemRoot=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var apps=Path.Combine(programFiles,"WindowsApps")+Path.DirectorySeparatorChar;
        if(app.Equals("Notepad",StringComparison.OrdinalIgnoreCase) && (
             path.Equals(Path.Combine(systemRoot,"notepad.exe"),StringComparison.OrdinalIgnoreCase) ||
             path.Equals(Path.Combine(systemRoot,"System32","notepad.exe"),StringComparison.OrdinalIgnoreCase) ||
             path.StartsWith(apps+"Microsoft.WindowsNotepad_",StringComparison.OrdinalIgnoreCase)))return "notepad";
        if(app.Equals("CalculatorApp",StringComparison.OrdinalIgnoreCase) &&
             path.StartsWith(apps+"Microsoft.WindowsCalculator_",StringComparison.OrdinalIgnoreCase))return "calculator";
#if PARTNER_NATIVE_QA
        if(app.Equals("Ultimate AI Partner Fixture",StringComparison.OrdinalIgnoreCase)&&
             title.Equals("Ultimate AI Partner Test Fixture",StringComparison.Ordinal)&&
             path.Equals(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Ultimate AI","partner-build","Ultimate AI Partner Fixture.exe"),StringComparison.OrdinalIgnoreCase))return "fixture";
#endif
        return null;
    }
    private static bool IsSafeClick(string role,string kind,string name)
    {
        if(role==null||kind!="Button"||SensitiveLabel(name))return false;
        if(role=="navigation")return InSet(name,"Back","Forward","Go back","Go forward","Find","Find in document","Find on page",
            "Atrás","Adelante","Volver","Buscar en el documento","Buscar en la página");
        if(role=="fixture")return name=="Fixture safe button";
        if(role=="notepad")return InSet(name,"Find","Buscar","Find in document","Buscar en el documento","Settings","Configuración");
        if(role=="calculator")return InSet(name,
            "0","1","2","3","4","5","6","7","8","9","Zero","One","Two","Three","Four","Five","Six","Seven","Eight","Nine",
            "Cero","Uno","Dos","Tres","Cuatro","Cinco","Seis","Siete","Ocho","Nueve","Plus","Minus","Multiply by","Divide by","Equals","Decimal point",
            "Sumar","Restar","Multiplicar por","Dividir por","Igual","Punto decimal","Separador decimal");
        return false;
    }
    private static bool InSet(string value,params string[] set){return set.Contains(value,StringComparer.OrdinalIgnoreCase);}
    private static bool Finite(double x){return !Double.IsNaN(x)&&!Double.IsInfinity(x);}
    private static InvalidOperationException Fail(string message){return new InvalidOperationException(message);}

    private static NativePoint Pointer(){NativePoint p;if(!GetCursorPos(out p))throw Fail("Could not verify the mouse position.");return p;}
    private static uint LastInput(){
        var x=new LastInputInfo{Size=(uint)Marshal.SizeOf(typeof(LastInputInfo))};
        if(!GetLastInputInfo(ref x))throw Fail("Could not verify user input.");
        return x.Time;
    }
    private static void EnsureQuiet(NativePoint start,uint stamp)
    {
        var cur=Pointer();
        if(cur.X!=start.X||cur.Y!=start.Y||LastInput()!=stamp)throw Fail("Mouse or keyboard input detected. Partner stopped before clicking.");
    }
    private static void SendOneClick(NativePoint p)
    {
        var bounds=SystemInformation.VirtualScreen;
        if(!bounds.Contains(p.X,p.Y)||bounds.Width<2||bounds.Height<2)throw Fail("The click point is outside the desktop.");
        var x=(int)Math.Round((p.X-bounds.X)*65535.0/(bounds.Width-1));
        var y=(int)Math.Round((p.Y-bounds.Y)*65535.0/(bounds.Height-1));
        var actions=new[]{MouseEvent(x,y,0xC001),MouseEvent(0,0,2),MouseEvent(0,0,4)};
        var size=Marshal.SizeOf(typeof(InputEvent));
        uint done=SendInput(3,actions,size);
        if(done==2)SendInput(1,new[]{MouseEvent(0,0,4)},size);
        if(done!=3)throw Fail("Windows blocked or interrupted the click; check the target app before retrying.");
    }
    private static InputEvent MouseEvent(int x,int y,uint flags){return new InputEvent{Kind=0,Mouse=new MouseInput{X=x,Y=y,Flags=flags}};}

    private static readonly List<Form> outlines=new List<Form>();
    private static System.Windows.Forms.Timer guideTimer;
    public static void HideGuide()
    {
        if(guideTimer!=null){guideTimer.Stop();guideTimer.Dispose();guideTimer=null;}
        foreach(var f in outlines.ToArray()){f.Close();f.Dispose();}
        outlines.Clear();
    }
    private static void ShowOutline(Rect rect,IntPtr target)
    {
        HideGuide();
        int l=(int)rect.Left,t=(int)rect.Top,w=(int)rect.Width,h=(int)rect.Height;
        int offset=4;
        foreach(var bounds in new[]{new Drawing.Rectangle(l,t,w,offset),new Drawing.Rectangle(l,t+h-offset,w,offset),new Drawing.Rectangle(l,t,offset,h),new Drawing.Rectangle(l+w-offset,t,offset,h)})
        {
            var f=new GuideEdge(bounds);outlines.Add(f);f.Show();
        }
        var expires=DateTime.UtcNow.AddMilliseconds(3400);
        guideTimer=new System.Windows.Forms.Timer{Interval=150};
        guideTimer.Tick+=(o,args)=>{if(DateTime.UtcNow>=expires || GetForegroundWindow()!=target)HideGuide();};
        guideTimer.Start();
    }
    private sealed class GuideEdge:Form
    {
        public GuideEdge(Drawing.Rectangle bounds){
            StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;
            BackColor=Drawing.Color.FromArgb(119,240,235);Bounds=bounds;
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo{public uint Size,Time;}
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput{public int X,Y;public uint MouseData,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)] private struct InputEvent{public uint Kind;public MouseInput Mouse;}
    private delegate bool EnumCallback(IntPtr hwnd,IntPtr lparam);
    [DllImport("user32.dll")]private static extern bool EnumChildWindows(IntPtr parent,EnumCallback callback,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int max);
    [DllImport("kernel32.dll")]private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]private static extern int GetPackageFamilyName(IntPtr process,ref uint length,System.Text.StringBuilder name);
    [DllImport("kernel32.dll")]private static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")]private static extern bool EnumWindows(EnumCallback cb,IntPtr data);
    [DllImport("user32.dll")]private static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll")]private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")]private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowText(IntPtr hwnd,System.Text.StringBuilder text,int count);
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]private static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
    [DllImport("user32.dll")]private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")]private static extern bool GetLastInputInfo(ref LastInputInfo last);
    [DllImport("user32.dll")]private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")]private static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll",SetLastError=true)]private static extern uint SendInput(uint count,InputEvent[] events,int size);
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
}
