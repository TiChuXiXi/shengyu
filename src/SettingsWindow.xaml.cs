using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using System.ComponentModel;

namespace Shengyu;

public partial class SettingsWindow : Window
{
    readonly Host host;
    readonly DispatcherTimer timeout=new() {Interval=TimeSpan.FromSeconds(12)};
    readonly Brush green=new SolidColorBrush(Color.FromRgb(12,134,116));
    readonly Brush muted=new SolidColorBrush(Color.FromRgb(175,209,208));
    readonly Brush error=new SolidColorBrush(Color.FromRgb(172,69,44));
    bool updating=true, testing;
    string original="", corrected="";
    bool showOriginal;
    Preferences P => host.Pref;
    internal SettingsWindow(Host owner)
    {
        host=owner;
        InitializeComponent();
        var area=SystemParameters.WorkArea;
        double scale=Math.Min(area.Width/Width,area.Height/Height);
        if(scale<1)
        {
            var page=(Grid)Content;
            Content=null;page.Width=Width;page.Height=Height;
            Width=Math.Floor(Width*scale); Height=Math.Floor(Height*scale);
            Content=new Viewbox {Child=page};
        }
        Method.ItemsSource=new[]{"实时逐字输入","松开后粘贴（兼容模式）"};
        Method.SelectedIndex=P.Paste?1:0;
        Populate();
        Punct.IsChecked=P.Punctuation;
        Motion.IsChecked=P.Indicator;
        TechNames.IsChecked=P.TechNames;
        try { Startup.IsChecked=Preferences.Startup; }
        catch {Startup.IsEnabled=false;}
        Words.Text=P.Rules;
        for (int i=0;i<56;i++) Meter.Children.Add(new Rectangle
        {
            Width=4,Height=4,RadiusX=2,RadiusY=2,Fill=muted,Margin=new Thickness(0,0,3,0)
        });
        timeout.Tick+=(_,_)=>{timeout.Stop();host.CancelRecord();};
        Deactivated+=(_,_)=>{host.CancelRecord(); if(testing)host.Cancel();};
        PreviewKeyDown+=(_,e)=>{ if (e.Key==Key.Escape && !host.RecordingKey && !testing) Close(); };
        updating=false;
        UpdateState(); ValidateWords();
    }
    internal bool CanTest => Test.IsChecked==true && IsActive;
    internal void UpdateState()
    {
        if (host.RecordingKey) return;
        KeyLabel.Text=Desktop.Describe(P.Hotkey);
        KeyLabel.ToolTip=KeyLabel.Text;
        Status.Text=host.State;
        Dot.Fill=new SolidColorBrush(host.Ready?Color.FromRgb(125,242,199):Color.FromRgb(255,192,129));
        Talk.IsEnabled=host.Ready;
        TestHint.Text=$"按住 {KeyLabel.Text} 或下方按钮试音。文字只在本页显示，关闭设置后清除。";
        MethodHint.Text=P.Paste?"松开时整段粘贴，会替换剪贴板内容":"边说边输入，保留剪贴板内容";
        BindingHint.Text=P.Hotkey.Length==1 && P.Hotkey[0] is 1 or 2?
            "长按说话，轻点仍可单击。会影响拖拽。":"支持键盘、鼠标及混合组合，区分左右键";
    }
    void Populate()
    {
        bool old=updating; updating=true;
        var sources=Source.List();
        if (!sources.Any(s=>s.Id==P.Device)) sources.Add(new(P.Device,"上次所选设备已断开，请重新选择"));
        Mics.ItemsSource=sources;
        Mics.SelectedItem=sources.First(s=>s.Id==P.Device);
        MicDescription(); updating=old;
    }
    void MicDescription()
    {
        try
        {
            using var mic=Source.Open(P.Device);
            MicHint.Text=P.Device==""?mic.FriendlyName:"仅在听写或试音期间启用";
        }
        catch { MicHint.Text="设备不可用，请重新选择"; }
    }
    void RefreshMics(object sender,EventArgs e) => Populate();
    void MicChange(object sender,SelectionChangedEventArgs e)
    {
        if (updating || Mics.SelectedItem is not Source d) return;
        if(!Store(P with {Device=d.Id})) Populate();
        MicDescription();
    }
    void MethodChange(object sender,SelectionChangedEventArgs e)
    {
        if (!updating && !Store(P with {Paste=Method.SelectedIndex==1}))
        {
            updating=true; Method.SelectedIndex=P.Paste?1:0; updating=false;
        }
    }
    void Switch(object sender,RoutedEventArgs e)
    {
        if(updating) return;
        if (!Store(P with {Punctuation=Punct.IsChecked==true,Indicator=Motion.IsChecked==true,TechNames=TechNames.IsChecked==true}))
        {
            updating=true;
            Motion.IsChecked=P.Indicator; Punct.IsChecked=P.Punctuation;
            TechNames.IsChecked=P.TechNames;
            updating=false;
        }
    }
    void StartupClick(object sender,RoutedEventArgs e)
    {
        if(updating) return;
        try {Preferences.Startup=Startup.IsChecked==true; Saved();}
        catch {updating=true; Startup.IsChecked=Startup.IsChecked!=true; updating=false; Saved(false);}
    }
    bool Store(Preferences p)
    {
        bool ok=host.Save(p);
        Saved(ok);return ok;
    }
    void Saved(bool ok=true)
    {
        Notice.Foreground=ok?green:error;
        Notice.Text=ok?"已保存":"保存失败";
    }
    void CloseClick(object sender,RoutedEventArgs e)=>Close();
    void DragHeader(object sender,MouseButtonEventArgs e)
    {
        if (e.ButtonState==MouseButtonState.Pressed && !testing) DragMove();
    }
    void BindClick(object sender,RoutedEventArgs e)
    {
        if(!host.StartRecord())return;
        Bind.IsEnabled=false; Bind.Content="等待按键…";
        BindingHint.Text="一起按下想用的键，全部松开后保存";
        Status.Text="录制中    ·    按 Esc 取消    ·    12 秒后自动退出";
        KeyLabel.Text="新快捷键";
        timeout.Start();
    }
    internal void SetKey(int[] keys,bool done)
    {
        if(done)
        {
            timeout.Stop(); Bind.IsEnabled=true; Bind.Content="录制快捷键";
            if(keys.Length!=0) Saved(keys.SequenceEqual(P.Hotkey));
            UpdateState();
        }
        else {KeyLabel.Text=Desktop.Describe(keys);Bind.Content="松开保存";}
    }
    void TabChange(object sender,RoutedEventArgs e)
    {
        if (updating || MainPage==null) return;
        if(testing)host.Cancel();
        MainPage.Visibility=General.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        WordsPage.Visibility=Dictionary.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        TestPage.Visibility=Test.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        Notice.Text=General.IsChecked==true?"更改自动保存":Dictionary.IsChecked==true?"仅保存在这台电脑":"不向其他窗口输入";
        Notice.Foreground=new SolidColorBrush(Color.FromRgb(93,117,132));
    }
    void EditWords(object sender,TextChangedEventArgs e) { if(!updating) ValidateWords(); }
    void ValidateWords()
    {
        var msg=Lexicon.Parse(Words.Text,out var lex);
        Example.Visibility=Words.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        bool changed=Words.Text!=P.Rules;
        Count.Text=msg??$"{lex.Count} 条规则"+(changed?"    ·    尚未保存":"");
        Count.Foreground=msg==null?green:error;
        Apply.IsEnabled=changed && msg==null;
    }
    void SaveRules(object sender,RoutedEventArgs e)
    {
        Store(P with {Rules=Words.Text}); ValidateWords();
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if(Words.Text!=P.Rules && !Dispatcher.HasShutdownStarted)
        {
            var choice=MessageBox.Show(this,"保存对个人词典的修改吗？","声屿",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(choice==MessageBoxResult.Cancel) e.Cancel=true;
            else if(choice==MessageBoxResult.Yes)
            {
                if(!Apply.IsEnabled || !Store(P with{Rules=Words.Text})) {Dictionary.IsChecked=true;e.Cancel=true;}
            }
        }
        if(!e.Cancel) timeout.Stop();
        base.OnClosing(e);
    }
    void StartTest(object sender,MouseButtonEventArgs e)
    {
        if (!host.Ready || host.Busy) return;
        Talk.CaptureMouse();
        host.Begin(true); e.Handled=true;
    }
    void EndTest(object sender,MouseEventArgs e)
    {
        if(Talk.IsMouseCaptured)Talk.ReleaseMouseCapture();
        if(testing)host.Release();
    }
    void ClearTest(object sender,RoutedEventArgs e)
    {
        if(testing)host.Cancel();
        ResetComparison();
        PreviewText.Text=""; Prompt.Visibility=Visibility.Visible;
        if(!testing) TestState.Text="等你开口";
    }
    void ResetComparison()
    {
        original=corrected=""; showOriginal=false;
        Compare.Visibility=Visibility.Collapsed;
        Compare.Content="查看原始识别";
    }
    void CompareClick(object sender,RoutedEventArgs e)
    {
        showOriginal=!showOriginal;
        PreviewText.Text=showOriginal?original:corrected;
        TestState.Text=showOriginal?"原始识别":"输入结果";
        Compare.Content=showOriginal?"查看输入结果":"查看原始识别";
        PreviewScroll.ScrollToHome();
    }
    internal void StartPreview()
    {
        ResetComparison();
        testing=true; PreviewText.Text=""; Prompt.Visibility=Visibility.Collapsed;
        TestState.Text="正在聆听…"; Talk.Content="松开结束";
    }
    internal void Preview(string part)
    {
        PreviewText.Text+=part; PreviewScroll.ScrollToEnd();
    }
    internal void FinishPreview(string result,string? raw=null)
    {
        testing=false; TestState.Text=result; Talk.Content="按住试音";
        if(!string.IsNullOrEmpty(raw) && raw!=PreviewText.Text)
        {
            original=raw; corrected=PreviewText.Text;
            Compare.Visibility=Visibility.Visible;
            TestState.Text="输入结果";
        }
        ShowLevel(0);
    }
    internal void ShowLevel(float level)
    {
        int i=0;
        foreach(Rectangle r in Meter.Children)
        {
            bool on=i<Meter.Children.Count*level;
            r.Fill=on?green:muted;
            r.Height=on?7+Math.Abs(14*Math.Sin(i*.78+level*9)):4;
            i++;
        }
    }
}
