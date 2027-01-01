using Avalonia.Controls;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32Hal2DeviceWindow
{
    private void scgpiobjq(StackPanel panel,string position)
    {
        if(config==null)return;
        var was=config.GetGpio(position);
        var moshi=Id(new ComboBox{ItemsSource=new[]{"输入","推挽输出"},SelectedIndex=was?.Mode switch{"Input"=>0,"OutputPushPull"=>1,_=>-1},PlaceholderText="选择输入或推挽输出"},"Hal2GpioMode");
        var shangxialaPeizhi=Id(new ComboBox{ItemsSource=new[]{"无上下拉","上拉","下拉"},SelectedIndex=was?.Pull switch{"None"=>0,"Up"=>1,"Down"=>2,_=>-1},PlaceholderText="选择上下拉"},"Hal2GpioPull");
        var level=Id(new ComboBox{ItemsSource=new[]{"初始低电平","初始高电平"},SelectedIndex=was?.InitialHigh is bool h?(h?1:0):-1,PlaceholderText="选择输出初始电平"},"Hal2GpioLevel");
        var speed=Text("输出速度：低速（本配置支持的档位）");
        var apply=Id(new Button{Content="应用 GPIO 属性"},"Hal2ApplyGpio");
        var summary=was==null?"尚未设置电气属性":(was.Mode=="Input"?"输入":"推挽输出")+" · "+(was.Pull=="Up"?"上拉":was.Pull=="Down"?"下拉":"无上下拉")+
            (was.InitialHigh is bool v?(v?" · 初始高电平":" · 初始低电平"):"");
        panel.Children.Add(Id(Text("GPIO 参数："+summary),"Hal2GpioSummary"));panel.Children.Add(moshi);panel.Children.Add(shangxialaPeizhi);panel.Children.Add(level);panel.Children.Add(speed);panel.Children.Add(apply);
        void Refresh()
        {
            level.IsVisible=speed.IsVisible=moshi.SelectedIndex==1;
            apply.IsEnabled=moshi.SelectedIndex>=0&&shangxialaPeizhi.SelectedIndex>=0&&(moshi.SelectedIndex!=1||level.SelectedIndex>=0);
        }
        moshi.SelectionChanged+=(_,_)=>Refresh();shangxialaPeizhi.SelectionChanged+=(_,_)=>Refresh();level.SelectionChanged+=(_,_)=>Refresh();Refresh();
        apply.Click+=(_,_)=>{
            var shezhi=new Stm32Hal2GpioSettings(moshi.SelectedIndex==0?"Input":"OutputPushPull",shangxialaPeizhi.SelectedIndex switch{0=>"None",1=>"Up",2=>"Down",_=>throw new InvalidOperationException()},moshi.SelectedIndex==1?(level.SelectedIndex==1):null);
            Change(()=>{if(Equals(config.GetGpio(position),shezhi))return false;config.SetGpio(position,shezhi);return true;},"已应用 GPIO 电气属性。");
        };
    }
}