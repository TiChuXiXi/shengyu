using System.ComponentModel;
using System.Windows.Interop;

namespace Shengyu;

internal static class Desktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct ThreadInfo
    {
        public int size, flags;
        public nint active, focus, capture, menu, move, caret;
        public int l,t,r,b;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint MouseData;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(24)] public nint KeyTag;
        [FieldOffset(32)] public nint MouseTag;
    }

    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint tid,ref ThreadInfo info);
    [DllImport("user32",SetLastError=true)] static extern uint SendInput(uint n,Input[] input,int size);
    [DllImport("user32")] internal static extern bool SetWindowPos(nint handle,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32")] internal static extern int GetWindowLong(nint h,int index);
    [DllImport("user32")] internal static extern int SetWindowLong(nint h,int index,int value);
    [DllImport("user32")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetKeyNameText(int lparam,System.Text.StringBuilder buffer,int max);
    [DllImport("user32")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint hwnd);

    internal readonly record struct Target(nint Window,nint Field)
    {
        public static Target Current()
        {
            var h = GetForegroundWindow();
            var info = new ThreadInfo {size=Marshal.SizeOf<ThreadInfo>()};
            if (h==0 || !GetGUIThreadInfo(0,ref info) || info.active!=h || (info.flags & 0x1e)!=0) return default;
            return new(h,info.focus);
        }
        public bool Valid => Window != 0 && Current()==this;
    }

    static Input Key(int k,bool up)
    {
        if (k is 1 or 2 or 4 or 5 or 6)
        {
            uint f = k switch {1=>2u,2=>8u,4=>32u,_=>128u};
            return new() {MouseFlags = up ? f*2 : f, MouseData = k==5 ? 1u : k==6 ? 2u : 0u};
        }
        uint extended = k is 0xA3 or 0xA5 or 0x5B or 0x5C or >=0x21 and <=0x2E ? 1u : 0u;
        return new() {Type=1,Key=(ushort)k,Flags=extended | (up ? 2u : 0u)};
    }
    internal const int Signature = 0x53595931;
    static bool Send(Input[] batch)
    {
        for (int i=0;i<batch.Length;i++)
            if (batch[i].Type==1) batch[i].KeyTag=Signature;
            else batch[i].MouseTag=Signature;
        return SendInput((uint)batch.Length,batch,40)==batch.Length;
    }
    internal static void Replay(int k,bool tap) => Send(tap ? [Key(k,false),Key(k,true)] : [Key(k,false)]);
    internal static void ReleaseModifiers(IEnumerable<int> keys)
    {
        var a = keys.Where(Modifier).ToArray();
        if (a.Length == 0) return;
        var batch = new List<Input>();
        if (a.Any(k=>k is 0x5B or 0x5C or 0xA4 or 0xA5))
        {
            batch.Add(Key(0xE8,false));
            batch.Add(Key(0xE8,true));
        }
        batch.AddRange(a.Select(k=>Key(k,true)));
        Send(batch.ToArray());
    }
    internal static bool Type(string text)
    {
        var batch = new Input[2*text.Length];
        int i=0;
        foreach (char c in text)
        {
            batch[i++] = new() {Type=1,Scan=c,Flags=4};
            batch[i++] = new() {Type=1,Scan=c,Flags=6};
        }
        return text.Length==0 || Send(batch);
    }
    internal static bool Paste(string text, Target target)
    {
        Clipboard.SetText(text);
        return target.Valid && Send([Key(17,false),Key(86,false),Key(86,true),Key(17,true)]);
    }
    internal static bool Modifier(int k) => k is >=160 and <=165 or 91 or 92 or 16 or 17 or 18;
    internal static string KeyName(int k)
    {
        var key = k switch
        {
            1=>"鼠标左键",2=>"鼠标右键",4=>"鼠标中键",5=>"侧键 1",6=>"侧键 2",
            160=>"左 Shift",161=>"右 Shift",162=>"左 Ctrl",163=>"右 Ctrl",164=>"左 Alt",165=>"右 Alt",
            91=>"左 Win",92=>"右 Win",32=>"空格",13=>"回车",20=>"Caps Lock",9=>"Tab",27=>"Esc",
            _=>null
        };
        if (key != null) return key;
        uint scan = MapVirtualKey((uint)k,4);
        var name = new System.Text.StringBuilder(64);
        int code = (int)(scan&255)<<16 | (scan>255 ? 1<<24 : 0);
        return GetKeyNameText(code,name,64)>0 ? name.ToString() : ((Forms.Keys)k).ToString();
    }
    internal static string Describe(int[] keys) => string.Join(" + ",keys.Select(KeyName));
}

// Only configured keys have state outside explicit shortcut setup.
internal sealed class Chord
{
    public int[] Keys = [163];
    readonly HashSet<int> down = new(), hidden = new();
    readonly List<int> pending = new();
    public Action Press = delegate { }, Release = delegate { }, Interrupt = delegate { };
    public Action<int,bool> Replay = Desktop.Replay;
    public Action<IEnumerable<int>> ClearMods = Desktop.ReleaseModifiers;
    public bool Active {get;private set;}
    public bool Waiting {get;private set;}
    public bool Enabled = true;
    public bool IsPrimary => Keys.Length == 1 && Keys[0] is 1 or 2;

    public void Reset()
    {
        if (Active) Interrupt();
        Active=Waiting=false;
        down.Clear(); pending.Clear(); hidden.Clear();
    }
    public void ConfirmHold()
    {
        if (!Waiting) return;
        Waiting = false; Active = true; Press();
    }
    void Flush()
    {
        foreach (int key in pending) {hidden.Remove(key); Replay(key,false);}
        pending.Clear();
    }
    public bool Process(int key,bool up)
    {
        if (up)
        {
            var swallow = hidden.Remove(key);
            if (down.Remove(key))
            {
                if (Waiting) { Waiting=false; Replay(key,true); }
                if (pending.Remove(key)) Replay(key,true);
                if (Active) {Active=false; Release();}
            }
            return swallow;
        }
        if (hidden.Contains(key)) return true;
        if (!Enabled) return false;
        if (!Keys.Contains(key))
        {
            Flush();
            if (Waiting) {Waiting=false; hidden.Remove(Keys[0]); Replay(Keys[0],false);}
            Interrupt();
            return false;
        }
        if (!down.Add(key)) return hidden.Contains(key);
        if (!Keys.All(down.Contains))
        {
            if (Desktop.Modifier(key) || key is 1 or 2) return false;
            pending.Add(key);
            hidden.Add(key);
            return true;
        }
        pending.Clear();
        hidden.Add(key);
        if (IsPrimary) {Waiting=true; return true;}
        var passed = down.Where(k=>!hidden.Contains(k) && Desktop.Modifier(k)).ToArray();
        ClearMods(passed);
        foreach(var k in passed) hidden.Add(k);
        Active=true;
        Press();
        return true;
    }
}

internal sealed class Shortcuts : IDisposable
{
    delegate nint Hook(int n,nint msg,nint data);
    [DllImport("user32",SetLastError=true)] static extern nint SetWindowsHookEx(int kind,Hook cb,nint mod,uint tid);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32")] static extern nint CallNextHookEx(nint h,int n,nint msg,nint data);
    [DllImport("kernel32")] static extern nint GetModuleHandle(string? name);
    readonly Hook keyboard,mouse;
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    Dispatcher thread = null!;
    readonly Chord chord = new();
    DispatcherTimer hold = null!;
    readonly HashSet<int> captureDown = new();
    readonly List<int> captured = new();
    bool listening;
    public volatile bool Guard;
    public event Action? Start,Stop,Interrupt;
    public event Action<int[],bool>? Recorded;
    public Shortcuts()
    {
        keyboard=Keyboard; mouse=Mouse;
        var ready = new TaskCompletionSource();
        var worker = new Thread(() =>
        {
            thread = Dispatcher.CurrentDispatcher;
            hold = new DispatcherTimer {Interval = TimeSpan.FromMilliseconds(285)};
            hold.Tick += (_,_)=>{hold.Stop();chord.ConfirmHold();};
            chord.Press = ()=>ui.BeginInvoke(()=>Start?.Invoke());
            chord.Release = ()=>ui.BeginInvoke(()=>Stop?.Invoke());
            chord.Interrupt = ()=>{if (Guard || chord.Active) ui.BeginInvoke(()=>Interrupt?.Invoke());};
            var kb = SetWindowsHookEx(13,keyboard,GetModuleHandle(null),0);
            var ms = SetWindowsHookEx(14,mouse,GetModuleHandle(null),0);
            try
            {
                if (kb==0 || ms==0) {ready.SetException(new Win32Exception()); return;}
                ready.SetResult();
                Dispatcher.Run();
            }
            finally { UnhookWindowsHookEx(kb); UnhookWindowsHookEx(ms); }
        }) {Name="Shortcut pump", IsBackground=true};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        ready.Task.GetAwaiter().GetResult();
    }

    public void Set(int[] keys,bool enabled) => thread.Invoke(() =>
    {
        chord.Reset(); hold.Stop(); chord.Keys=keys; chord.Enabled=enabled;
        listening=false; captured.Clear(); captureDown.Clear();
    });
    public void Record() => thread.Invoke(() =>
    {
        chord.Reset(); hold.Stop(); listening = true; captured.Clear(); captureDown.Clear();
    });
    bool Handle(int k,bool up)
    {
        if (listening)
        {
            if (!up && k==27)
            {
                listening=false;
                ui.BeginInvoke(()=>Recorded?.Invoke([],true)); return true;
            }
            if (up && !captureDown.Remove(k)) return false;
            if (!up && (!captureDown.Add(k) || captured.Contains(k))) return true;
            if (!up) captured.Add(k);
            var snapshot = captured.ToArray();
            var finished = up && captureDown.Count==0;
            if (finished) listening=false;
            ui.BeginInvoke(()=>Recorded?.Invoke(snapshot,finished));
            return true;
        }
        bool consume = chord.Process(k,up);
        if (chord.Waiting) hold.Start(); else if (hold.IsEnabled) hold.Stop();
        return consume;
    }
    nint Keyboard(int n,nint msg,nint data)
    {
        if (n>=0 && Marshal.ReadIntPtr(data,16)!=Desktop.Signature && Marshal.ReadInt32(data)!=0xE7 &&
            Handle(Marshal.ReadInt32(data),msg is 0x101 or 0x105)) return 1;
        return CallNextHookEx(0,n,msg,data);
    }
    nint Mouse(int n,nint msg,nint data)
    {
        if (n>=0 && msg!=0x200 && Marshal.ReadIntPtr(data,24)!=Desktop.Signature)
        {
            int k = msg switch
            {
                0x201 or 0x202=>1, 0x204 or 0x205=>2, 0x207 or 0x208=>4,
                0x20B or 0x20C=>(Marshal.ReadInt32(data,8)>>16)==1 ? 5 : 6, _=>0
            };
            if (k!=0 && Handle(k,msg is 0x202 or 0x205 or 0x208 or 0x20C)) return 1;
        }
        return CallNextHookEx(0,n,msg,data);
    }
    public void Dispose() => thread.BeginInvokeShutdown(DispatcherPriority.Send);
}
