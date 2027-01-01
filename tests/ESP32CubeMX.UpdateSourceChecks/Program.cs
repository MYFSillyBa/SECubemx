using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ESP32CubeMX.Updater;

internal static class Program{
    private const string Raw="https://raw.githubusercontent.com/MYFSillyBa/SECubemx/main/updates/github-latest.json";
    private const string Rest="https://api.github.com/repos/MYFSillyBa/SECubemx/releases/latest";
    private const string Mirror="https://gitee.com/myfsillyb/esp32cubemx/raw/main/updates/latest.json";
    private const string MirrorCdn="https://raw.giteeusercontent.com/myfsillyb/esp32cubemx/raw/main/updates/latest.json";
    static readonly byte[] Payload=[11,22,33,44,55,66,77];
    static readonly string Sha=Convert.ToHexString(SHA256.HashData(Payload));
    static readonly string BadSha=new('a',64);
    static readonly Version Installed=new(1,6,2);
    static readonly DateTimeOffset Epoch=new(2027,1,1,0,0,0,TimeSpan.Zero);
    static int count;static string root="";
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException("FAIL "+msg);Console.WriteLine("PASS "+(++count)+": "+msg);}
    static HttpResponseMessage Json(string body)=>new(HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8,"application/json")};
    static HttpResponseMessage Status(int status)=>new((HttpStatusCode)status){Content=new ByteArrayContent([])};
    static HttpResponseMessage Manifest(string tag="v1.6.3",string? hash=null,int? schema=1,long? bytes=null,bool force=false)=>Json(JsonSerializer.Serialize(new{schema,tag,size=bytes??Payload.Length,sha256=hash??Sha,notes="QA 更新说明",force_update=force}));
    static HttpResponseMessage MirrorDoc(string tag="v1.6.3",string? hash=null,long? bytes=null)=>Json(JsonSerializer.Serialize(new{tag,size=bytes??Payload.Length,sha256=hash??Sha,notes="QA mirror",force_update=false}));
    static HttpResponseMessage ManifestWithUrl()=>Json(JsonSerializer.Serialize(new{schema=1,tag="v1.6.3",size=Payload.Length,sha256=Sha,notes="QA",force_update=false,download_url="https://malicious.invalid/untrusted.exe"}));
    static HttpResponseMessage Official(string tag="v1.6.3",string? hash=null,bool draft=false,bool prerelease=false,bool includeAsset=true)=>Json(JsonSerializer.Serialize(new{tag_name=tag,body="QA update",draft,prerelease,assets=includeAsset?new[]{new{name=UpdateManager.InstallerAsset,state="uploaded",size=Payload.Length,digest="sha256:"+(hash??Sha)}}:null}));
    static HttpResponseMessage Redirect(string destination){var r=Status(302);r.Headers.Location=new Uri(destination);return r;}
    static HttpResponseMessage Rate(int code,DateTimeOffset retry,bool reset=false){var r=Status(code);if(reset){r.Headers.TryAddWithoutValidation("X-RateLimit-Remaining","0");r.Headers.TryAddWithoutValidation("X-RateLimit-Reset",retry.ToUnixTimeSeconds().ToString());}else r.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(retry);return r;}
    static bool IsError(UpdateCheckException? e,string kind)=>e?.Kind.ToString()==kind;
    static async Task<(ReleaseUpdate? Release,UpdateCheckException? Error,List<UpdateCheckProgress> Progress)> CheckOnce(UpdateManager u){
        var report=new Recorder();
        try{return(await u.CheckAsync(progress:report),null,report.Items);}
        catch(UpdateCheckException e){return(null,e,report.Items);}
    }
    static void TwoSources(List<UpdateCheckProgress> p,bool official,bool mirror,string label){
        Check(p.Select(x=>x.Completed).SequenceEqual([1,2])&&p.Select(x=>x.Source).ToHashSet().SetEquals(["GitHub","Gitee"]),label+" two distinct logical completion events");
        Check(p.Single(x=>x.Source=="GitHub").Reachable==official&&p.Single(x=>x.Source=="Gitee").Reachable==mirror,label+" accurate source reachability");
    }
    static async Task Case(string name,Func<HttpResponseMessage> raw,Func<HttpResponseMessage> rest,Func<HttpResponseMessage> mirror,
        string? expectedTag,bool? preferred,string? errorKind,bool expectRest,bool officialReachable,bool mirrorReachable,string? expectedSha=null){
        var http=new Transport(raw,rest,mirror);var clock=new ManualClock(Epoch);
        using var u=new UpdateManager(Installed,Path.Combine(root,name),http,timeProvider:clock);
        var (r,e,p)=await CheckOnce(u);
        if(errorKind is null)Check(e is null&&r?.Tag==expectedTag&&(expectedTag is null||r?.PreferMirror==preferred)&&
            (expectedSha is null||r?.Sha256.Equals(expectedSha,StringComparison.OrdinalIgnoreCase)==true),name+" expected version/source/digest");
        else Check(r is null&&IsError(e,errorKind),name+" honest "+errorKind+" instead of claiming latest");
        Check(http.Count(Raw)==1&&http.Count(Rest)==(expectRest?1:0)&&http.Count(Mirror)==1,name+" no redundant/API bypass query");
        TwoSources(p,officialReachable,mirrorReachable,name);
    }

    static async Task MainMatrix(){
        await Case("valid-static-over-old-mirror",()=>Manifest(),()=>Status(403),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,false,true,true,Sha);
        await Case("static-current-mirror-older",()=>Manifest("v1.6.2"),()=>Status(403),()=>MirrorDoc("v1.5.0"),null,null,null,false,true,true);
        await Case("static-current-mirror-offline",()=>Manifest("v1.6.2"),()=>Status(429),()=>Status(503),null,null,null,false,true,false);
        await Case("static-new-mirror-offline",()=>Manifest(),()=>Status(403),()=>Status(503),"v1.6.3",false,null,false,true,false,Sha);
        await Case("same-release-identical",()=>Manifest(),()=>Status(403),()=>MirrorDoc(),"v1.6.3",true,null,false,true,true,Sha);
        await Case("same-release-conflicting-hash",()=>Manifest(),()=>Status(403),()=>MirrorDoc(hash:BadSha),"v1.6.3",false,null,false,true,true,Sha);
        await Case("independent-higher-mirror",()=>Manifest("v1.6.2"),()=>Status(403),()=>MirrorDoc("v1.6.4"),"v1.6.4",true,null,false,true,true,Sha);
        await Case("old-static-rest-fallback",()=>Manifest("v1.6.1"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("absent-static-rest-fallback",()=>Status(404),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("malformed-static-rest-fallback",()=>Json("{bad"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("wrong-static-schema-rest",()=>Manifest(schema:2),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("missing-static-schema-rest",()=>Manifest(schema:null),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("bad-static-digest-rest",()=>Manifest(hash:"fake"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("static-prerelease-rest",()=>Manifest("v1.6.3-preview.1"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("static-too-large-rest",()=>Manifest(bytes:1024L*1024*1024+1),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("static-zero-size-rest",()=>Manifest(bytes:0),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        foreach(var status in new[]{403,429,503}){
            await Case("static-absent-rest-"+status+"-mirror-stale",()=>Status(404),()=>Status(status),()=>MirrorDoc("v1.5.0"),null,null,"TemporaryUnavailable",true,false,true);
            await Case("static-absent-rest-"+status+"-mirror-current",()=>Status(404),()=>Status(status),()=>MirrorDoc("v1.6.2"),null,null,"TemporaryUnavailable",true,false,true);
            await Case("static-absent-rest-"+status+"-mirror-new",()=>Status(404),()=>Status(status),()=>MirrorDoc("v1.6.3"),"v1.6.3",true,null,true,false,true,Sha);
        }
        // A successful valid official response establishes current even if mirror is unavailable.
        await Case("rest-current-mirror-offline",()=>Status(404),()=>Official("v1.6.2"),()=>Status(503),null,null,null,true,true,false);
        // The exact static route does not follow redirects, even to the same CDN host and a different repository.
        await Case("static-crossproject-redirect",()=>Redirect("https://raw.githubusercontent.com/another-owner/another-repo/main/updates/github-latest.json"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("static-external-redirect",()=>Redirect("https://malicious.invalid/fake"),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("both-network-unreachable",()=>Status(503),()=>Status(503),()=>Status(503),null,null,"TemporaryUnavailable",true,false,false);
        await Case("static-extra-untrusted-url-rejected",()=>ManifestWithUrl(),()=>Official(),()=>MirrorDoc("v1.5.0"),"v1.6.3",false,null,true,true,true,Sha);
        await Case("static-bad-no-rest-no-new-mirror",()=>Manifest(hash:"bad"),()=>Status(503),()=>MirrorDoc("v1.5.0"),null,null,"InvalidMetadata",true,false,true);
        await Case("both-metadata-invalid",()=>Json("{broken"),()=>Official(includeAsset:false),()=>MirrorDoc(hash:"wrong"),null,null,"InvalidMetadata",true,false,false);
        await Case("old-static-old-rest-no-latest",()=>Manifest("v1.6.1"),()=>Official("v1.6.1"),()=>MirrorDoc("v1.5.0"),null,null,"TemporaryUnavailable",true,true,true);
        await Case("static-current-mirror-invalid",()=>Manifest("v1.6.2"),()=>Status(403),()=>MirrorDoc(hash:"wrong"),null,null,null,false,true,false);
    }

    static async Task MirrorRedirectSecurity(){
        const string next=MirrorCdn+"?qa=simulated-cdn-token-not-real";
        var http=new Transport(()=>Manifest("v1.6.2"),()=>Status(403),()=>Redirect(next)){CdnResponse=()=>Tagged(MirrorDoc("v1.6.3"),"\"mirror-v163\"")};
        var clock=new ManualClock(Epoch);
        using(var u=new UpdateManager(Installed,Path.Combine(root,"mirror-cdn"),http,timeProvider:clock)){
            var (r,e,p)=await CheckOnce(u);
            Check(e is null&&r?.Tag=="v1.6.3"&&r.PreferMirror&&r.Sha256==Sha,"legitimate Gitee HTTPS same-repo raw CDN redirect discovers verified mirror update");
            Check(http.Count(Mirror)==1&&http.Count(next)==1&&http.Count(Rest)==0,"only one legitimate Gitee CDN hop; independent official REST untouched");
            TwoSources(p,true,true,"mirror CDN");
            clock.Advance(TimeSpan.FromMinutes(5));
            http.CdnForRequest=req=>req.Headers.IfNoneMatch.Any(t=>t.Tag=="\"mirror-v163\"")?Status(304):Status(500);
            (r,e,p)=await CheckOnce(u);
            Check(e is null&&r?.Tag=="v1.6.3"&&r.PreferMirror&&http.Count(next)==2,"legacy mirror conditional CDN request after five-minute expiry retains validated304");
        }
        int n=0;
        foreach(var bad in new[]{
            "https://raw.giteeusercontent.com/another/another/raw/main/updates/latest.json",
            "https://raw.giteeusercontent.com/myfsillyb/esp32cubemx/raw/main/updates/other.json",
            "https://raw.giteeusercontent.com.evil.invalid/myfsillyb/esp32cubemx/raw/main/updates/latest.json",
            "http://raw.giteeusercontent.com/myfsillyb/esp32cubemx/raw/main/updates/latest.json",
            "https://raw.giteeusercontent.com:444/myfsillyb/esp32cubemx/raw/main/updates/latest.json",
            "https://user@raw.giteeusercontent.com/myfsillyb/esp32cubemx/raw/main/updates/latest.json",
            "https://gitee.com/login"
        }){
            var h=new Transport(()=>Manifest("v1.6.2"),()=>Status(403),()=>Redirect(bad));
            using var u=new UpdateManager(Installed,Path.Combine(root,"bad-mirror-cdn-"+(++n)),h,timeProvider:new ManualClock(Epoch));
            var (r,e,p)=await CheckOnce(u);
            Check(e is null&&r is null&&h.Requests.Count==2&&h.Count(Mirror)==1,"Gitee redirect to untrusted host/path/port/userinfo refused before request "+n);
            Check(p.Single(x=>x.Source=="Gitee").Reachable==false,"rejected mirror not treated as valid source "+n);
        }
        var more=new Transport(()=>Manifest("v1.6.2"),()=>Status(403),()=>Redirect(next)){CdnResponse=()=>Redirect("https://malicious.invalid/next")};
        using(var u=new UpdateManager(Installed,Path.Combine(root,"two-mirror-redirects"),more,timeProvider:new ManualClock(Epoch))){
            var (r,e,p)=await CheckOnce(u);
            Check(e is null&&r is null&&more.Count(next)==1&&more.Requests.Count==3&&p.Single(x=>x.Source=="Gitee").Reachable==false,"second CDN redirect denied without third request");
        }
    }

    static async Task SimulatedDownload(){
        foreach(int code in new[]{403,429,503}){
            var clock=new ManualClock(Epoch);
            var http=new Transport(()=>Manifest(),()=>Status(code),()=>MirrorDoc("v1.5.0")){Download=()=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Payload)}};
            using var u=new UpdateManager(Installed,Path.Combine(root,"safe-download-"+code),http,timeProvider:clock);
            var r=await u.CheckAsync()??throw new Exception("No static update");
            string actual=await u.DownloadAsync(r);
            string expectedUrl=UpdateManager.GitHub+"/releases/download/v1.6.3/"+UpdateManager.InstallerAsset;
            Check(UpdateManager.Verify(r,actual)&&File.ReadAllBytes(actual).SequenceEqual(Payload)&&u.CachedInstaller(r)==actual,"static direct GitHub asset download despite simulated REST "+code+" exact bytes/cache verify");
            Check(http.Count(Rest)==0&&http.Count(expectedUrl)==1&&http.Requests.All(x=>!x.Contains("malicious.invalid")),"REST "+code+" never consulted; fixed official release URL used");
            if(OperatingSystem.IsWindows())Check(File.ReadAllText(actual+":Zone.Identifier").Contains("ZoneId=3"),"static download preserves Windows Internet zone");
        }
        // Wrong bytes / same length are rejected on both permitted asset paths.
        var bad=new Transport(()=>Manifest(),()=>Status(429),()=>MirrorDoc("v1.5.0")){Download=()=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(new byte[Payload.Length])}};
        string home=Path.Combine(root,"bad-download");
        using var v=new UpdateManager(Installed,home,bad,timeProvider:new ManualClock(Epoch));
        var release=await v.CheckAsync()??throw new InvalidOperationException("bad fixture should still discover");
        try{await v.DownloadAsync(release);throw new InvalidOperationException("Wrong bytes accepted");}
        catch(IOException){Check(v.CachedInstaller(release)==null&&!Directory.EnumerateFiles(home,"*.part",SearchOption.AllDirectories).Any(),"static discovered update wrong SHA rejected, no payload/partial cache");}
        var redirect=new Transport(()=>Manifest(),()=>Status(403),()=>MirrorDoc("v1.5.0")){Download=()=>Redirect("https://malicious.invalid/setup.exe")};
        using var v2=new UpdateManager(Installed,Path.Combine(root,"redirect-download"),redirect,timeProvider:new ManualClock(Epoch));
        var redirectRel=await v2.CheckAsync()??throw new Exception("fixture not found");
        try{await v2.DownloadAsync(redirectRel);throw new InvalidOperationException("Untrusted redirect accepted");}
        catch(IOException){Check(redirect.Requests.All(x=>!x.StartsWith("https://malicious.invalid")),"asset redirect to untrusted host blocked before request");}
    }

    static async Task<int> Live(string[] args){
        if(args.Length!=7)throw new ArgumentException("Usage: --live <new dir> <installed X.Y.Z> <known public vX.Y.Z> <expected SHA> <exact bytes> <simulated REST code>");
        root=Path.GetFullPath(args[1]);if(Directory.Exists(root)||File.Exists(root))throw new InvalidOperationException("new scratch directory required");
        Directory.CreateDirectory(root);
        var installed=Version.Parse(args[2]);var tag=args[3];var expected=args[4];var bytes=long.Parse(args[5]);var simulated=int.Parse(args[6]);
        if(simulated is not (403 or 429 or 503))throw new ArgumentException("simulate only anonymous API failure");
        using var http=new HybridRealNetwork(simulated);
        using var updater=new UpdateManager(installed,Path.Combine(root,"state"),http);
        var release=await updater.CheckAsync()??throw new Exception("Expected known published update not discovered");
        Check(release.Tag==tag&&release.Size==bytes&&release.Sha256.Equals(expected,StringComparison.OrdinalIgnoreCase)&&!release.ForceUpdate&&!release.PreferMirror,"real static GitHub official manifest selected known published update");
        string path=await updater.DownloadAsync(release);
        var h=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        Check(UpdateManager.Verify(release,path)&&h.Equals(expected,StringComparison.OrdinalIgnoreCase)&&new FileInfo(path).Length==bytes,"real published asset fully downloaded, exact bytes and SHA-256");
        Check(http.Events.Any(x=>x.Url==Raw&&x.Status==200&&x.ContactedNetwork),"real official raw HTTPS metadata returned HTTP 200");
        string publicUrl=UpdateManager.GitHub+"/releases/download/"+tag+"/"+UpdateManager.InstallerAsset;
        Check(http.Events.Any(x=>x.Url==publicUrl&&x.ContactedNetwork)&&http.Events.Any(x=>x.Status==200&&x.ContactedNetwork&&(x.Url.StartsWith("https://release-assets.githubusercontent.com/")||x.Url.StartsWith("https://objects.githubusercontent.com/"))),"real official release path and real GitHub asset hosting contacted");
        Check(http.Events.All(x=>!x.Url.StartsWith("https://api.github.com")||!x.ContactedNetwork),"public REST never contacted even though it is simulated unavailable");
        if(OperatingSystem.IsWindows()){
            var trust=UpdateManager.InspectInstaller(release,path);
            Check(trust.IntegrityVerified&&trust.Signature==InstallerSignatureStatus.Unsigned&&File.ReadAllText(path+":Zone.Identifier").Contains("ZoneId=3"),"real downloaded installer remains unsigned, integrity checked and Internet marked");
        }
        Console.WriteLine(JsonSerializer.Serialize(new{release.Tag,Bytes=bytes,Sha256=h,SimulatedRest=simulated,HttpEvents=http.Events.ToArray()}));
        Console.WriteLine("PASS real official static metadata and full binary download; installer not executed.");
        return 0;
    }
    sealed record NetEvent(string Url,int Status,bool ContactedNetwork);
    sealed class HybridRealNetwork(int simulated):HttpMessageHandler{
        readonly HttpClient client=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
        public readonly ConcurrentQueue<NetEvent> Events=new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            var uri=request.RequestUri!;
            // The test explicitly simulates REST failure, but *nothing* else.
            if(uri.AbsoluteUri==Rest){Events.Enqueue(new(uri.GetLeftPart(UriPartial.Path),simulated,false));return Status(simulated);}
            bool legacyMirrorCdn=uri.Host=="raw.giteeusercontent.com"&&uri.AbsolutePath=="/myfsillyb/esp32cubemx/raw/main/updates/latest.json";
            if(uri.Scheme!="https"||!(legacyMirrorCdn||uri.Host is "raw.githubusercontent.com" or "gitee.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "api.github.com"))
                throw new IOException("Unexpected external network host in public audit");
            using var clone=new HttpRequestMessage(request.Method,uri);
            foreach(var header in request.Headers)clone.Headers.TryAddWithoutValidation(header.Key,header.Value);
            var result=await client.SendAsync(clone,HttpCompletionOption.ResponseHeadersRead,token);
            // Do not log URL query tokens on GitHub's temporary asset redirects.
            Events.Enqueue(new(uri.GetLeftPart(UriPartial.Path),(int)result.StatusCode,true));
            return result;
        }
        protected override void Dispose(bool disposing){if(disposing)client.Dispose();base.Dispose(disposing);}
    }

    static HttpResponseMessage Tagged(HttpResponseMessage r,string etag){r.Headers.ETag=new System.Net.Http.Headers.EntityTagHeaderValue(etag);return r;}
    static async Task PollingAndCaching(){
        var clock=new ManualClock(Epoch);
        var http=new Transport(()=>Tagged(Manifest(),"\"v163\""),()=>Status(403),()=>MirrorDoc("v1.5.0"));
        using var u=new UpdateManager(Installed,Path.Combine(root,"polling"),http,timeProvider:clock);
        Check(u.AutomaticCheckDue,"fresh enabled automatic check is due");
        var (r,e,p)=await CheckOnce(u);
        Check(r?.Tag=="v1.6.3"&&e is null&&!u.AutomaticCheckDue,"valid first response sets next automatic deadline");
        Check(http.Count(Raw)==1&&http.Count(Rest)==0&&http.Count(Mirror)==1,"first healthy check precise static and mirror traffic");
        (r,e,p)=await CheckOnce(u);
        Check(r?.Tag=="v1.6.3"&&e is null&&http.Count(Raw)==1&&http.Count(Mirror)==1&&p.All(x=>x.Cached),"manual repeat within30s reuses results without network");
        clock.Advance(TimeSpan.FromSeconds(59));
        Check(!u.AutomaticCheckDue,"normal automatic interval not yet due at 59s");
        await u.CheckStartupAsync();
        Check(http.Count(Raw)==1,"not-due automatic request does not poll");
        clock.Advance(TimeSpan.FromSeconds(1));Check(u.AutomaticCheckDue,"normal static check due exactly at60s");
        http.RawForRequest=req=>{
            if(req.Headers.IfNoneMatch.Any(x=>x.Tag=="\"v163\""))return Status(304);
            return Status(500);
        };
        var next=await u.CheckStartupAsync();
        Check(next?.Tag=="v1.6.3"&&http.Count(Raw)==2&&http.Count(Mirror)==1&&http.Count(Rest)==0,"one-minute conditional static check: 304 uses prior validated snapshot; mirror cached; no REST");
        Check(http.RawRequests.Last().Etag=="\"v163\""&&http.RawRequests.Last().NoCache,"conditional static request carries trusted ETag and no-cache");
        clock.Advance(TimeSpan.FromSeconds(60));
        http.RawForRequest=req=>Tagged(Manifest("v1.6.4"),"\"v164\"");
        next=await u.CheckStartupAsync();
        Check(next?.Tag=="v1.6.4"&&http.Count(Raw)==3&&http.Count(Mirror)==1&&http.Count(Rest)==0,"next minute picks updated static manifest and new tag immediately");
        clock.Advance(TimeSpan.FromMinutes(3));
        http.RawForRequest=req=>req.Headers.IfNoneMatch.Any(x=>x.Tag=="\"v164\"")?Status(304):Status(500);
        next=await u.CheckStartupAsync();
        Check(next?.Tag=="v1.6.4"&&http.Count(Raw)==4&&http.Count(Mirror)==2&&http.Count(Rest)==0,"five minute mirror cache expires, static ETag updated and REST unused");
        u.StartupCheckEnabled=false;
        clock.Advance(TimeSpan.FromMinutes(5));Check(!u.AutomaticCheckDue,"automatic checks disabled by preference");
        await u.CheckStartupAsync();Check(http.Count(Raw)==4&&http.Count(Mirror)==2,"disabled preference prevents background request");

        // A fresh HTTP 304 cannot establish any version without a previously validated snapshot in this process.
        await Case("first-304-invalid",()=>Status(304),()=>Status(503),()=>MirrorDoc("v1.5.0"),null,null,"InvalidMetadata",true,false,true);
        var bad=new Transport(()=>Tagged(Manifest(hash:"bad"),"\"invalid\""),()=>Official(),()=>MirrorDoc("v1.5.0"));
        var badClock=new ManualClock(Epoch);
        using var badManager=new UpdateManager(Installed,Path.Combine(root,"invalid-etag"),bad,timeProvider:badClock);
        Check((await badManager.CheckAsync())?.Tag=="v1.6.3","invalid static snapshot rescued by verified REST");
        badClock.Advance(TimeSpan.FromMinutes(6));bad.RawResponse=()=>Tagged(Manifest(),"\"good\"");
        await badManager.CheckAsync();
        Check(bad.RawRequests.Count>=2&&string.IsNullOrEmpty(bad.RawRequests.Last().Etag),"invalid snapshot ETag never used as a trusted cache key");
    }
    static async Task FailureBackoff(){
        var clock=new ManualClock(Epoch);var http=new Transport(()=>Status(503),()=>Status(503),()=>Status(503));
        using var u=new UpdateManager(Installed,Path.Combine(root,"automatic-backoff"),http,timeProvider:clock);
        foreach(int minutes in new[]{5,10,20,40,60,60}){
            Check(u.AutomaticCheckDue,"automatic retry due before failure");
            try{await u.CheckStartupAsync();throw new Exception("unavailable endpoints unexpectedly claim latest");}
            catch(UpdateCheckException e){Check(IsError(e,"TemporaryUnavailable"),"unavailable automatic result remains neutral unknown");}
            Check(!u.AutomaticCheckDue,"failure suppresses immediate automatic retry");
            int before=http.Requests.Count;
            clock.Advance(TimeSpan.FromMinutes(minutes)-TimeSpan.FromSeconds(1));
            Check(!u.AutomaticCheckDue,"backoff not elapsed before "+minutes+"m");
            await u.CheckStartupAsync();Check(http.Requests.Count==before,"automatic polling cannot bypass retry delay "+minutes+"m");
            clock.Advance(TimeSpan.FromSeconds(1));Check(u.AutomaticCheckDue,"failure backoff due after "+minutes+"m");
        }
        http.RawResponse=()=>Manifest();http.MirrorResponse=()=>MirrorDoc("v1.5.0");
        var r=await u.CheckStartupAsync();Check(r?.Tag=="v1.6.3","successful static response recovers automatically after outage");
        clock.Advance(TimeSpan.FromSeconds(59));Check(!u.AutomaticCheckDue,"success resets exponential failure schedule");
        clock.Advance(TimeSpan.FromSeconds(1));Check(u.AutomaticCheckDue,"recovered schedule is again sixty seconds");
    }
    static async Task RestRateLimitPersistence(){
        var clock=new ManualClock(Epoch);string home=Path.Combine(root,"rate-persist");
        var limitEnd=Epoch.AddMinutes(45);
        var http=new Transport(()=>Status(404),()=>Rate(403,limitEnd,reset:true),()=>MirrorDoc("v1.5.0"));
        using(var u=new UpdateManager(Installed,home,http,timeProvider:clock)){
            var (r,e,p)=await CheckOnce(u);
            Check(r is null&&IsError(e,"TemporaryUnavailable")&&e!.RetryAfterUtc is not null,"REST 403 reset yields honest temporary unavailable with retry information");
            Check(http.Count(Rest)==1,"one REST fallback received header");
            clock.Advance(TimeSpan.FromMinutes(5));
            (r,e,p)=await CheckOnce(u);
            Check(r is null&&http.Count(Rest)==1,"minute/static retry cannot bypass active REST limit");
        }
        // A new process has no verified static ETag snapshot, but must preserve REST quota expiry.
        using(var newHttp=new Transport(()=>Status(404),()=>Official(),()=>MirrorDoc("v1.5.0")))
        using(var restarted=new UpdateManager(Installed,home,newHttp,timeProvider:clock)){
            var (r,e,p)=await CheckOnce(restarted);
            Check(r is null&&newHttp.Count(Rest)==0,"REST limit retained across manager restart");
            clock.Advance(TimeSpan.FromMinutes(41));newHttp.RawResponse=()=>Manifest("v1.6.1");
            (r,e,p)=await CheckOnce(restarted);
            Check(r?.Tag=="v1.6.3"&&e is null&&newHttp.Count(Rest)==1,"expired REST period allows exact normal fallback once");
            clock.Advance(TimeSpan.FromSeconds(60));
            (r,e,p)=await CheckOnce(restarted);Check(newHttp.Count(Rest)==1,"REST success cached at least five minutes instead of one-minute polling");
        }
        var c429=new ManualClock(Epoch);var h429=new Transport(()=>Status(404),()=>Rate(429,Epoch.AddMinutes(25)),()=>MirrorDoc("v1.5.0"));
        using var u429=new UpdateManager(Installed,Path.Combine(root,"rate429"),h429,timeProvider:c429);
        var x=await CheckOnce(u429);
        Check(x.Release is null&&IsError(x.Error,"TemporaryUnavailable")&&h429.Count(Rest)==1,"429 retry-after honored on real fallback");
        c429.Advance(TimeSpan.FromMinutes(5));
        h429.RawResponse=()=>Manifest();
        x=await CheckOnce(u429);
        Check(x.Release?.Tag=="v1.6.3"&&h429.Count(Rest)==1,"independent raw recovery does not need to wait out REST-only quota");
        c429.Advance(TimeSpan.FromMinutes(1));
        x=await CheckOnce(u429);Check(x.Release?.Tag=="v1.6.3"&&h429.Count(Rest)==1,"healthy minute static poll never recontacts rate-limited REST");
        var missingRemainingClock=new ManualClock(Epoch);
        var missingRemaining=new Transport(()=>Status(404),()=>{
            var resp=Status(429);resp.Headers.TryAddWithoutValidation("X-RateLimit-Reset",Epoch.AddMinutes(39).ToUnixTimeSeconds().ToString());return resp;
        },()=>MirrorDoc("v1.5.0"));
        using var uMissing=new UpdateManager(Installed,Path.Combine(root,"rate-reset-without-remaining"),missingRemaining,timeProvider:missingRemainingClock);
        await CheckOnce(uMissing);missingRemainingClock.Advance(TimeSpan.FromMinutes(5));
        await CheckOnce(uMissing);Check(missingRemaining.Count(Rest)==1,"429 reset honored conservatively even when intermediary omitted remaining header");
    }
    // Remaining deterministic schedule testing is provided by the independent fake clock.
    static async Task<int> Main(string[] args){
        try{
            if(args.Length>0&&args[0]=="--live")return await Live(args);
            if(args.Length!=1)throw new ArgumentException("Usage: UpdateSourceChecks <new scratch output dir>");
            root=Path.GetFullPath(args[0]);if(Directory.Exists(root)||File.Exists(root))throw new InvalidOperationException("choose a new unused output path");Directory.CreateDirectory(root);
            await MainMatrix();await MirrorRedirectSecurity();await SimulatedDownload();await PollingAndCaching();await FailureBackoff();await RestRateLimitPersistence();
            Console.WriteLine($"{count} independent source/download checks passed. No installer launched.");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    sealed class Recorder:IProgress<UpdateCheckProgress>{public List<UpdateCheckProgress> Items{get;}=[];public void Report(UpdateCheckProgress value)=>Items.Add(value);}
    sealed class ManualClock(DateTimeOffset start):TimeProvider{
        DateTimeOffset now=start;
        public override DateTimeOffset GetUtcNow()=>now;
        public void Advance(TimeSpan duration)=>now+=duration;
    }
    sealed class Transport(Func<HttpResponseMessage> raw,Func<HttpResponseMessage> rest,Func<HttpResponseMessage> mirror):HttpMessageHandler{
        public Func<HttpResponseMessage> RawResponse=raw,RestResponse=rest,MirrorResponse=mirror;
        public Func<HttpResponseMessage> Download=()=>Status(404);
        public Func<HttpRequestMessage,HttpResponseMessage>? RawForRequest;
        public Func<HttpResponseMessage> CdnResponse=()=>Status(404);
        public Func<HttpRequestMessage,HttpResponseMessage>? CdnForRequest;
        public readonly ConcurrentQueue<(string? Etag,bool NoCache)> RawRequests=new();
        public readonly ConcurrentQueue<string> Requests=new();
        public int Count(string uri)=>Requests.Count(x=>x==uri);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            token.ThrowIfCancellationRequested();string uri=request.RequestUri!.AbsoluteUri;Requests.Enqueue(uri);
            if(uri==Raw){RawRequests.Enqueue((request.Headers.IfNoneMatch.FirstOrDefault()?.Tag,request.Headers.CacheControl?.NoCache==true));return Task.FromResult(RawForRequest?.Invoke(request)??RawResponse());}
            if(uri==Rest)return Task.FromResult(RestResponse());
            if(uri==Mirror)return Task.FromResult(MirrorResponse());
            if(uri.StartsWith(MirrorCdn+"?",StringComparison.Ordinal))return Task.FromResult(CdnForRequest?.Invoke(request)??CdnResponse());
            if(uri.StartsWith(UpdateManager.GitHub+"/releases/download/",StringComparison.Ordinal)||uri.StartsWith(UpdateManager.Gitee+"/releases/download/",StringComparison.Ordinal))return Task.FromResult(Download());
            throw new InvalidOperationException("Unexpected request (even fake HTTP): "+uri);
        }
    }
}