using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private GongchengXuanxiang? guanliCaogao;
    private sealed record GongchengXuanxiang(string Mingcheng,string Gongjulian,string Bianyiqi,string GujianBao,bool Chaifen,string Fuzhi)
    {
        internal static GongchengXuanxiang Cong(Stm32OfficialProject gongcheng)=>new(gongcheng.Name,gongcheng.Toolchain,
            gongcheng.Compiler,gongcheng.FirmwarePath,gongcheng.SplitPeripheralFiles,gongcheng.LibraryCopyMode);
        internal List<string> Bianhua(GongchengXuanxiang yuan)
        {
            var bianhua=new List<string>();
            void bj(string biaoqian,string yuanlai,string xianzai){if(yuanlai!=xianzai)bianhua.Add($"{biaoqian}：{(yuanlai.Length==0?"（空）":yuanlai)} → {(xianzai.Length==0?"（空）":xianzai)}");}
            bj("工程名",yuan.Mingcheng,Mingcheng);bj("工具链",yuan.Gongjulian,Gongjulian);bj("编译器",yuan.Bianyiqi,Bianyiqi);
            bj("固件包",yuan.GujianBao,GujianBao);bj("外设文件",yuan.Chaifen?"拆分":"集中",Chaifen?"拆分":"集中");bj("库复制",yuan.Fuzhi,Fuzhi);
            return bianhua;
        }
        internal string Scyl()
        {
            var rukou=Gongjulian=="CMake"?"CMakeLists.txt":"Keil .uvprojx";
            var daima=Chaifen?"外设初始化按文件拆分":"外设初始化集中在 main.c";
            var yilaiku=Fuzhi switch {"copy all"=>"复制完整 HAL/CMSIS 库","copy only"=>"复制所需库文件",_=>"引用本机固件包；迁移时需要相同依赖"};
            return $"生成计划：{rukou} · {daima} · {yilaiku}。最终以工程校验和生成结果为准。";
        }
        internal string? Scyy(string xinghao)
        {
            if(string.IsNullOrWhiteSpace(Mingcheng))return "请填写工程名。";
            if(!Stm32NativeProjectGenerator.SupportedReferenceNames.Contains(xinghao,StringComparer.OrdinalIgnoreCase))return $"可以保存此配置；{xinghao} 暂无原生代码生成支持。";
            if(Gongjulian is not ("CMake" or "MDK-ARM"))return $"可以保存 {Gongjulian} 配置，但当前不能生成该工具链工程。不会自动更改工具链。";
            if(Gongjulian=="CMake"&&!string.Equals(Bianyiqi,"GCC",StringComparison.OrdinalIgnoreCase))return $"可以保存 {Bianyiqi} 配置，但原生 CMake 生成目前仅支持 GCC。";
            if(Fuzhi is not ("copy all" or "copy only" or "copy as reference"))return $"可以保留导入值 {Fuzhi}；生成前请选择支持的库复制模式。";
            return null;
        }
    }

    private bool yyszcg()
    {
        if(guanliCaogao is not {} caogao)return true;
        if(!IsVerified||string.IsNullOrWhiteSpace(caogao.Mingcheng)){szzt("请填写工程名，并确认当前工程可编辑。");return false;}
        guanliCaogao=null;
        try
        {
            if(bjgc(gongcheng=>Stm32OfficialProjectStore.ApplyProjectManagement(gongcheng,caogao.Mingcheng,
                caogao.Gongjulian,caogao.Bianyiqi,caogao.GujianBao,caogao.Chaifen,caogao.Fuzhi)))return true;
        }
        catch { guanliCaogao=caogao;throw; }
        guanliCaogao=caogao;return false;
    }

    private bool yxsc()
    {
        if(project is null||device is null)return false;
        var yuanyin=(guanliCaogao??GongchengXuanxiang.Cong(project)).Scyy(device.Entry.ReferenceName);
        if(yuanyin is null)return true;
        lastErrors=[yuanyin];lastLog=yuanyin;szzt(yuanyin);return false;
    }
}
