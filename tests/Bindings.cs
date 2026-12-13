using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using Shengyu;

partial class Verify
{
    static void TestBindings(int id)
    {
        var process=Process.GetProcessById(id);
        var settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shengyu","settings.json");
        var p=Preferences.Read();
        Must(p.Hotkey.SequenceEqual(new[]{163}) && p.Punctuation && p.Indicator && p.Rules=="" && !p.Paste && p.Device=="","default test profile");
        using var signal=EventWaitHandle.OpenExisting(@"Local\Shengyu_Show_575BDCF2");
        signal.Set();
        Thread.Sleep(700);
        process.Refresh();
        var hwnd=process.MainWindowHandle;
        Must(hwnd!=0 && process.MainWindowTitle.Contains("声屿"),"published settings window");
        var win=AutomationElement.FromHandle(hwnd);
        AutomationElement Find(string name)=>win.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,name)) ?? throw new Exception("Missing "+name);
        void Click(string name)
        {
            var button=Find(name);
            ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Thread.Sleep(260);
        }
        void Change(bool multi)
        {
            Click("Bind");
            Must(!Find("Bind").Current.IsEnabled,"shortcut recorder started");
            Must(Desktop.GetForegroundWindow()==hwnd,"only send to our active settings");
            try
            {
                RightCtrl(true);
                if(multi) keybd_event(119,66,0,0);
                Thread.Sleep(105);
            }
            finally
            {
                if(multi) keybd_event(119,66,2,0);
                RightCtrl(false);
            }
            Thread.Sleep(310);
            Must(Find("Bind").Current.IsEnabled,"recording stopped on release");
            var actual=Preferences.Read().Hotkey;
            Must(File.Exists(settings)&&actual.SequenceEqual(multi ? new[]{163,119}:new[]{163}),"durable shortcut "+Desktop.Describe(actual));
        }
        Change(true);
        Change(false);
        Must(Preferences.Read().Punctuation,"initial punctuation enabled");
        var sw=(TogglePattern)Find("Punct").GetCurrentPattern(TogglePattern.Pattern);
        sw.Toggle();Thread.Sleep(200);
        Must(!Preferences.Read().Punctuation,"saved punctuation off");
        sw.Toggle();Thread.Sleep(200);
        Must(Preferences.Read().Punctuation,"restored punctuation on");
        ((SelectionItemPattern)Find("Dictionary").GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        Thread.Sleep(180);
        var words=(ValuePattern)Find("Words").GetCurrentPattern(ValuePattern.Pattern);
        words.SetValue("声域 = 声屿");Thread.Sleep(130);Click("Apply");
        Must(Preferences.Read().Rules=="声域 = 声屿","saved dictionary");
        words.SetValue("");Thread.Sleep(130);Click("Apply");
        Must(Preferences.Read().Rules=="","restored empty dictionary");
        ((WindowPattern)win.GetCurrentPattern(WindowPattern.Pattern)).Close();
        Thread.Sleep(300);process.Refresh();
        Must(!process.HasExited && process.MainWindowHandle==0,"closed settings, still in tray");
    }
}
