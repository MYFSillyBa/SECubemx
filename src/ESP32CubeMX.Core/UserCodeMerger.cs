using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed class UserCodeMerger
{
    private sealed record Block(string Name,int Start,int End,string Body);
    private static readonly Regex Marker=new(@"^[ \t]*/\*[ \t]*USER CODE (BEGIN|END) ([A-Za-z0-9_][A-Za-z0-9_ .-]*?)(?:[ \t]+/[^\r\n]*)?[ \t]*\*/[ \t]*(?:\r?\n|$)",RegexOptions.Multiline);
    private static readonly Regex MarkerPrefix=new(@"^[ \t]*/\*[ \t]*USER CODE (?:BEGIN|END)\b",RegexOptions.Multiline);
    private readonly string contents;
    private readonly List<Block> blocks=[];

    public UserCodeMerger(string contents)
    {
        this.contents=contents;
        MatchCollection pipeiJieguoJi=Marker.Matches(contents);
        var prefixes=MarkerPrefix.Matches(contents).Cast<Match>().ToArray();
        if(pipeiJieguoJi.Count!=prefixes.Length)
        {
            var unmatched=prefixes.Where(p=>!pipeiJieguoJi.Cast<Match>().Any(m=>m.Index==p.Index))
                .Select(p=>contents.Substring(p.Index,Math.Min(180,contents.Length-p.Index)).Split(new[]{"\r\n","\n"},StringSplitOptions.None)[0])
                .Take(3).ToArray();
            throw new IOException("USER CODE 标记格式无效。"+(unmatched.Length>0?" 未识别："+string.Join(" | ",unmatched):""));
        }
        Match? begin=null;
        var mingchengJi=new HashSet<string>(StringComparer.Ordinal);
        foreach(Match pipeiJieguo in pipeiJieguoJi)
        {
            string mingcheng=pipeiJieguo.Groups[2].Value;
            if(pipeiJieguo.Groups[1].Value=="BEGIN")
            {
                if(begin is not null||!mingchengJi.Add(mingcheng))throw new IOException($"USER CODE 区块重复或嵌套：{mingcheng}。");
                begin=pipeiJieguo;
            }
            else
            {
                if(begin is null||begin.Groups[2].Value!=mingcheng)throw new IOException($"USER CODE 区块不匹配：{mingcheng}。");
                int qidian=begin.Index+begin.Length;
                blocks.Add(new(mingcheng,qidian,pipeiJieguo.Index,contents[qidian..pipeiJieguo.Index]));
                begin=null;
            }
        }
        if(begin is not null)throw new IOException($"USER CODE 区块缺少结束标记：{begin.Groups[2].Value}。");
    }

    public bool HasBlocks=>blocks.Count>0;
    public bool HasContent=>blocks.Any(b=>!string.IsNullOrWhiteSpace(b.Body));
    public string Skeleton=>Replace(_=>"");
    public IReadOnlyDictionary<string,string> Sections=>blocks.ToDictionary(b=>b.Name,b=>b.Body,StringComparer.Ordinal);
    public string TransformUserCode(Func<string,string> transform)=>Replace(b=>transform(b.Body));

    public string Merge(UserCodeMerger previous)
    {
        foreach(var jiuXiang in previous.blocks.Where(b=>!string.IsNullOrWhiteSpace(b.Body)))
            if(!blocks.Any(b=>b.Name==jiuXiang.Name))throw new IOException($"新模板缺少原 USER CODE 区块 {jiuXiang.Name}，请先迁移其中代码。");
        return Replace(b=>previous.blocks.FirstOrDefault(x=>x.Name==b.Name)?.Body??b.Body);
    }

    private string Replace(Func<Block,string> body)
    {
        string jieguo=contents;
        foreach(var block in blocks.AsEnumerable().Reverse())jieguo=jieguo[..block.Start]+body(block)+jieguo[block.End..];
        return jieguo;
    }
}
