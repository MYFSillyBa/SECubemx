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
        double width=Math.Max(1,workArea.Width/scaling-28);
        double height=Math.Max(1,workArea.Height/scaling-60);
        window.MaxWidth=width;window.MaxHeight=Math.Min(760,height);
        window.Width=Math.Min(preferredWidth,width);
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
        var row=new WrapPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var c in controls){c.Margin=new Thickness(4,2);row.Children.Add(c);}
        return row;
    }
    internal static Control Compose(Control body,Control actions,Control? safety=null)
    {
        var shell=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=8,Margin=new Thickness(16,14,16,12)};
        var scroller=new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        AutomationProperties.SetAutomationId(scroller,"UpdateBodyScroll");
        var footer=new StackPanel{Spacing=6};
        AutomationProperties.SetAutomationId(footer,"UpdateFooter");
        footer.Children.Add(new Border{Height=1,Background=Ui.Edge});
        if(safety!=null)footer.Children.Add(safety);
        footer.Children.Add(actions);Grid.SetRow(footer,1);shell.Children.Add(scroller);shell.Children.Add(footer);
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
        using var reader=new StringReader(notes??"");
        string? line;bool fenced=false;
        while((line=reader.ReadLine())!=null)
        {
            var value=line.Trim();
            if(value.StartsWith("```",StringComparison.Ordinal)||value.StartsWith("~~~",StringComparison.Ordinal)){fenced=!fenced;continue;}
            if(fenced||value.Length==0||value.StartsWith('#')||value=="---"||value.StartsWith("<!--",StringComparison.Ordinal))continue;
            bool bullet=Regex.IsMatch(value,@"^([-+*]\s+|\d+[.)]\s+)");
            value=Regex.Replace(value,@"^([-+*]\s+|\d+[.)]\s+|>\s*)","");
            if(value.Length>2048)value=value[..2048];
            value=Regex.Replace(value,@"!?\[([^\]]+)\]\([^)]*\)","$1")
                .Replace("**","").Replace("__","").Replace("~~","").Replace("`","").Trim();
            value=Regex.Replace(value,@"<[^>]*>","");
            if(value.StartsWith("[ ] ",StringComparison.Ordinal)||value.StartsWith("[x] ",StringComparison.OrdinalIgnoreCase))value=value[4..];
            if(value.Length==0)continue;
            var target=bullet?bullets:paragraphs;
            if(target.Count<5)
            {
                var info=new System.Globalization.StringInfo(value);
                target.Add(info.LengthInTextElements>132?info.SubstringByTextElements(0,132)+"…":value);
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
        b.Children.Add(head);var rows=new StackPanel{Spacing=5};
        AutomationProperties.SetAutomationId(rows,"UpdateNotesSummary");
        foreach(var entry in Extract(notes))
        {
            var row=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=7};
            var mark=new TextBlock{Text="•",Foreground=Ui.Accent,FontSize=13};
            var text=new TextBlock{Text=entry,TextWrapping=TextWrapping.Wrap,Foreground=Ui.Ink,FontSize=12.5};
            Grid.SetColumn(text,1);row.Children.Add(mark);row.Children.Add(text);rows.Children.Add(row);
        }
        b.Children.Add(rows);
        var link=new Button{Content="查看完整发布说明 ↗",Foreground=Ui.Accent,Background=Brushes.Transparent,
            HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(2,4),FontSize=12.5};
        AutomationProperties.SetAutomationId(link,"UpdateFullNotes");
        AutomationProperties.SetName(link,"查看完整发布说明");
        string url=OfficialReleaseUrl(tag);ToolTip.SetTip(link,url);
        var feedback=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Ui.Muted,IsVisible=false};
        link.Click+=(_,_)=>{try{Ui.OpenUrl(url);}catch(Exception){feedback.Text="无法打开浏览器。发布地址："+url;feedback.IsVisible=true;}};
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
        var content=new StackPanel{Spacing=10};
        content.Children.Add(new TextBlock{Text=heading,FontSize=20,FontWeight=FontWeight.SemiBold,
            Foreground=Ui.Ink,TextWrapping=TextWrapping.Wrap});
        if(completed)content.Children.Add(UpdateReleaseSummary.SummaryCard(body,tag));
        else content.Children.Add(new TextBlock{Text=body,FontSize=12.5,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap});
        var close=new Button{Content="确定",Background=Ui.Accent,Foreground=Brushes.White,Padding=new Thickness(16,7),
            CornerRadius=new CornerRadius(8),FontWeight=FontWeight.SemiBold,IsDefault=true,IsCancel=true};
        AutomationProperties.SetAutomationId(close,"UpdateComplete");close.Click+=(_,_)=>Close();
        Content=UpdateWindowLayout.Compose(content,UpdateWindowLayout.Actions(close));
    }
    public Task ShowForOwnerAsync(Window owner)
    {
        UpdateWindowLayout.Attach(this,owner);return ShowDialog(owner);
    }
}
