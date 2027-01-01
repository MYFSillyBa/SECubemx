using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Updater;

public enum UpdateCheckFailureKind { TemporaryUnavailable, InvalidMetadata }
public sealed class UpdateCheckException : IOException
{
    public UpdateCheckFailureKind Kind { get; }
    public DateTimeOffset? RetryAfterUtc { get; }
    public UpdateCheckException(UpdateCheckFailureKind kind,string message,DateTimeOffset? retryAfterUtc=null):base(message)
    {
        Kind=kind;RetryAfterUtc=retryAfterUtc;
    }
}

public sealed partial class UpdateManager
{
    // A separately published official static file, not a GitHub REST endpoint.
    // No access token, no alternate projects or arbitrary manifest-supplied URLs.
    public const string GitHubManifestUrl="https://raw.githubusercontent.com/MYFSillyBa/SECubemx/main/updates/github-latest.json";
    private const string GitHubApiUrl="https://api.github.com/repos/MYFSillyBa/SECubemx/releases/latest";
    private const string MirrorManifestUrl=Gitee+"/raw/main/updates/latest.json";
    private static readonly TimeSpan NormalAutomaticInterval=TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ManualCacheInterval=TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SourceCooldown=TimeSpan.FromMinutes(5);
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim checkGate=new(1,1);
    private CheckState checkState;
    private sealed class CheckState
    {
        public DateTimeOffset NextAutomaticUtc { get; set; }
        public int ConsecutiveFailures { get; set; }
        public DateTimeOffset ApiNotBeforeUtc { get; set; }
        public DateTimeOffset StaticNotBeforeUtc { get; set; }
        public DateTimeOffset MirrorNotBeforeUtc { get; set; }
    }
    private string CheckStatePath=>Path.Combine(home,"check-state.json");
    private DateTimeOffset Now=>clock.GetUtcNow();
    public bool AutomaticCheckDue=>StartupCheckEnabled&&Now>=checkState.NextAutomaticUtc;
    private ReleaseUpdate? recentRelease;
    private UpdateCheckException? recentFailure;
    private List<UpdateCheckProgress> recentProgress=[];
    private DateTimeOffset recentUntil;
    private sealed record SourceResult(ReleaseUpdate? Release,UpdateCheckFailureKind? Failure=null,DateTimeOffset? RetryAfterUtc=null,bool Cached=false)
    {
        public bool Failed=>Release is null;
    }
    private sealed record ManifestCache(ReleaseUpdate Release,EntityTagHeaderValue? ETag);
    private ManifestCache? staticCache,mirrorCache;
    private DateTimeOffset mirrorCacheUntil;

    private CheckState LoadCheckState()
    {
        try{return File.Exists(CheckStatePath)?JsonSerializer.Deserialize<CheckState>(File.ReadAllText(CheckStatePath))??new():new();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return new();}
    }
    private static DateTimeOffset Later(DateTimeOffset a,DateTimeOffset b)=>a>=b?a:b;
    private void MergeRetryDeadlines(CheckState disk)
    {
        checkState.ApiNotBeforeUtc=Later(checkState.ApiNotBeforeUtc,disk.ApiNotBeforeUtc);
        checkState.StaticNotBeforeUtc=Later(checkState.StaticNotBeforeUtc,disk.StaticNotBeforeUtc);
        checkState.MirrorNotBeforeUtc=Later(checkState.MirrorNotBeforeUtc,disk.MirrorNotBeforeUtc);
    }
    private void WriteCheckStateUnderLock()
    {
        string temp=CheckStatePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(checkState));File.Move(temp,CheckStatePath,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private bool PersistCheckState()
    {
        try
        {
            Directory.CreateDirectory(home);
            using var gate=new FileStream(CheckStatePath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            MergeRetryDeadlines(LoadCheckState());
            WriteCheckStateUnderLock();
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }
    // Reserve the API budget BEFORE issuing a fallback request. Persist and
    // synchronize the reservation so an app restart or another window/process
    // cannot repeatedly make the same unauthenticated REST request.
    private bool ReserveApiRequest(out DateTimeOffset retry)
    {
        retry=Now+SourceCooldown;
        try
        {
            Directory.CreateDirectory(home);
            using var gate=new FileStream(CheckStatePath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            MergeRetryDeadlines(LoadCheckState());
            if(checkState.ApiNotBeforeUtc>Now){retry=checkState.ApiNotBeforeUtc;return false;}
            checkState.ApiNotBeforeUtc=retry;
            WriteCheckStateUnderLock();
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }

    public async Task<ReleaseUpdate?> CheckStartupAsync(CancellationToken token=default)
    {
        if(Scheduled is { } queued&&queued.Version>installed&&IsValid(queued))return queued;
        if(!AutomaticCheckDue)return null;
        return await CheckAsync(token);
    }

    public async Task<ReleaseUpdate?> CheckAsync(CancellationToken token=default,IProgress<UpdateCheckProgress>? progress=null)
    {
        await checkGate.WaitAsync(token);
        try
        {
            if(Now<recentUntil)
            {
                foreach(var p in recentProgress)progress?.Report(p with{Cached=true});
                if(recentFailure is not null)throw recentFailure;
                return recentRelease;
            }

            MergeRetryDeadlines(LoadCheckState());
            recentProgress=[];
            var mirror=CheckMirror(token);
            var github=CheckGitHub(token);
            var first=await Task.WhenAny(mirror,github);
            bool mirrorFirst=ReferenceEquals(first,mirror);
            var firstResult=await first;
            token.ThrowIfCancellationRequested();
            void Report(int completed,string source,SourceResult result)
            {
                var item=new UpdateCheckProgress(completed,source,!result.Failed,result.Cached);
                recentProgress.Add(item);progress?.Report(item);
            }
            Report(1,mirrorFirst?"Gitee":"GitHub",firstResult);
            await Task.WhenAll(mirror,github);
            var m=await mirror;var g=await github;
            token.ThrowIfCancellationRequested();
            Report(2,mirrorFirst?"GitHub":"Gitee",mirrorFirst?g:m);

            ReleaseUpdate? update=null;
            if(m.Release is {} mirrored&&g.Release is {} official&&mirrored.Version>installed&&mirrored.Version==official.Version&&
                (mirrored.Size!=official.Size||!mirrored.Sha256.Equals(official.Sha256,StringComparison.OrdinalIgnoreCase)))
                update=official; // Prefer the canonical publisher, never a conflicting mirror digest.
            else
                update=new[]{m.Release,g.Release}.Where(r=>r is not null&&r.Version>installed)
                    .OrderByDescending(r=>r!.Version).ThenByDescending(r=>r!.PreferMirror).FirstOrDefault();

            // The official release pointer at the installed version is sufficient:
            // a missing/behind secondary mirror cannot turn it red. A mirror
            // alone with an old/current version is NOT authoritative for latest.
            bool confirmed=update is not null||g.Release?.Version==installed;
            recentRelease=update;
            recentFailure=null;
            recentUntil=Now+ManualCacheInterval;
            if(confirmed)
            {
                checkState.ConsecutiveFailures=0;
                checkState.NextAutomaticUtc=Now+NormalAutomaticInterval;
            }
            else
            {
                checkState.ConsecutiveFailures=Math.Clamp(checkState.ConsecutiveFailures,0,4)+1;
                int minutes=Math.Min(60,5*(1<<(checkState.ConsecutiveFailures-1)));
                checkState.NextAutomaticUtc=Now+TimeSpan.FromMinutes(minutes);
                bool invalid=g.Failure==UpdateCheckFailureKind.InvalidMetadata||m.Failure==UpdateCheckFailureKind.InvalidMetadata;
                recentFailure=new UpdateCheckException(invalid?UpdateCheckFailureKind.InvalidMetadata:UpdateCheckFailureKind.TemporaryUnavailable,
                    invalid?"更新清单无效，未使用其中的数据。请稍后重试或从官方发布页下载。":
                        "暂时无法确认最新版本。更新来源可能正在维护、限流或尚未同步；请稍后重试。",
                    checkState.NextAutomaticUtc);
            }
            PersistCheckState();
            if(recentFailure is not null)throw recentFailure;
            return update;
        }
        finally{checkGate.Release();}
    }

    private async Task<SourceResult> CheckGitHub(CancellationToken token)
    {
        var primary=await ReadManifest(github:true,token);
        if(primary.Release is {} release&&release.Version>=installed)return primary;
        // The primary pointer may be missing, temporarily unavailable, invalid
        // or behind the installed build. Only then use the separately rate-
        // budgeted official REST endpoint; never try multiple API paths.
        var fallback=await CheckGitHubApi(token);
        if(fallback.Release is not null)return fallback;
        var kind=primary.Failure==UpdateCheckFailureKind.InvalidMetadata||fallback.Failure==UpdateCheckFailureKind.InvalidMetadata
            ?UpdateCheckFailureKind.InvalidMetadata:UpdateCheckFailureKind.TemporaryUnavailable;
        return new SourceResult(null,kind,fallback.RetryAfterUtc??primary.RetryAfterUtc);
    }

    private async Task<SourceResult> CheckMirror(CancellationToken token)
    {
        if(mirrorCache is {} cached&&Now<mirrorCacheUntil)return new(cached.Release,Cached:true);
        return await ReadManifest(github:false,token);
    }

    private async Task<SourceResult> ReadManifest(bool github,CancellationToken token)
    {
        var notBefore=github?checkState.StaticNotBeforeUtc:checkState.MirrorNotBeforeUtc;
        if(Now<notBefore)return new(null,UpdateCheckFailureKind.TemporaryUnavailable,notBefore);
        var url=github?GitHubManifestUrl:MirrorManifestUrl;
        var cache=github?staticCache:mirrorCache;
        void Cooldown(DateTimeOffset until)
        {
            if(github)checkState.StaticNotBeforeUtc=Later(checkState.StaticNotBeforeUtc,until);
            else checkState.MirrorNotBeforeUtc=Later(checkState.MirrorNotBeforeUtc,until);
        }
        SourceResult Invalid()
        {
            Cooldown(Now+SourceCooldown);
            return new(null,UpdateCheckFailureKind.InvalidMetadata);
        }
        SourceResult Temporary(DateTimeOffset? until=null)
        {
            var deadline=Later(Now+SourceCooldown,until??DateTimeOffset.MinValue);
            Cooldown(deadline);
            return new(null,UpdateCheckFailureKind.TemporaryUnavailable,deadline);
        }
        SourceResult Valid(ReleaseUpdate value,EntityTagHeaderValue? etag,bool cached)
        {
            var next=new ManifestCache(value,etag);
            if(github)staticCache=next;
            else{mirrorCache=next;mirrorCacheUntil=Now+SourceCooldown;}
            return new(value,Cached:cached);
        }

        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(5));
            // GitHub metadata is an exact fixed endpoint; the Gitee mirror
            // uses one observed canonical raw CDN redirect for the same file.
            // Downloads continue to use the separate existing HTTPS allowlist.
            using var response=await SendFixedManifest(url,github,cache,timeout.Token);
            if(response.StatusCode==HttpStatusCode.NotModified)
                return cache is not null&&cache.ETag is not null
                    ?Valid(cache.Release,response.Headers.ETag??cache.ETag,true):Invalid();
            if((int)response.StatusCode>=300&&(int)response.StatusCode<400)return Invalid();
            if(response.StatusCode!=HttpStatusCode.OK)return Temporary(RateDeadline(response));
            ReleaseUpdate? update;
            if(github)
            {
                await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
                using var doc=await JsonDocument.ParseAsync(stream,cancellationToken:timeout.Token);
                update=ParseOfficialManifest(doc.RootElement);
            }
            else
            {
                var manifest=await response.Content.ReadFromJsonAsync<MirrorManifest>(cancellationToken:timeout.Token);
                update=manifest is null?null:Create(manifest.tag,manifest.notes,manifest.force_update,manifest.size,manifest.sha256,true);
            }
            return update is null?Invalid():Valid(update,response.Headers.ETag,false);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(JsonException){return Invalid();}
        catch(InvalidDataException){return Invalid();}
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException){return Temporary();}
    }

    private async Task<HttpResponseMessage> SendFixedManifest(string url,bool github,ManifestCache? cache,CancellationToken token)
    {
        async Task<HttpResponseMessage> Send(Uri target)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,target);
            request.Headers.CacheControl=new CacheControlHeaderValue{NoCache=true};
            if(cache?.ETag is {} etag)request.Headers.IfNoneMatch.Add(etag);
            var response=await client.SendAsync(request,HttpCompletionOption.ResponseContentRead,token);
            if(response.RequestMessage?.RequestUri is {} actual&&actual.AbsoluteUri!=target.AbsoluteUri)
            {
                response.Dispose();
                throw new InvalidDataException("更新清单地址不匹配。");
            }
            return response;
        }
        var expected=new Uri(url);
        var initial=await Send(expected);
        if(github||initial.StatusCode==HttpStatusCode.NotModified||(int)initial.StatusCode<300||(int)initial.StatusCode>=400)
            return initial;
        // The real Gitee legacy raw endpoint redirects once to this exact
        // resource on its own CDN with a server-provided query. No other repo,
        // path, host, scheme, credentials or extra redirect may be followed.
        Uri? next=null;
        try{if(initial.Headers.Location is {} location)next=new Uri(expected,location);}
        catch(UriFormatException){throw new InvalidDataException("Gitee 更新清单跳转地址无效。");}
        finally{initial.Dispose();}
        if(next is null||next.Scheme!="https"||!next.IsDefaultPort||next.Host!="raw.giteeusercontent.com"||
            !string.IsNullOrEmpty(next.UserInfo)||!string.IsNullOrEmpty(next.Fragment)||
            next.AbsolutePath!=new Uri(MirrorManifestUrl).AbsolutePath)
            throw new InvalidDataException("Gitee 更新清单跳转地址无效。");
        return await Send(next);
    }

    private static ReleaseUpdate? ParseOfficialManifest(JsonElement root)
    {
        // The schema is deliberately closed; in particular there is no URL
        // supplied by remote JSON. Reject duplicate keys and wrong JSON types.
        if(root.ValueKind!=JsonValueKind.Object)return null;
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in root.EnumerateObject())
            if(property.Name is not ("schema" or "tag" or "size" or "sha256" or "notes" or "force_update")||!names.Add(property.Name))return null;
        if(!root.TryGetProperty("schema",out var schema)||schema.ValueKind!=JsonValueKind.Number||!schema.TryGetInt32(out int number)||number!=1||
           !root.TryGetProperty("tag",out var tag)||tag.ValueKind!=JsonValueKind.String||
           !root.TryGetProperty("size",out var size)||size.ValueKind!=JsonValueKind.Number||!size.TryGetInt64(out long bytes)||
           !root.TryGetProperty("sha256",out var sha)||sha.ValueKind!=JsonValueKind.String||
           !root.TryGetProperty("force_update",out var force)||force.ValueKind is not (JsonValueKind.True or JsonValueKind.False))return null;
        string? notes=null;
        if(root.TryGetProperty("notes",out var n))
        {
            if(n.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))return null;
            notes=n.GetString();
        }
        return Create(tag.GetString(),notes,force.GetBoolean(),bytes,sha.GetString(),false);
    }

    private async Task<SourceResult> CheckGitHubApi(CancellationToken token)
    {
        if(!ReserveApiRequest(out var retry))return new(null,UpdateCheckFailureKind.TemporaryUnavailable,retry);
        SourceResult Temporary(DateTimeOffset? until=null)
        {
            checkState.ApiNotBeforeUtc=Later(checkState.ApiNotBeforeUtc,until??DateTimeOffset.MinValue);
            return new(null,UpdateCheckFailureKind.TemporaryUnavailable,checkState.ApiNotBeforeUtc);
        }
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var request=new HttpRequestMessage(HttpMethod.Get,GitHubApiUrl);
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseContentRead,timeout.Token);
            if(response.RequestMessage?.RequestUri is {} actual&&actual.AbsoluteUri!=GitHubApiUrl)
                return new(null,UpdateCheckFailureKind.InvalidMetadata);
            // Honor both the HTTP and GitHub rate-limit headers. The reservation
            // already caps REST calls to one per five minutes even on success.
            var deadline=RateDeadline(response);
            if(deadline is {} until)checkState.ApiNotBeforeUtc=Later(checkState.ApiNotBeforeUtc,until);
            if((int)response.StatusCode>=300&&(int)response.StatusCode<400)return new(null,UpdateCheckFailureKind.InvalidMetadata);
            if(response.StatusCode!=HttpStatusCode.OK)return Temporary(deadline);
            var release=await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken:timeout.Token);
            if(release is null||release.draft||release.prerelease)return new(null,UpdateCheckFailureKind.InvalidMetadata);
            var asset=release.assets?.FirstOrDefault(a=>a.name==InstallerAsset&&a.state=="uploaded"&&a.digest?.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)==true);
            string notes=release.body??"";
            bool force=notes.Contains(ForceMarker,StringComparison.Ordinal);
            var update=Create(release.tag_name,notes.Replace(ForceMarker,"").Trim(),force,asset?.size??0,asset?.digest?[7..]??"",false);
            return update is null?new(null,UpdateCheckFailureKind.InvalidMetadata):new(update);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(JsonException){return new(null,UpdateCheckFailureKind.InvalidMetadata);}
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException){return Temporary();}
        finally
        {
            // Persist the actual rate-limit deadline even if the application is
            // cancelled right after receiving the response.
            PersistCheckState();
        }
    }

    private DateTimeOffset? RateDeadline(HttpResponseMessage response)
    {
        DateTimeOffset? result=null;
        var retry=response.Headers.RetryAfter;
        if(retry?.Date is {} date)result=date;
        if(retry?.Delta is {} delta&&delta>=TimeSpan.Zero)
        {
            try{var date2=Now+delta;result=result is {} d?Later(d,date2):date2;}catch(ArgumentOutOfRangeException){}
        }
        if((response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests||
            response.Headers.TryGetValues("x-ratelimit-remaining",out var remaining)&&remaining.Any(v=>v.Trim()=="0"))&&
           response.Headers.TryGetValues("x-ratelimit-reset",out var reset))
        {
            foreach(var raw in reset)
                if(long.TryParse(raw,out long seconds))
                    try{var date3=DateTimeOffset.FromUnixTimeSeconds(seconds);result=result is {} d?Later(d,date3):date3;}catch(ArgumentOutOfRangeException){}
        }
        return result;
    }

    private static ReleaseUpdate? Create(string? tag,string? notes,bool force,long size,string? hash,bool mirror)
    {
        if(tag is null||!Regex.IsMatch(tag,@"\A[vV]?[0-9]+\.[0-9]+\.[0-9]+\z")||!Version.TryParse(tag.TrimStart('v','V'),out var version))return null;
        var update=new ReleaseUpdate(tag,version,notes??"",force,size,hash??"",mirror);
        return IsValid(update)?update:null;
    }
}
