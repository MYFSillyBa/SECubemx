using ESP32CubeMX.Core;

internal static class ImportResolveChecks
{
    public static int Run(Stm32OfficialDatabase db)
    {
        var d=db.LoadDevice(db.Entries.Single(e=>e.ReferenceName=="STM32F407VGTx"));
        const string start="Mcu.UserName=STM32F407VGTx\nPA0.GPIO_Label=KEEP\n";
        var resolve=new Stm32OfficialAction(Stm32OfficialActionKind.ClockResolve);
        string Resolve(string text)=>Stm32NativeClock.ApplyAction(db,d,text,resolve);
        string Source(string source,string state)=>start+"RCC.SYSCLKSource=RCC_SYSCLKSOURCE_"+source+"\nRCC.HSEState=RCC_HSE_"+state+"\nRCC.HSE_VALUE=8000000\nRCC.IPParameters=SYSCLKSource,HSEState,HSE_VALUE\n";
        void Reject(string text,string name,string expected){
            try{Resolve(text);}catch(InvalidDataException e) when(e.Message.Contains(expected,StringComparison.OrdinalIgnoreCase)){Console.WriteLine("PASS refuse "+name);return;}
            throw new InvalidDataException("Incorrectly accepted "+name);
        }
        void Valid(string text,string name,decimal hz){
            var result=Resolve(text);
            if(!result.Contains("PA0.GPIO_Label=KEEP")||Stm32NativeClock.InspectFields(db,d,result).GetValueOrDefault("SYSCLKFreq_VALUE")!=hz)
                throw new InvalidDataException("Mismatch on "+name);
            Console.WriteLine("PASS resolve "+name);
        }
        Valid(Source("HSI","OFF"),"unused HSE OFF",16000000);
        Valid(Source("HSE","ON"),"selected HSE ON",8000000);
        Valid(Source("HSE","BYPASS"),"selected HSE BYPASS",8000000);
        var invalid=Source("HSE","OFF");
        Reject(invalid,"selected HSE OFF","HSE_VALUE");
        Reject(start+"RCC.UnsupportedClockFreq_Value=314159\n","unknown imported frequency","UnsupportedClockFreq_Value");
        // Two real selector forms plus a cached result deliberately inconsistent with both.
        // Do not derive the oscillator by guessing from the saved output frequency.
        string Aliases(string parameters,string selectors)=>start+"RCC.PLLM=8\nRCC.PLLN=144\nRCC.PLLP=RCC_PLLP_DIV6\nRCC.PLLQ=3\nRCC.SYSCLKSource=RCC_SYSCLKSOURCE_PLLCLK\nRCC.HSI_VALUE=16000000\nRCC.HSE_VALUE=8000000\nRCC.SYSCLKFreq_VALUE=33000000\nRCC.IPParameters=PLLM,PLLN,PLLP,PLLQ,SYSCLKSource,HSE_VALUE,HSI_VALUE,SYSCLKFreq_VALUE,"+parameters+"\n"+selectors;
        void CheckAliases(string label,string fields,string selectors,decimal clk){
            var values=Stm32NativeClock.InspectFields(db,d,Aliases(fields,selectors));
            if(values.GetValueOrDefault("SYSCLKFreq_VALUE")!=clk||values.GetValueOrDefault("VCOOutputFreq_Value")!=6*clk)
                throw new InvalidDataException("PLL mux precedence: "+label);
            Console.WriteLine("PASS "+label);
        }
        CheckAliases("listed virtual HSE ignores stale HAL .Ext HSI","PLLSourceVirtual","RCC.PLLSource.Ext=RCC_PLLSOURCE_HSI\nRCC.PLLSourceVirtual=RCC_PLLSOURCE_HSE\n",24000000);
        CheckAliases("listed virtual HSI ignores stale HAL .Ext HSE","PLLSourceVirtual","RCC.PLLSource.Ext=RCC_PLLSOURCE_HSE\nRCC.PLLSourceVirtual=RCC_PLLSOURCE_HSI\n",48000000);
        CheckAliases("active real HAL HSE","PLLSource","RCC.PLLSource=RCC_PLLSOURCE_HSE\nRCC.PLLSource.Ext=RCC_PLLSOURCE_HSI\n",24000000);
        return 0;
    }
}