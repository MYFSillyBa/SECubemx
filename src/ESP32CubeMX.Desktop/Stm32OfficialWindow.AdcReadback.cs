using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    // An IOC list slot is NOT necessarily its hardware rank. Keep slot, group and
    // .Ext scope separate (a repeated rank or a missing field is not a default).
    private static readonly Regex AdcSlotKey = new(
        @"^(?<field>(?:Injected)?(?:Channel|Rank|SamplingTime))-(?<slot>[0-9]+)#Channel(?<group>Regular|Injected)Conversion(?<ext>\.Ext)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static Control? AdcSequenceReadback(string instance, IReadOnlyDictionary<string,string> ioc)
    {
        var jiluJi = new Dictionary<(bool Injected, int Slot, bool Ext),Dictionary<string,string>>();
        string qianzhui=instance+".";
        foreach(var (jian,zhi) in ioc)
        {
            if(!jian.StartsWith(qianzhui,StringComparison.Ordinal))continue;
            var match=AdcSlotKey.Match(jian[qianzhui.Length..]);
            if(!match.Success || !int.TryParse(match.Groups["slot"].Value,NumberStyles.None,CultureInfo.InvariantCulture,out var slot))continue;
            bool injected=match.Groups["group"].Value=="Injected";
            string field=match.Groups["field"].Value;
            if(injected!=field.StartsWith("Injected",StringComparison.Ordinal))continue;
            var index=(injected,slot,match.Groups["ext"].Success);
            if(!jiluJi.TryGetValue(index,out var fields))jiluJi[index]=fields=new(StringComparer.Ordinal);
            fields[injected?field["Injected".Length..]:field]=zhi;
        }
        if(jiluJi.Count==0)return null;
        var mianban=new StackPanel{Spacing=3};
        mianban.Children.Add(Text("转换序列 · IOC 记录（只读）",true));
        mianban.Children.Add(Text("按文件中的记录号分组。位次取自 Rank；未记录的字段不推算。"));
        var fenzuJi=jiluJi.OrderBy(x=>x.Key.Injected).ThenBy(x=>x.Key.Ext).ThenBy(x=>x.Key.Slot).ToArray();
        const int daxiao=12;int page=0;
        var liebiao=new StackPanel{Spacing=4};mianban.Children.Add(liebiao);
        var nav=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,IsVisible=fenzuJi.Length>daxiao};
        var shangyiZhi=new Button{Content="上一页"};var next=new Button{Content="下一页"};var counter=Text("");
        nav.Children.Add(shangyiZhi);nav.Children.Add(counter);nav.Children.Add(next);mianban.Children.Add(nav);
        void Draw()
        {
            liebiao.Children.Clear();
            foreach(var (index,zhiJi) in fenzuJi.Skip(page*daxiao).Take(daxiao))
            {
                var leibie=index.Injected?"Injected":"Regular";
                string Field(string k)=>zhiJi.TryGetValue(k,out var v)?(v.Length==0?"（空）":v):"未记录";
                var biaoti=Text($"{(index.Injected?"注入":"常规")} · 记录 {index.Slot}{(index.Ext?" (.Ext)":"")} · 位次 {Field("Rank")}",true);
                var tongdao=Text("通道："+Field("Channel"));var sampling=Text("采样时间："+Field("SamplingTime"));
                var cell=PinId(new StackPanel{Spacing=2},"Stm32AdcRecord-"+instance+"-"+leibie+"-"+index.Slot+(index.Ext?"-Ext":""));
                cell.Children.Add(biaoti);cell.Children.Add(tongdao);cell.Children.Add(sampling);
                liebiao.Children.Add(new Border{Padding=new Thickness(6,4),Background=Ui.Subtle,Child=cell});
            }
            int pages=(fenzuJi.Length+daxiao-1)/daxiao;counter.Text=$"{page+1} / {pages}";
            shangyiZhi.IsEnabled=page>0;next.IsEnabled=page+1<pages;
        }
        shangyiZhi.Click+=(_,_)=>{if(page>0){page--;Draw();}};
        next.Click+=(_,_)=>{if((page+1)*daxiao<fenzuJi.Length){page++;Draw();}};
        Draw();return mianban;
    }
}
