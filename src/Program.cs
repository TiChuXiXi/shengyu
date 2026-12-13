using System.Drawing;
using System.Text;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Shengyu;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        using var single = new Mutex(true,@"Local\Shengyu_575BDCF2",out bool first);
        using var signal = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Shengyu_Show_575BDCF2");
        if (!first) { signal.Set(); return; }
        var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        try
        {
            using var host = new Host();
            var listen = ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>app.Dispatcher.BeginInvoke(host.ShowSettings),null,-1,false);
            app.DispatcherUnhandledException += (_,e) =>
            {
                Preferences.Log(e.Exception);
                host.Cancel();
                host.Toast("操作未完成，请从托盘重新打开设置。");
                e.Handled = true;
            };
            app.Startup += (_,_)=>host.Initialize();
            app.SessionEnding += (_,_)=>host.Cancel();
            app.Run();
            listen.Unregister(null);
        }
        catch(Exception e)
        {
            Preferences.Log(e);
            MessageBox.Show("启动失败。请确认文件完整，并关闭其他正在录制快捷键的程序。\n"+e.Message,"声屿",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
}

internal sealed class Host : IDisposable
{
    readonly Shortcuts shortcuts = new();
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    readonly Forms.NotifyIcon tray;
    readonly Forms.ToolStripMenuItem pause = new(), title = new(), retry = new();
    readonly Forms.ContextMenuStrip menu;
    readonly DispatcherTimer watch = new() {Interval=TimeSpan.FromMilliseconds(55)};
    readonly Stopwatch elapsed = new();
    Speech? speech;
    Capture? current;
    Desktop.Target target;
    Pulse? bubble;
    SettingsWindow? settings;
    readonly StringBuilder output=new();
    bool preview,ending,disabled,failed,disposed;
    public Preferences Pref {get;private set;}=Preferences.Read();
    public bool RecordingKey {get;private set;}
    public bool Ready => !disabled && speech != null;
    public bool Busy => current!=null;
    public string State => disabled ? "快捷键已暂停，可在托盘菜单恢复" : failed ? "加载失败，请在托盘菜单重试" :
        speech==null ? "正在准备本地模型…" : "本地识别已就绪    ·    中英混说    ·    离线运行";
    public Host()
    {
        Forms.Application.EnableVisualStyles();
        menu = new Forms.ContextMenuStrip {ShowImageMargin=false,Font=new Font("Microsoft YaHei UI",10),Padding=new Forms.Padding(4)};
        title.Enabled=false;
        pause.Click+=(_,_)=>Pause();
        retry.Text="重新加载模型"; retry.Click+=(_,_)=>Initialize();
        menu.Items.Add(title);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("打开设置",null,(_,_)=>ShowSettings());
        menu.Items.Add(pause); menu.Items.Add(retry);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出声屿",null,(_,_)=>Quit());
        foreach(Forms.ToolStripItem item in menu.Items)
            if(item is Forms.ToolStripMenuItem) item.Padding=new Forms.Padding(9,6,14,6);
        tray = new Forms.NotifyIcon {Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!),ContextMenuStrip=menu,Text="声屿 · 正在准备",Visible=true};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowSettings();};
        tray.BalloonTipClicked+=(_,_)=>ShowSettings();
        shortcuts.Start+=()=>Begin(false);
        shortcuts.Stop+=()=>Release();
        shortcuts.Interrupt+=()=>Cancel();
        shortcuts.Recorded+=OnRecorded;
        watch.Tick+=(_,_)=>Check();
        SystemEvents.SessionSwitch+=SessionSwitch;
        SystemEvents.PowerModeChanged+=Power;
        Refresh();
    }
    void SessionSwitch(object sender, SessionSwitchEventArgs e) => ui.BeginInvoke(()=>
    {
        if (disposed) return;
        Cancel(); CancelRecord(); Refresh();
    });
    void Power(object sender,PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume) ui.BeginInvoke(()=>
        {
            if(disposed) return;
            Cancel(); CancelRecord(); Refresh();
        });
    }
    public async void Initialize()
    {
        failed=false; Refresh();
        try
        {
            var loaded=await Task.Run(()=>new Speech());
            if(disposed) {loaded.Dispose();return;}
            speech=loaded;
        }
        catch (Exception e)
        {
            Preferences.Log(e); failed=true;
            Toast("模型文件无法加载。请检查声屿目录中的 model 文件夹，再从托盘重试。");
        }
        Refresh();
    }
    public void Toast(string text)
    {
        if (!disposed) tray.ShowBalloonTip(3500,"声屿",text,Forms.ToolTipIcon.Info);
    }
    public void ShowSettings()
    {
        if(disposed) return;
        if(settings==null)
        {
            settings=new SettingsWindow(this);
            settings.Closed+=(_,_)=>{settings=null;CancelRecord();if(preview)Cancel();};
            settings.Show();
        }
        settings.Activate();
        Desktop.SetForegroundWindow(new WindowInteropHelper(settings).Handle);
    }
    void Refresh()
    {
        if (disposed) return;
        if(!RecordingKey && !Busy) shortcuts.Set(Pref.Hotkey,Ready);
        string key = Desktop.Describe(Pref.Hotkey);
        if(key.Length>30) key=key[..29]+"…";
        tray.Text = "声屿  ·  "+(Ready ? $"按住 {key} 说话" : State);
        title.Text = Ready ? "声屿    "+key : "声屿    "+State;
        pause.Text=disabled?"恢复语音输入":"暂停语音输入";
        retry.Visible=failed;
        settings?.UpdateState();
    }
    void Pause()
    {
        Cancel(); CancelRecord(); disabled=!disabled; Refresh();
    }
    public bool Save(Preferences p)
    {
        try { p.Save(); Pref=p; Refresh(); return true; }
        catch (Exception e) { Preferences.Log(e); Toast("设置保存失败，请检查本地账户的写入权限。"); return false; }
    }
    public bool StartRecord()
    {
        if (Busy || RecordingKey) return false;
        RecordingKey=true;
        shortcuts.Record(); return true;
    }
    public void CancelRecord()
    {
        if (!RecordingKey) return;
        RecordingKey=false; Refresh(); settings?.SetKey([],true);
    }
    void OnRecorded(int[] keys,bool done)
    {
        if(!RecordingKey) return;
        if(done)
        {
            RecordingKey=false;
            if(keys.Length==0 || !Save(Pref with {Hotkey=keys})) Refresh();
        }
        settings?.SetKey(keys,done);
    }

    public async void Begin(bool fromButton)
    {
        if (Busy || RecordingKey || !Ready || disposed) return;
        preview = fromButton || settings?.IsActive==true;
        if (preview)
        {
            if(settings==null || !settings.CanTest) return;
            settings.StartPreview();
        }
        else
        {
            target=Desktop.Target.Current();
            if (target.Window==0) {Toast("请先在要输入的位置点一下。");return;}
            Desktop.GetWindowThreadProcessId(target.Window,out var pid);
            if(pid==Environment.ProcessId) return;
        }
        ending=false;
        var p=Pref;
        var session=current=new Capture();
        shortcuts.Guard=!preview;
        output.Clear(); elapsed.Restart();
        bool testOnly=preview;
        var task=Task.Run(()=>session.Run(speech!,p,part=>ui.BeginInvoke(()=>Append(session,p,part)),testOnly));
        if(p.Indicator && !preview) (bubble??=new()).Begin(()=>session.Level);
        watch.Start();
        string? error=null;
        try
        {
            await task;
            if (!session.Cancelled && !preview && p.Paste && output.Length>0 && target.Valid)
            {
                try { if (!Desktop.Paste(output.ToString(),target)) error="粘贴失败，文字已复制"; }
                catch (ExternalException) {error="剪贴板被占用，请重试";}
            }
        }
        catch(OperationCanceledException) when(session.Cancelled) { }
        catch(Exception e)
        {
            Preferences.Log(e);
            error="请检查麦克风连接和权限";
            Toast("请检查 Windows 麦克风权限，并在「输入设置」中选择可用的麦克风。");
        }
        finally
        {
            watch.Stop(); shortcuts.Guard=false;
            if (!disposed && !session.Cancelled)
            {
                bool empty=output.Length==0;
                string result=error??(empty?"未听清":"已完成");
                if(preview) settings?.FinishPreview(error??(empty?"未听清，请靠近麦克风再试":"试音完成"),session.TestOriginal);
                else if(p.Indicator) bubble?.End(result,error!=null?2100:empty?940:430);
                else if(error!=null) Toast(error);
            }
            output.Clear(); current=null; preview=false;
            if(!disposed && !Ready) Refresh();
        }
    }
    void Append(Capture session,Preferences p,string part)
    {
        if(disposed || current!=session || session.Cancelled) return;
        if (preview) settings?.Preview(part);
        else
        {
            if(!target.Valid) { Cancel(); return; }
            if(!p.Paste && !Desktop.Type(part))
            {
                Cancel("输入被阻止");
                Toast("当前窗口拒绝输入。请检查应用权限或尝试兼容粘贴。"); return;
            }
        }
        output.Append(part);
    }
    void Check()
    {
        if (current==null || current.Cancelled) return;
        if (preview) settings?.ShowLevel(current.Level);
        else if(!target.Valid) {Cancel();return;}
        if (elapsed.Elapsed.TotalMinutes>=10 && !ending) { Release(); Toast("单次听写已达 10 分钟，松开后可以继续。"); }
    }
    public void Release()
    {
        if (current==null || ending) return;
        ending=true; current.Stop();
        if(!preview) bubble?.Flush();
    }
    public void Cancel(string? reason=null)
    {
        if(current==null || current.Cancelled) return;
        current.Cancel();
        if(preview) settings?.FinishPreview("试音结束");
        else bubble?.End(reason??"已停止",reason==null?520:1250);
    }
    void Quit()
    {
        Cancel();
        Application.Current.Shutdown();
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        SystemEvents.SessionSwitch-=SessionSwitch;
        SystemEvents.PowerModeChanged-=Power;
        Cancel(); watch.Stop();
        shortcuts.Dispose();
        tray.Visible=false; tray.Icon?.Dispose(); tray.Dispose(); menu.Dispose();
        if(!Busy) speech?.Dispose();
    }
}
