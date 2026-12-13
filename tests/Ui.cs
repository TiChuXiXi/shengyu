using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Shengyu;
using NAudio.Wave;
using Forms=System.Windows.Forms;

partial class Verify
{
    static RenderTargetBitmap SaveScreen(FrameworkElement panel,string name,Brush? backdrop=null)
    {
        panel.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
        if(backdrop!=null)
        {
            var canvas=new DrawingVisual();
            using(var g=canvas.RenderOpen())g.DrawRectangle(backdrop,null,new Rect(panel.RenderSize));
            bitmap.Render(canvas);
        }
        bitmap.Render(panel);
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs=File.Create(Path.Combine(".build",name+".png"));enc.Save(fs);
        Console.WriteLine("Rendered "+name);
        return bitmap;
    }
    static void CheckEdges(SettingsWindow win,string name)
    {
        var pixels=SaveScreen(win,name);
        if(win.ActualWidth!=784 || win.ActualHeight!=666)return;
        byte[] At(int x,int y){
            var sample=new byte[4];
            pixels.CopyPixels(new Int32Rect(x,y,1,1),sample,4,0);
            return sample;
        }
        Must(At(0,0)[3]==0 && At(783,665)[3]==0,"transparent outer margin");
        foreach (var (x,y) in new[]{(24,400),(759,400),(392,635)})
        {
            var p=At(x,y);
            Must(p[3]==255 && p[2]<160,$"{name} opaque outline at {x},{y}");
        }
        Must(At(22,400)[3] is >0 and <255 && At(392,640)[3]>At(392,658)[3],"shadow fades into background");
        Must(!win.Frame.IsHitTestVisible,"frame does not intercept clicks");
    }

    static Application App()
    {

        return new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
    }

    static void Ui()
    {
        var app=App();
        app.Startup+=async (_,_)=>{
            using var host=new Host();
            host.Initialize();
            for(int i=0;i<150 && !host.Ready;i++) await Task.Delay(100);
            Must(host.Ready,"model ready");
            host.ShowSettings();
            var win=app.Windows.OfType<SettingsWindow>().Single();
            await Task.Delay(320);
            SaveScreen(win,"main");
            win.Dictionary.IsChecked=true;
            await Task.Delay(60); SaveScreen(win,"lex");
            win.Test.IsChecked=true;
            await Task.Delay(60); SaveScreen(win,"test");
            Must(host.Pref.Hotkey.SequenceEqual(new[]{163}) && win.IsActive,"default shortcut and our window");
            RightCtrl(true);
            try
            {
                await Task.Delay(400);
                Must(host.Busy,"keyboard hook started mic test");
            }
            finally {RightCtrl(false);}
            for(int i=0;i<50 && host.Busy;i++)await Task.Delay(100);
            Must(!host.Busy,"mic test stopped");
            Must(!win.TestState.Text.Contains("检查"),"test ended without microphone error");
            win.Close(); app.Shutdown();
        };
        app.Run();
    }
    static void ViewTerms()
    {
        var app=App();
        app.Startup+=async (_,_)=>{
            using var host=new Host();
            host.Initialize();
            for(int i=0;i<150 && !host.Ready;i++)await Task.Delay(100);
            Must(host.Ready,"preview model loaded");
            var win=new SettingsWindow(host){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-6000,Top=-3000};
            win.Show();
            await Task.Delay(120);
            CheckEdges(win,"main");
            win.Dictionary.IsChecked=true;
            await Task.Delay(100);
            CheckEdges(win,"terms");
            Must(win.TechNames.IsChecked==true,"enabled by default");
            win.Test.IsChecked=true;
            await Task.Delay(100);
            CheckEdges(win,"trial");
            SaveScreen(win,"white",Brushes.White);
            SaveScreen(win,"dark",new SolidColorBrush(Color.FromRgb(30,34,40)));
            win.StartPreview();
            win.Preview("请用 Codex 和 ChatGPT 看一下 README。");
            win.FinishPreview("试音完成","请用 code X 和 chat G P T 看一下 readme。");
            await Task.Delay(100);
            SaveScreen(win,"compare");
            Must(win.Compare.IsVisible,"comparison available");
            win.Compare.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Must(win.PreviewText.Text.Contains("chat G P T"),"show original");
            win.Compare.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Must(win.PreviewText.Text.Contains("ChatGPT"),"show corrected text");
            win.StartPreview();
            Must(!win.Compare.IsVisible && win.PreviewText.Text=="","old data cleared");
            win.Close();app.Shutdown();
        };
        app.Run();
    }
    [DllImport("user32")] static extern void keybd_event(byte k,byte scan,uint flags,nuint extra);
    static void RightCtrl(bool down)=>keybd_event(163,29,down?1u:3u,0);
    delegate bool EnumProc(nint hwnd,nint param);
    [DllImport("user32")]static extern bool EnumWindows(EnumProc callback,nint arg);
    [DllImport("user32")]static extern bool IsWindowVisible(nint h);
    static bool HasPulse(int id)
    {
        bool found=false;
        EnumWindows((h,_)=>{
            Desktop.GetWindowThreadProcessId(h,out uint pid);
            if(pid==id && IsWindowVisible(h) && (Desktop.GetWindowLong(h,-20)&0x08000020)==0x08000020) found=true;
            return true;
        },0);
        return found;
    }
    static void Published(int id)
    {
        var app=App();
        app.Startup+=async (_,_)=>{
            using var form=new Forms.Form {Text="声屿 · 快捷键验证",Width=330,Height=90,StartPosition=Forms.FormStartPosition.CenterScreen};
            var edit=new Forms.TextBox {Dock=Forms.DockStyle.Fill};
            form.Controls.Add(edit);form.Show();form.Activate(); edit.Focus();
            await Task.Delay(200);
            var f=Desktop.Target.Current();
            Must(f.Field==edit.Handle && f.Valid && !HasPulse(id),"our test field / idle tray");
            RightCtrl(true);
            try
            {
                await Task.Delay(700);
                Must(HasPulse(id) && f.Valid,"published process showed click-through indicator and held focus");
            }
            finally { RightCtrl(false); }
            await Task.Delay(2000);
            Must(!HasPulse(id) && f.Valid,"published process released shortcut and hid indicator");
            form.Close();app.Shutdown();
        };
        app.Run();
    }
    static void DesktopTest(string path)
    {
        var app=App();
        using var speech=new Speech();
        using var file=new WaveFileReader(path);
        var pcm=new float[file.Length/2];
        int n=file.ToSampleProvider().Read(pcm,0,pcm.Length);
        app.Startup+=async (_,_)=>{
            using var form=new Forms.Form {Text="声屿输入验证",Width=490,Height=138,StartPosition=Forms.FormStartPosition.CenterScreen};
            var edit=new Forms.TextBox {Dock=Forms.DockStyle.Top,Multiline=true,Height=60};
            var other=new Forms.TextBox {Dock=Forms.DockStyle.Bottom};
            form.Controls.Add(edit);form.Controls.Add(other);
            form.Show();form.Activate(); edit.Focus();
            await Task.Delay(120);
            var target=Desktop.Target.Current();
            Must(target.Window==form.Handle && target.Field==edit.Handle && target.Valid,"our local text field has focus");
            var pulse=new Pulse();
            pulse.Begin(()=>0.74f);await Task.Delay(160);SaveScreen(pulse,"pulse");
            Must(target.Valid,"indicator never grabs focus");
            string expected="";
            int count=0;
            await Task.Run(()=>speech.Decode(pcm.Take(n).Chunk(640),new Preferences(),part=>{
                app.Dispatcher.Invoke(()=>{
                    if(!target.Valid || target.Field!=edit.Handle) throw new Exception("Left test field");
                    if(!Desktop.Type(part))throw new Exception("SendInput failed");
                    expected+=part;count++;
                });
                Thread.Sleep(30);
            },default));
            await Task.Delay(100);
            Console.WriteLine(edit.Text);
            Must(count>=5 && expected==edit.Text && expected.Contains("礼拜二"), "decoded increments reached native edit field");
            other.Focus();await Task.Delay(40);
            Must(!target.Valid && other.Text=="","changed field blocked");
            pulse.End();pulse.Close(); form.Close();app.Shutdown();
        };
        app.Run();
    }
}
