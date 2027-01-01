using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ESP32CubeMX.Core;

public sealed record AiConnectionSettings(string Endpoint="https://api.openai.com/v1",string Model="",string ApiKey="")
{
    public Uri CompletionUri()
    {
        if(!Uri.TryCreate(Endpoint.Trim(),UriKind.Absolute,out var ziyuanBiaoshifu)||ziyuanBiaoshifu.Scheme is not ("http" or "https")||ziyuanBiaoshifu.UserInfo.Length>0||ziyuanBiaoshifu.Query.Length>0||ziyuanBiaoshifu.Fragment.Length>0)
            throw new ArgumentException("请输入有效的 HTTP/HTTPS OpenAI 兼容 API 地址。");
        string duandian=ziyuanBiaoshifu.AbsoluteUri.TrimEnd('/');
        return new Uri(duandian.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase)?duandian:duandian+"/chat/completions");
    }

    public Uri ModelsUri()
    {
        string completion=CompletionUri().AbsoluteUri;
        return new Uri(completion[..^"/chat/completions".Length]+"/models");
    }

    public bool IsConfigured=>!string.IsNullOrWhiteSpace(Model)&&Uri.TryCreate(Endpoint,UriKind.Absolute,out var ziyuanBiaoshifu)&&ziyuanBiaoshifu.Scheme is "http" or "https"&&ziyuanBiaoshifu.UserInfo.Length==0&&ziyuanBiaoshifu.Query.Length==0&&ziyuanBiaoshifu.Fragment.Length==0;
    public void Validate(){_ = CompletionUri();if(string.IsNullOrWhiteSpace(Model))throw new ArgumentException("请填写支持工具调用的模型名称。");}
}

public static class AiSettingsStore
{
    private static readonly byte[] Entropy=Encoding.UTF8.GetBytes("ESP32CubeMX.AI.Settings.v1");
    private sealed record SavedSettings(string Endpoint,string Model,string EncryptedKey);
    private static string SettingsPath=>ProductIdentity.AiSettingsFile;

    public static AiConnectionSettings Load()
    {
        try
        {
            if(!File.Exists(SettingsPath))return new();
            var yicunchuZhi=JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(SettingsPath),ProjectStore.Json);
            if(yicunchuZhi is null)return new();
            string jian="";
            if(OperatingSystem.IsWindows()&&!string.IsNullOrEmpty(yicunchuZhi.EncryptedKey))
            {
                try
                {
                    byte[] clear=ProtectedData.Unprotect(Convert.FromBase64String(yicunchuZhi.EncryptedKey),Entropy,DataProtectionScope.CurrentUser);
                    try{jian=Encoding.UTF8.GetString(clear);}
                    finally{CryptographicOperations.ZeroMemory(clear);}
                }
                catch(CryptographicException){}
                catch(FormatException){}
            }
            return new(yicunchuZhi.Endpoint??"",yicunchuZhi.Model??"",jian);
        }
        catch(IOException){return new();}
        catch(UnauthorizedAccessException){return new();}
        catch(JsonException){return new();}
    }

    public static void Save(AiConnectionSettings settings)
    {
        settings.Validate();
        string encrypted="";
        if(settings.ApiKey.Length>0)
        {
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("当前平台不支持本机密钥加密存储。");
            byte[] clear=Encoding.UTF8.GetBytes(settings.ApiKey);
            try{encrypted=Convert.ToBase64String(ProtectedData.Protect(clear,Entropy,DataProtectionScope.CurrentUser));}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        ProjectStore.WriteAtomically(SettingsPath,JsonSerializer.Serialize(new SavedSettings(settings.Endpoint.Trim(),settings.Model.Trim(),encrypted),ProjectStore.Json));
    }
}

public sealed record AiTokenUsage(long InputTokens,long? CachedTokens,long OutputTokens)
{
    public double? CacheRate => CachedTokens.HasValue&&InputTokens>0?100.0*CachedTokens.Value/InputTokens:null;

    public static AiTokenUsage Read(JsonElement response)
    {
        static long? Number(JsonElement obj,string name)=>obj.ValueKind==JsonValueKind.Object&&obj.TryGetProperty(name,out var zhi)&&zhi.TryGetInt64(out long n)&&n>=0?n:null;
        if(!response.TryGetProperty("usage",out var shiyongLiang)||shiyongLiang.ValueKind!=JsonValueKind.Object)return new(0,null,0);
        long? shuru=Number(shiyongLiang,"prompt_tokens")??Number(shiyongLiang,"input_tokens");
        long? cached=Number(shiyongLiang,"prompt_cache_hit_tokens");
        if(shiyongLiang.TryGetProperty("prompt_tokens_details",out var details))cached??=Number(details,"cached_tokens");
        if(shiyongLiang.TryGetProperty("input_tokens_details",out var shuruXiangxixinxi))cached??=Number(shuruXiangxixinxi,"cached_tokens");
        if(shuru is null&&cached.HasValue&&Number(shiyongLiang,"prompt_cache_miss_tokens") is long miss)shuru=cached.Value+miss;
        if(shuru is null||cached>shuru)cached=null;
        return new(shuru??0,cached,Number(shiyongLiang,"completion_tokens")??Number(shiyongLiang,"output_tokens")??0);
    }
}

public sealed class AiUsageCounter
{
    public long InputTokens { get; private set; }
    public long OutputTokens { get; private set; }
    public long CacheMeasuredInput { get; private set; }
    public long CachedTokens { get; private set; }
    public int Requests { get; private set; }
    public int MeasuredRequests { get; private set; }
    public AiTokenUsage? Last { get; private set; }
    public double? CacheRate=>CacheMeasuredInput>0?100.0*CachedTokens/CacheMeasuredInput:null;
    public void Add(AiTokenUsage usage)
    {
        Requests++;Last=usage;InputTokens+=usage.InputTokens;OutputTokens+=usage.OutputTokens;
        if(usage.CachedTokens is long cached){MeasuredRequests++;CacheMeasuredInput+=usage.InputTokens;CachedTokens+=cached;}
    }
}

public sealed record AiToolCall(string Id,string Name,string Arguments);
public sealed record AiReply(JsonObject Message,IReadOnlyList<AiToolCall> Calls,AiTokenUsage Usage,string FinishReason);

public sealed class AiApiClient : IDisposable
{
    private readonly AiConnectionSettings settings;
    private readonly HttpClient client;

    public AiApiClient(AiConnectionSettings settings,HttpMessageHandler? handler=null)
    {
        _=settings.CompletionUri();this.settings=settings;
        client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=8*1024*1024};
        if(settings.ApiKey.Length>0)client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",settings.ApiKey.Trim());
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ESP32CubeMX-AI/1.0");
    }

    public async Task<AiReply> CompleteAsync(IReadOnlyList<JsonObject> messages,JsonArray? tools,CancellationToken token=default)
    {
        settings.Validate();
        var zaihe=new JsonObject{{"model",settings.Model.Trim()},{"messages",new JsonArray(messages.Select(message=>message.DeepClone()).ToArray())},{"stream",false}};
        if(tools is {Count:>0}){zaihe["tools"]=tools.DeepClone();zaihe["tool_choice"]="auto";}
        using var xiangying=await client.PostAsJsonAsync(settings.CompletionUri(),zaihe,cancellationToken:token);
        string yuanshiZhi=await ybdqxy(xiangying,token);
        using var jsonShuju=JsonDocument.Parse(yuanshiZhi);
        var gen=jsonShuju.RootElement;
        if(!gen.TryGetProperty("choices",out var xuanzeXiangJi)||xuanzeXiangJi.ValueKind!=JsonValueKind.Array||xuanzeXiangJi.GetArrayLength()==0||!xuanzeXiangJi[0].TryGetProperty("message",out var huifu))throw new InvalidDataException("AI 服务未返回有效 Chat Completions 消息。");
        var xiaoxiJiedian=new JsonObject{{"role","assistant"},{"content",huifu.TryGetProperty("content",out var neirong)&&neirong.ValueKind==JsonValueKind.String?neirong.GetString():null}};
        if(huifu.TryGetProperty("reasoning_content",out var reasoning)&&reasoning.ValueKind==JsonValueKind.String)xiaoxiJiedian["reasoning_content"]=reasoning.GetString();
        var calls=new List<AiToolCall>();
        if(huifu.TryGetProperty("tool_calls",out var toolCalls)&&toolCalls.ValueKind==JsonValueKind.Array)
        {
            foreach(var diaoyong in toolCalls.EnumerateArray())
            {
                if(diaoyong.GetProperty("type").GetString()!="function")throw new InvalidDataException("AI 返回了不支持的工具调用类型。");
                var gongneng=diaoyong.GetProperty("function");
                calls.Add(new(diaoyong.GetProperty("id").GetString()??throw new InvalidDataException("工具调用缺少 ID。"),gongneng.GetProperty("name").GetString()??"",gongneng.GetProperty("arguments").GetString()??"{}"));
            }
            if(calls.Count>0)xiaoxiJiedian["tool_calls"]=JsonNode.Parse(toolCalls.GetRawText());
        }
        string finish=xuanzeXiangJi[0].TryGetProperty("finish_reason",out var yuanyin)&&yuanyin.ValueKind==JsonValueKind.String?yuanyin.GetString()??"": "";
        return new(xiaoxiJiedian,calls,AiTokenUsage.Read(gen),finish);
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken token=default)
    {
        using var xiangying=await client.GetAsync(settings.ModelsUri(),token);
        string yuanshiZhi=await ybdqxy(xiangying,token);
        using var jsonShuju=JsonDocument.Parse(yuanshiZhi);
        if(!jsonShuju.RootElement.TryGetProperty("data",out var models)||models.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("AI 服务没有返回有效的模型列表。");
        return models.EnumerateArray().Where(m=>m.ValueKind==JsonValueKind.Object&&m.TryGetProperty("id",out var biaoshi)&&biaoshi.ValueKind==JsonValueKind.String)
            .Select(m=>m.GetProperty("id").GetString()!).Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<string> ybdqxy(HttpResponseMessage response,CancellationToken token)
    {
        string yuanshiZhi=await response.Content.ReadAsStringAsync(token);
        if(response.IsSuccessStatusCode)return yuanshiZhi;
        string xiangqing="";
        try{using var wendang=JsonDocument.Parse(yuanshiZhi);if(wendang.RootElement.TryGetProperty("error",out var cuowu)&&cuowu.ValueKind==JsonValueKind.Object&&cuowu.TryGetProperty("message",out var xiaoxi)&&xiaoxi.ValueKind==JsonValueKind.String)xiangqing=xiaoxi.GetString()??"";}catch(JsonException){}
        if(settings.ApiKey.Trim().Length>0)xiangqing=xiangqing.Replace(settings.ApiKey.Trim(),"[已隐藏密钥]",StringComparison.Ordinal);
        throw new HttpRequestException($"AI 服务返回 HTTP {(int)response.StatusCode}。"+(xiangqing.Length>0?" "+xiangqing[..Math.Min(xiangqing.Length,400)]:""));
    }

    public async Task<bool> TestToolSupportAsync(CancellationToken token=default)
    {
        var tool=JsonNode.Parse("""[{"type":"function","function":{"name":"connection_probe","description":"Verify this tool-capable connection","parameters":{"type":"object","properties":{},"additionalProperties":false}}}]""")!.AsArray();
        var huifu=await CompleteAsync([new JsonObject{{"role","user"},{"content","请调用 connection_probe 工具验证连接，不要输出其他内容。"}}],tool,token);
        return huifu.Calls.Any(call=>call.Name=="connection_probe");
    }

    public void Dispose()=>client.Dispose();
}
