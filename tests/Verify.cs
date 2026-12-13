using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using Shengyu;
using NAudio.Wave;

partial class Verify
{
    static void Must(bool yes, string check)
    {
        if (!yes) throw new Exception("Failed " + check);
        Console.WriteLine("PASS " + check);
    }

    [STAThread]
    static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length>0 && args[0]=="--ui") { Ui();return; }
        if (args.Length>0 && args[0]=="--desktop") { DesktopTest(args[1]);return; }
        if (args.Length>0 && args[0]=="--published") { Published(int.Parse(args[1]));return; }
        if (args.Length>0 && args[0]=="--settings") { TestBindings(int.Parse(args[1]));return; }
        if (args.Length>0 && args[0]=="--view-terms") { ViewTerms();return; }
        if (args.Length>0 && args[0]=="--audio-terms") { AudioTerms(args[1]);return; }
        Unit();
        if(args.Length>0 && args[0]=="--terms") { Terms();return; }
        Run(args).GetAwaiter().GetResult();
    }
    static async Task Run(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        using(var device=Source.Open(""))Console.WriteLine("Default: " + device.FriendlyName);
        var clock = Stopwatch.StartNew();
        using var speech = new Speech();
        Console.WriteLine("Load + warmup " + clock.ElapsedMilliseconds);
        foreach (string path in args)
        {
            using var file = new WaveFileReader(path);
            Console.WriteLine(path + " " + file.WaveFormat.ToString());
            var pcm = new float[file.Length/2];
            int n = file.ToSampleProvider().Read(pcm,0,pcm.Length);
            int count = 0;
            string full = "";
            int offset = 0;
            clock.Restart();
            speech.Decode(pcm.Take(n).Chunk(640).Select(x=>{offset+=x.Length;return x;}),new Preferences(),x=>{
                full+=x; count++;Console.Write($"[{offset/16}]{x}");
            },default);
            Console.WriteLine($"\n{clock.ElapsedMilliseconds}ms for {file.TotalTime.TotalSeconds:0.00}s | " + full);
            Must(count >= 2, "incremental results");
            if (Path.GetFileName(path) == "0.wav") Must(full.Contains("昨天") && full.Contains("day",StringComparison.OrdinalIgnoreCase), "Chinese and English");
        }
        speech.Decode(Enumerable.Repeat(new float[1600],22),new Preferences(),_=>throw new Exception("Unexpected output on silence"),default);
        Console.WriteLine("PASS silence");
        var c = new Capture();
        var t = Task.Run(()=>c.Run(speech,new Preferences(), _=>{}));
        await Task.Delay(450);
        c.Stop();
        await t.WaitAsync(TimeSpan.FromSeconds(5));
        Must(t.IsCompletedSuccessfully && c.ReceivedSamples>1600,"WASAPI open / PCM frames / close");
    }
    static void Unit()
    {
        int pressed=0,released=0, interrupted=0;
        var c=new Chord {Press=()=>pressed++,Release=()=>released++,Interrupt=()=>interrupted++,ClearMods=_=>{}};
        bool Down(int k)=>c.Process(k,false);
        bool Up(int k)=>c.Process(k,true);
        Must(Down(163)&&Down(163)&&Up(163)&&pressed==1&&released==1,"hold and repeat");
        c.Keys=[162,160,5];
        Must(!Down(162)&&!Down(160)&&Down(5)&&pressed==2&&Up(160)&&Up(162)&&Up(5)&&released==2,"Ctrl + Shift + mouse side button");
        c.Keys=[65,66,67,68,69];
        Must(Down(66)&&Down(69)&&Down(65)&&Down(68)&&Down(67)&&pressed==3&&Up(68)&&released==3,"five keys in any order");
        c.Reset(); c.Keys=[2]; int replayed=0; c.Replay=(_,_)=>replayed++;
        Must(Down(2)&&Up(2)&&replayed==1&&pressed==3,"short right click");
        Down(2);c.ConfirmHold();Up(2);
        Must(pressed==4&&released==4,"long right click");
        c.Enabled=false;Must(!Down(2)&&!Up(2)&&pressed==4,"pause");
        Must(Lexicon.Parse("声域 = 声屿\nchat gpt = ChatGPT\n声域软件 = 声屿软件",out var lex)==null,"valid dictionary");
        Must(lex.Format("声域",true,false)=="" && lex.Format("声域",true,true)=="声屿","pending prefix and final flush");
        Must(lex.Format("声域软件，Chat GPT。",true,false)=="声屿软件，ChatGPT。","longest match and casing");
        Must(lex.Format("今天，版本 1.2！",false,true)=="今天版本 1.2","punctuation toggle");
        Must(Lexicon.Parse("x=a\nX=b",out _)!=null,"reject duplicates");
    }
    static void Terms()
    {
        Lexicon.Parse("",out var lex);
        void Check(string input,string expected,Lexicon? custom=null)
        {
            var dictionary=custom??lex;
            var previous="";
            // Every possible token cut must be safe to append to an external text field.
            for(int n=1;n<=input.Length;n++)
            {
                var current=dictionary.Format(input[..n],true,false);
                if(!current.StartsWith(previous,StringComparison.Ordinal)||!expected.StartsWith(current,StringComparison.Ordinal))
                    throw new Exception($"stream changed after '{input[..n]}' → '{current}', expected prefix of '{expected}'");
                previous=current;
            }
            string final=dictionary.Format(input,true,true);
            Must(final==expected && final.StartsWith(previous,StringComparison.Ordinal),input+" → "+final);
        }
        Check("chat G P T，chat G P T，chatgpt","ChatGPT，ChatGPT，ChatGPT");
        Check("G P T，g pt，GP T，chat GP T","GPT，GPT，GPT，ChatGPT");
        Check("Todays，to dex，code X","Codex，Codex，Codex");
        Check("erminal germinal germinal","Gemini Gemini Gemini");
        Check("我用 Todays 改代码，让 germinal 看一下","我用 Codex 改代码，让 Gemini 看一下");
        Check("问一下to dex和chatgpt","问一下Codex和ChatGPT");
        Check("请使用 readme 文档来阅读详细的项目信息","请使用 README 文档来阅读详细的项目信息");
        Check("I am a student","I am a student");
        Check("Please open the terminal and read me the first paragraph.","Please open the terminal and read me the first paragraph.");
        Check("Today's meeting starts at ten. Todays meeting.","Today's meeting starts at ten. Todays meeting.");
        Check("A germinal center and the error code X.","A germinal center and the error code X.");
        Check("Germinal centers and Terminal","Germinal centers and Terminal");
        Check("mycodex codexTools code XML using gpt_client chartGPT chat rooms","mycodex codexTools code XML using gpt_client chartGPT chat rooms");
        Check("Use code X with Chat G P T and Gemini.","Use Codex with ChatGPT and Gemini.");
        Check("chatgpt.com 与 README.md","ChatGPT.com 与 README.md");
        Lexicon.Parse("germinal = germinal\nChat G P T = 我的助手",out var dict);
        Check("germinal，Chat G P T","germinal，我的助手",dict);
        Must(Lexicon.Parse("OpenAI\nGitHub\nchat GPT = 助手",out var names)==null && names.Count==3,"one-name rules");
        Check("Open A I 和 git hub 及 chat GPT","OpenAI 和 GitHub 及 助手",names);
        Check("MyGithubBot is not an open air museum.","MyGithubBot is not an open air museum.",names);
        Must(lex.Format("chat G P T，germinal，code X",true,true,false)=="chat G P T，germinal，code X","switch off");
        Must(lex.Format("chat G P T，germinal，code X",false,true)=="ChatGPTGeminiCodex","punctuation off");
        Must(lex.Format("打开 chat G P T 检查",true,false)=="打开 ChatGPT 检查","output before key release");
        Must(lex.Format("现在说 chat G P",true,false)=="现在说 ","hold possible partial name");
        Must(lex.Format("让他打开 chat",true,true)=="让他打开 chat","flush unmatched partial name");
    }
    static void AudioTerms(string folder)
    {
        using var speech=new Speech();
        var files=Directory.GetFiles(folder,"*.wav").OrderBy(s=>s).ToList();
        Must(files.Count==19,"19 local speech samples");
        foreach(var path in files)
        {
            using var file=new WaveFileReader(path);
            var pcm=new float[file.Length/2];
            int n=file.ToSampleProvider().Read(pcm,0,pcm.Length);
            string raw="", full="";
            speech.Decode(pcm.Take(n).Chunk(640),new Preferences(),x=>full+=x,default,x=>raw=x);
            string key=Path.GetFileNameWithoutExtension(path);
            string expected=key.StartsWith("Huihui")
                ? new[]{"请用 Codex 再看一下这个项目","我在用 ChatGPT 和 Gemini","请使用 README 文档来阅读详细的项目信息","今天天气不错，请帮我把文件放到桌面","请使用 GPT 润色这段英文"}[key[^1]-'0']
                : new[]{"Codex Codex Codex","ChatGPT ChatGPT GPT","Gemini Gemini Gemini","I am a student","Today's meeting starts at ten","Please open the terminal and read me the first paragraph","Use Codex with ChatGPT and Gemini"}[key[^1]-'0'];
            Must(full.Replace(",","").Replace(".","")==expected,$"{key} | {raw} → {full}");
        }
    }
}
