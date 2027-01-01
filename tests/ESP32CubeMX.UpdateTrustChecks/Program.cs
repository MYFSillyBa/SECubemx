using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ESP32CubeMX.Updater;

if(!OperatingSystem.IsWindows()||args.Length!=3){
    Console.Error.WriteLine("Usage on Windows: UpdateTrustChecks <new empty output path> <trusted Authenticode EXE> <unsigned PE installer>");
    return 2;
}
var root=Path.GetFullPath(args[0]);
if(Directory.Exists(root)||File.Exists(root))throw new InvalidOperationException("Choose a new unused output path; existing paths are never cleared.");
Directory.CreateDirectory(root);
if(File.Exists(Path.Combine(AppContext.BaseDirectory,"ESP32CubeMX.exe")))
    throw new InvalidOperationException("Unsafe test setup: installer launch precondition could be satisfied.");
var signed=Path.GetFullPath(args[1]);var unsigned=Path.GetFullPath(args[2]);
int pass=0;
void Check(bool b,string message){if(!b)throw new Exception("FAIL "+message);Console.WriteLine("PASS "+message);pass++;}
string Sha(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
ReleaseUpdate Release(string path,string version="1.6.0")=>new("v"+version,Version.Parse(version),"QA",false,new FileInfo(path).Length,Sha(path),true);
void Inspect(string path, InstallerSignatureStatus expected){
    var i=UpdateManager.InspectInstaller(Release(path),path);
    Console.WriteLine(JsonSerializer.Serialize(new {fixture=Path.GetFileName(path),inspection=i}));
    Check(i.IntegrityVerified&&i.Signature==expected,"real Windows signature classification "+expected+" "+Path.GetFileName(path));
    if(expected==InstallerSignatureStatus.Trusted)Check(!string.IsNullOrWhiteSpace(i.Publisher),"trusted publisher populated");
}
Inspect(unsigned,InstallerSignatureStatus.Unsigned);
Inspect(signed,InstallerSignatureStatus.Trusted);
var tamperedSigned=Path.Combine(root,"tampered-signed.exe");
File.Copy(signed,tamperedSigned);
using(var f=new FileStream(tamperedSigned,FileMode.Open,FileAccess.ReadWrite)){f.Position=4096;var b=f.ReadByte();f.Position=4096;f.WriteByte((byte)(b^1));}
Inspect(tamperedSigned,InstallerSignatureStatus.Invalid);
var malformed=Path.Combine(root,"not-a-PE.exe");File.WriteAllText(malformed,"not executable");
Inspect(malformed,InstallerSignatureStatus.Invalid);
var original=Release(unsigned);var badHash=original with{Sha256=new string('0',64)};var badSize=original with{Size=original.Size-1};
Check(!UpdateManager.InspectInstaller(badHash,unsigned).IntegrityVerified,"digest mismatch rejected before signature");
Check(!UpdateManager.InspectInstaller(badSize,unsigned).IntegrityVerified,"size mismatch rejected");
Check(!UpdateManager.InspectInstaller(original,Path.Combine(root,"not-there.exe")).IntegrityVerified,"missing file rejected");
var home=Path.Combine(root,"state-safe");
using(var u=new UpdateManager(new Version(1,5,0),home,new Fake([]))){
    u.Schedule(original);
    string state=Path.Combine(home,"state.json");var before=Sha(state);
    void NoAuthorization(ReleaseUpdate r,string path,string kind){
        try{u.Install(r,path);throw new Exception("install must reject missing click authorization");}
        catch(InvalidOperationException e){Check(e.Message.Contains("确认")&&e.Message.Contains("重启"),kind+" requires explicit Restart and update confirmation before launch");}
        Check(Sha(state)==before&&u.Scheduled==original,kind+" no-click refusal preserves scheduled state");
    }
    NoAuthorization(original,unsigned,"unsigned");
    NoAuthorization(Release(signed),signed,"trusted");
    try{u.Install(badHash,unsigned);throw new Exception("install accepted mismatched hash");}
    catch(IOException){Check(Sha(state)==before,"mismatched hash refused without mutating state");}
    // Do not invoke a confirmed installer, even in an isolated runner.
    // Actual WinVerifyTrust invalid-signature evidence is checked above and UI action requests separately.
    Check(UpdateManager.InspectInstaller(Release(tamperedSigned),tamperedSigned).Signature==InstallerSignatureStatus.Invalid,"matching digest does not authorize a tampered publisher signature");
    Check(UpdateManager.InspectInstaller(Release(malformed),malformed).Signature==InstallerSignatureStatus.Invalid,"matching digest does not authorize invalid executable");
    // Explicit confirmation negative tests use only intentionally non-executable text / non-existent fixtures.
    // No legitimate PE, trusted or unsigned installer is invoked with authorization.
    void ConfirmedInvalid(ReleaseUpdate r,string file,string label){
        if(File.Exists(file)&&!File.ReadAllText(file).StartsWith("not executable",StringComparison.Ordinal))
            throw new InvalidOperationException("Unsafe authorized test fixture: expected plain text, not a PE");
        try{u.Install(r,file,installationConfirmed:true);throw new Exception("invalid fixture accepted");}
        catch(IOException){Check(Sha(state)==before,label+" still rejected with explicit authorization");}
    }
    ConfirmedInvalid(Release(malformed) with{Sha256=new string('0',64)},malformed,"plain text with wrong hash");
    ConfirmedInvalid(Release(malformed),malformed,"matching hash but no valid PE/signature");
    ConfirmedInvalid(original,Path.Combine(root,"nonexistent-authorized-fixture.exe"),"nonexistent file");
}
void WriteState(string home,ReleaseUpdate? scheduled,ReleaseUpdate? installing){
    Directory.CreateDirectory(home);
    File.WriteAllText(Path.Combine(home,"state.json"),JsonSerializer.Serialize(new{StartupCheckEnabled=true,Scheduled=scheduled,Installing=installing}));
}
var pendingHome=Path.Combine(root,"interrupted");
WriteState(pendingHome,null,original);
using(var u=new UpdateManager(new Version(1,5,0),pendingHome,new Fake([]))){
    Check(u.RecoveredInterruptedInstall&&!u.HasCompletedUpdate&&u.Scheduled?.Tag==original.Tag,"interrupted install returns to Scheduled, not complete");
    Check(u.CompletedUpdateTag is null,"interrupted install must not expose a completed release notes tag");
    var next=await u.CheckStartupAsync();
    Check(next?.Tag==original.Tag,"startup exposes Scheduled for choice; not execution");
}
using(var u=new UpdateManager(new Version(1,5,0),pendingHome,new Fake([]))){
    Check(!u.RecoveredInterruptedInstall&&u.Scheduled?.Tag==original.Tag,"recovered state persisted; no repeating Installing flag");
    u.ClearScheduled();
}
using(var u=new UpdateManager(new Version(1,5,0),pendingHome,new Fake([])))
    Check(u.Scheduled is null&&!u.HasCompletedUpdate,"cancelled Scheduled stays cleared on reopen");
var later=original with {Tag="v1.6.1",Version=new Version(1,6,1)};
var mergeHome=Path.Combine(root,"merge");
WriteState(mergeHome,later,original);
using(var u=new UpdateManager(new Version(1,5,0),mergeHome,new Fake([])))
    Check(u.RecoveredInterruptedInstall&&u.Scheduled?.Tag==later.Tag,"newer scheduled release preserved when recovering an older interrupted install");
var completeHome=Path.Combine(root,"completed");WriteState(completeHome,original,original);
using(var u=new UpdateManager(new Version(1,6,0),completeHome,new Fake([]))){
    Check(u.HasCompletedUpdate&&u.CompletedUpdateNotes=="QA"&&u.Scheduled is null,"actual newer version satisfies completion; stale Scheduled removed");
    Check(u.CompletedUpdateTag==original.Tag,"actual completed release exposes exact tag for trusted full notes link");
    u.AcknowledgeCompletedUpdate();
}
using(var u=new UpdateManager(new Version(1,6,0),completeHome,new Fake([])))Check(!u.HasCompletedUpdate&&u.CompletedUpdateTag is null,"completion acknowledgement persisted and completed notes tag cleared");
var fixture=Path.Combine(root,"fake-network-bytes.bin");File.WriteAllBytes(fixture,[1,9,2,4,8]);var goodBytes=File.ReadAllBytes(fixture);
var fakeRelease=Release(fixture);
var cacheHome=Path.Combine(root,"cache-live");
using(var http=new Fake(goodBytes))
using(var u=new UpdateManager(new Version(1,5,0),cacheHome,http)){
    Check(u.CachedInstaller(fakeRelease)==null,"absent cache");
    var path=await u.DownloadAsync(fakeRelease);
    Check(http.Calls==1&&u.CachedInstaller(fakeRelease)==path&&UpdateManager.Verify(fakeRelease,path),"download hash verified and cached");
    Check(File.ReadAllText(path+":Zone.Identifier").Contains("ZoneId=3"),"fresh download retains Internet security zone");
    File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=4\r\n");
    var before=File.ReadAllText(path+":Zone.Identifier");
    var same=await u.DownloadAsync(fakeRelease);
    Check(same==path&&http.Calls==1&&File.ReadAllText(path+":Zone.Identifier")==before,"cached download keeps stronger Restricted zone");
    File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=2\r\n");
    await u.DownloadAsync(fakeRelease);
    Check(http.Calls==1&&File.ReadAllText(path+":Zone.Identifier").Contains("ZoneId=3"),"weaker zone upgraded to Internet");
    File.Delete(path+":Zone.Identifier"); // Test-owned stream only; simulate a lost MOTW.
    await u.DownloadAsync(fakeRelease);
    Check(http.Calls==1&&File.ReadAllText(path+":Zone.Identifier").Contains("ZoneId=3"),"missing cached mark restored");
    File.WriteAllBytes(path,[8,8,8,8,8]);
    Check(u.CachedInstaller(fakeRelease)==null,"same-size poisoned cache cannot be reused");
    await u.DownloadAsync(fakeRelease);
    Check(http.Calls==2&&u.CachedInstaller(fakeRelease)==path&&UpdateManager.Verify(fakeRelease,path),"poisoned cache replaced only by hash-verified bytes");
}
var failHome=Path.Combine(root,"bad-network");
using(var http=new Fake([8,8,8,8,8]))
using(var u=new UpdateManager(new Version(1,5,0),failHome,http)){
    try{await u.DownloadAsync(fakeRelease);throw new Exception("wrong bytes accepted");}
    catch(IOException){Check(http.Calls==2&&u.CachedInstaller(fakeRelease)==null&&!Directory.EnumerateFiles(failHome,"*.part",SearchOption.AllDirectories).Any(),"both mirrors bad bytes rejected and partial files removed");}
}
var cancelHome=Path.Combine(root,"cancel-in-flight");
using(var http=new SlowTransport())
using(var u=new UpdateManager(new Version(1,5,0),cancelHome,http))
using(var cancel=new CancellationTokenSource()){
    var load=u.DownloadAsync(fakeRelease,token:cancel.Token);
    await http.Stream.SecondRead.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Check(Directory.EnumerateFiles(cancelHome,"*.part",SearchOption.AllDirectories).Any(),"cancellation fixture actually began writing a temporary download");
    cancel.Cancel();
    try{await load;throw new Exception("download ignored cancellation");}
    catch(OperationCanceledException){Check(http.Calls==1&&u.CachedInstaller(fakeRelease)==null&&!Directory.EnumerateFiles(cancelHome,"*.part",SearchOption.AllDirectories).Any()&&u.Scheduled is null,"in-flight cancellation stops before other mirror, clears partial file and leaves no scheduled install");}
}
Console.WriteLine($"{pass} independent checks passed. No installer launched.");
return 0;
class Fake(byte[] bytes):HttpMessageHandler{
    public int Calls{get;private set;}
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        Calls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)});
    }
}
sealed class SlowTransport:HttpMessageHandler{
    public readonly SlowStream Stream=new();
    public int Calls{get;private set;}
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        Calls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(Stream)});
    }
}
sealed class SlowStream:Stream{
    bool first=true;
    public readonly TaskCompletionSource SecondRead=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public override bool CanRead=>true;
    public override bool CanSeek=>false;
    public override bool CanWrite=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Flush()=>throw new NotSupportedException();
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){
        if(first){first=false;new byte[]{1,9}.CopyTo(buffer);return 2;}
        SecondRead.TrySetResult();await Task.Delay(Timeout.InfiniteTimeSpan,token);return 0;
    }
}
