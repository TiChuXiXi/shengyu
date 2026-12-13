using System.Text;

namespace Shengyu;

internal sealed class Lexicon
{
    enum Outcome { Skip, Wait, Accept }
    sealed record Rule(string From, string To, bool Join = false, bool Context = false, bool GuardSplit = false);
    readonly Dictionary<char, List<Rule>> personal = new();
    public int Count { get; private set; }

    // Spellings of products are distinct from ambiguous ordinary English words.
    static readonly Dictionary<char,List<Rule>> technology = Index([
        new("chatgpt","ChatGPT",true),
        new("chat-gpt","ChatGPT",true),
        new("gpt","GPT",true),
        new("codex","Codex",Join:true,GuardSplit:true),
        new("gemini","Gemini",true),
        new("readme","README"),
        new("todays","Codex",Context:true),
        new("to dex","Codex",Context:true),
        new("erminal","Gemini",Context:true),
        new("germinal","Gemini",Context:true)
    ]);

    static Dictionary<char,List<Rule>> Index(IEnumerable<Rule> rules) =>
        rules.GroupBy(r=>char.ToUpperInvariant(r.From[0])).ToDictionary(g=>g.Key,g=>g.OrderByDescending(r=>r.From.Length).ToList());

    public static string? Parse(string text, out Lexicon lex)
    {
        lex = new();
        var all = new List<Rule>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int line=0;
        foreach(var raw in text.Split('\n'))
        {
            line++;
            var s=raw.Trim();
            if(s.Length==0) continue;
            int eq=s.IndexOfAny(['=','＝']);
            if(eq<0 && s.Length is >=2 and <=64 && s.All(char.IsAsciiLetter))
            {
                if(!used.Add(s))return $"第 {line} 行的原词已存在";
                all.Add(new(s,s,Join:true));
            }
            else
            {
                if(eq<1 || eq==s.Length-1) return $"第 {line} 行请填英文专名或「原词 = 新词」";
                var a=s[..eq].Trim();var b=s[(eq+1)..].Trim();
                if(a.Length>64 || b.Length>160 || a.Any(char.IsControl) || b.Any(char.IsControl))
                    return $"第 {line} 行请缩短词条或去掉制表符";
                if(!used.Add(a))return $"第 {line} 行的原词已存在";
                all.Add(new(a,b));
            }
            if(all.Count>500)return "最多支持 500 条规则";
        }
        foreach(var item in Index(all))lex.personal.Add(item.Key,item.Value);
        lex.Count=all.Count;
        return null;
    }

    static bool IsHan(char c) => c is >= '\u3400' and <= '\u9FFF';
    static bool Word(char c) => char.IsAsciiLetterOrDigit(c) || c=='_';
    static bool Boundary(char c) => c=='\0'||"。，！？、：；,.!?;:()（）“”\"".Contains(c);

    // The next English word can distinguish a repeated product name from ordinary
    // language ("germinal germinal" vs "germinal center"). Do not decide on a prefix.
    static Outcome Context(string s,int start,int end,bool finished)
    {
        int left=start-1, right=end;
        while(left>=0 && s[left]==' ')left--;
        while(right<s.Length && s[right]==' ')right++;
        char before=left<0?'\0':s[left], after=right==s.Length?'\0':s[right];
        if(IsHan(before)||IsHan(after))return Outcome.Accept;
        int wordStart=left+1;
        while(wordStart>0 && Word(s[wordStart-1]))wordStart--;
        string previous=s[wordStart..(left+1)].ToLowerInvariant();
        if(previous is "use" or "using" or "ask" or "open" or "try" or "via" or "google" or "openai"
            or "erminal" or "germinal" or "gemini" or "todays" or "codex")return Outcome.Accept;
        if(!Boundary(before)) return Outcome.Skip;
        if(Boundary(after))return Outcome.Accept;
        int next=right;
        while(next<s.Length && Word(s[next]))next++;
        if(next==s.Length && !finished)return Outcome.Wait;
        return s[right..next].ToLowerInvariant() is "erminal" or "germinal" or "gemini" or "todays" or "codex"
            ? Outcome.Accept : Outcome.Skip;
    }

    static Outcome Match(Rule rule,string s,int start,bool finished,out int end)
    {
        end=start;
        if(start>0 && Word(rule.From[0]) && Word(s[start-1])) return Outcome.Skip;
        for(int n=0;n<rule.From.Length;n++)
        {
            if(n>0 && rule.Join && end<s.Length && s[end]==' ')end++;
            if(end==s.Length)return finished?Outcome.Skip:Outcome.Wait;
            if(char.ToUpperInvariant(s[end])!=char.ToUpperInvariant(rule.From[n]))return Outcome.Skip;
            end++;
        }
        if(Word(rule.From[^1]))
        {
            if(end==s.Length && !finished)return Outcome.Wait;
            if(end<s.Length && Word(s[end]))return Outcome.Skip;
        }
        if(rule.Context || (rule.GuardSplit && end-start>rule.From.Length))
            return Context(s,start,end,finished);
        return Outcome.Accept;
    }

    static Outcome Lookup(Dictionary<char,List<Rule>> map,string s,int i,bool finished,out int end,out string replacement)
    {
        end=i; replacement="";
        if(map.TryGetValue(char.ToUpperInvariant(s[i]),out var rules))
        {
            foreach(var r in rules)
            {
                var result=Match(r,s,i,finished,out end);
                if(result==Outcome.Skip)continue;
                replacement=r.To;
                return result;
            }
        }
        return Outcome.Skip;
    }

    internal static string Clean(string raw)
    {
        var clean=new StringBuilder(raw.Length);
        bool space=false;
        foreach(char c in raw.Replace("<unk>",""))
        {
            if(char.IsWhiteSpace(c)){space=true;continue;}
            if(char.IsControl(c))continue;
            if(space && clean.Length>0 && !"，。？！、；：,.!?;:".Contains(c)
                && !"，。？！、；：".Contains(clean[^1]) && !(IsHan(c)&&IsHan(clean[^1])))clean.Append(' ');
            clean.Append(c);
            space=false;
        }
        return clean.ToString();
    }

    // Match against the punctuation-bearing input so clause boundaries survive
    // even when the user disables automatic punctuation in the final text.
    public string Format(string raw,bool punctuation,bool finished,bool techNames=true)
    {
        var s=Clean(raw);
        var result=new StringBuilder(s.Length);
        for(int i=0;i<s.Length;)
        {
            var match=Lookup(personal,s,i,finished,out int end,out string value);
            if(match==Outcome.Skip && techNames)match=Lookup(technology,s,i,finished,out end,out value);
            if(match==Outcome.Wait)break;
            if(match==Outcome.Accept)
            {
                result.Append(value); i=end; continue;
            }
            char c=s[i++];
            if(!punctuation && "，。？！、；：,?!;:".Contains(c))continue;
            if(!punctuation && c=='.' && (i<2 || i==s.Length || !char.IsDigit(s[i-2]) || !char.IsDigit(s[i])))continue;
            result.Append(c);
        }
        return result.ToString();
    }
}
