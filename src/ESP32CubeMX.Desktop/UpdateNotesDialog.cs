using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using ESP32CubeMX.Updater;

namespace ESP32CubeMX.Desktop;

/// <summary>Constrain all updater-owned windows before ShowDialog, in logical units.
/// Reserve non-client/titlebar and taskbar space; scale again on monitor/DPI changes.</summary>
internal static class UpdateWindowLayout
{
    internal static void LimitToWorkArea(Window window,PixelSize workArea,double scaling,double preferredWidth=600)
    {
        if(!double.IsFinite(scaling)||scaling<=0)scaling=1;
        double kuandu=Math.Max(1,workArea.Width/scaling-28);
        double gaodu=Math.Max(1,workArea.Height/scaling-60);
        window.MaxWidth=kuandu;window.MaxHeight=Math.Min(760,gaodu);
        window.Width=Math.Min(preferredWidth,kuandu);
    }
    internal static void Attach(Window window,Window? owner,double preferredWidth=600)
    {
        void Apply(Window reference)
        {
            var screen=reference.Screens.ScreenFromWindow(reference)??reference.Screens.Primary;
            if(screen is null){LimitToWorkArea(window,new PixelSize(1024,768),1,preferredWidth);return;}
            LimitToWorkArea(window,screen.WorkingArea.Size,screen.Scaling,preferredWidth);
        }
        Apply(owner??window);
        window.Opened+=(_,_)=>Apply(window);
        window.PositionChanged+=(_,_)=>{if(window.IsVisible)Apply(window);};
        window.ScalingChanged+=(_,_)=>{if(window.IsVisible)Apply(window);};
    }
    internal static WrapPanel Actions(params Control[] controls)
    {
        var hang=new WrapPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var c in controls){c.Margin=new Thickness(4,2);hang.Children.Add(c);}
        return hang;
    }
    internal static Control Compose(Control body,Control actions,Control? safety=null)
    {
        var shell=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=8,Margin=new Thickness(16,14,16,12)};
        var scroller=new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        AutomationProperties.SetAutomationId(scroller,"UpdateBodyScroll");
        var dibu=new StackPanel{Spacing=6};
        AutomationProperties.SetAutomationId(dibu,"UpdateFooter");
        dibu.Children.Add(new Border{Height=1,Background=Ui.Edge});
        if(safety!=null)dibu.Children.Add(safety);
        dibu.Children.Add(actions);Grid.SetRow(dibu,1);shell.Children.Add(scroller);shell.Children.Add(dibu);
        return shell;
    }
}

internal static class UpdateReleaseSummary
{
    // Release notes are data, not script or link instructions. Render only compact
    // plain-text summaries in this window; full notes open a fixed repository URL.
    internal static string[] Extract(string? notes)
    {
        var bullets=new List<string>(5);var paragraphs=new List<string>(5);
        using var duquqi=new StringReader(notes??"");
        string? hangWenben;bool fenced=false;
        while((hangWenben=duquqi.ReadLine())!=null)
        {
            var zhi=hangWenben.Trim();
            if(zhi.StartsWith("```",StringComparison.Ordinal)||zhi.StartsWith("~~~",StringComparison.Ordinal)){fenced=!fenced;continue;}
            if(fenced||zhi.Length==0||zhi.StartsWith('#')||zhi=="---"||zhi.StartsWith("<!--",StringComparison.Ordinal))continue;
            bool bullet=Regex.IsMatch(zhi,@"^([-+*]\s+|\d+[.)]\s+)");
            zhi=Regex.Replace(zhi,@"^([-+*]\s+|\d+[.)]\s+|>\s*)","");
            if(zhi.Length>2048)zhi=zhi[..2048];
            zhi=Regex.Replace(zhi,@"!?\[([^\]]+)\]\([^)]*\)","$1")
                .Replace("**","").Replace("__","").Replace("~~","").Replace("`","").Trim();
            zhi=Regex.Replace(zhi,@"<[^>]*>","");
            if(zhi.StartsWith("[ ] ",StringComparison.Ordinal)||zhi.StartsWith("[x] ",StringComparison.OrdinalIgnoreCase))zhi=zhi[4..];
            if(zhi.Length==0)continue;
            var mubiao=bullet?bullets:paragraphs;
            if(mubiao.Count<5)
            {
                var xinxi=new System.Globalization.StringInfo(zhi);
                mubiao.Add(xinxi.LengthInTextElements>132?xinxi.SubstringByTextElements(0,132)+"…":zhi);
            }
            if(bullets.Count==5)break;
        }
        if(bullets.Count>0){foreach(var p in paragraphs.Take(5-bullets.Count))bullets.Add(p);return bullets.Take(5).ToArray();}
        return paragraphs.Count==0?["该版本暂无详细说明。"]:paragraphs.ToArray();
    }
    internal static string OfficialReleaseUrl(string? tag)=>UpdateManager.GitHub+"/releases"+
        (!string.IsNullOrEmpty(tag)&&Regex.IsMatch(tag,@"\A[vV]?\d+\.\d+\.\d+\z")?"/tag/"+Uri.EscapeDataString(tag):"");
    internal static Control SummaryCard(string? notes,string? tag)
    {
        var b=new StackPanel{Spacing=7};
        var head=new TextBlock{Text="本次更新要点",FontSize=14,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink};
        b.Children.Add(head);var hangJi=new StackPanel{Spacing=5};
        AutomationProperties.SetAutomationId(hangJi,"UpdateNotesSummary");
        foreach(var tiaomu in Extract(notes))
        {
            var hang=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=7};
            var biaoji=new TextBlock{Text="•",Foreground=Ui.Accent,FontSize=13};
            var wenben=new TextBlock{Text=tiaomu,TextWrapping=TextWrapping.Wrap,Foreground=Ui.Ink,FontSize=12.5};
            Grid.SetColumn(wenben,1);hang.Children.Add(biaoji);hang.Children.Add(wenben);hangJi.Children.Add(hang);
        }
        b.Children.Add(hangJi);
        var link=new Button{Content="查看完整发布说明 ↗",Foreground=Ui.Accent,Background=Brushes.Transparent,
            HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(2,4),FontSize=12.5};
        AutomationProperties.SetAutomationId(link,"UpdateFullNotes");
        AutomationProperties.SetName(link,"查看完整发布说明");
        string dizhiLianjie=OfficialReleaseUrl(tag);ToolTip.SetTip(link,dizhiLianjie);
        var feedback=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Ui.Muted,IsVisible=false};
        link.Click+=(_,_)=>{try{Ui.OpenUrl(dizhiLianjie);}catch(Exception){feedback.Text="无法打开浏览器。发布地址："+dizhiLianjie;feedback.IsVisible=true;}};
        b.Children.Add(link);b.Children.Add(feedback);
        return new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(12,10),Child=b};
    }
}

internal sealed class UpdateNotesDialog:Window
{
    public UpdateNotesDialog(string title,string heading,string body,string? tag,bool completed)
    {
        Title=title;Icon=Ui.AppIcon;Width=600;SizeToContent=SizeToContent.Height;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;CanResize=false;ShowInTaskbar=false;
        Background=Ui.Panel;Foreground=Ui.Ink;FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        var neirong=new StackPanel{Spacing=10};
        neirong.Children.Add(new TextBlock{Text=heading,FontSize=20,FontWeight=FontWeight.SemiBold,
            Foreground=Ui.Ink,TextWrapping=TextWrapping.Wrap});
        if(completed)neirong.Children.Add(UpdateReleaseSummary.SummaryCard(body,tag));
        else neirong.Children.Add(new TextBlock{Text=body,FontSize=12.5,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap});
        var close=new Button{Content="确定",Background=Ui.Accent,Foreground=Brushes.White,Padding=new Thickness(16,7),
            CornerRadius=new CornerRadius(8),FontWeight=FontWeight.SemiBold,IsDefault=true,IsCancel=true};
        AutomationProperties.SetAutomationId(close,"UpdateComplete");close.Click+=(_,_)=>Close();
        Content=UpdateWindowLayout.Compose(neirong,UpdateWindowLayout.Actions(close));
    }
    public Task ShowForOwnerAsync(Window owner)
    {
        UpdateWindowLayout.Attach(this,owner);return ShowDialog(owner);
    }
}
