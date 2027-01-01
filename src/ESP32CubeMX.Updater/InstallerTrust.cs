using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ESP32CubeMX.Updater;

public enum InstallerSignatureStatus { Unsigned, Trusted, Invalid, Unavailable }

// SHA-256 answers whether the file matches the release metadata. Authenticode
// answers whether Windows validates a publisher signature. Neither bypasses
// Attachment Manager, reputation, UAC or the final normal shell invocation.
public sealed record InstallerInspection(bool IntegrityVerified, InstallerSignatureStatus Signature, string? Publisher, string? Detail);

internal static class InstallerTrust
{
    // Microsoft WINTRUST_ACTION_GENERIC_VERIFY_V2.
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private const uint NoSignature = 0x800B0100;
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public uint Size;
        public IntPtr FilePath, FileHandle, KnownSubject;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyData, SIPClientData;
        public uint UIChoice, RevocationChecks, UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData, URLReference;
        public uint ProviderFlags, UIContext;
        public IntPtr SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    private static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    private static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider,uint signer,int counterSigner,uint counterSignerIndex);
    [DllImport("wintrust.dll", ExactSpelling=true)]
    private static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer,uint index);
    // Prefix layouts from the Windows SDK headers, sufficient for the verified
    // signer's certificate pointer and DER data.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertPrefix { public uint Size; public IntPtr Certificate; }
    [StructLayout(LayoutKind.Sequential)]
    private struct CertContextPrefix { public uint Encoding; public IntPtr Der; public uint Length; }
    private static string? yyzfbz(IntPtr state)
    {
        if(state==IntPtr.Zero)return null;
        IntPtr provider=WTHelperProvDataFromStateData(state);
        if(provider==IntPtr.Zero)return null;
        IntPtr signer=WTHelperGetProvSignerFromChain(provider,0,0,0);
        if(signer==IntPtr.Zero)return null;
        IntPtr certificate=WTHelperGetProvCertFromChain(signer,0);
        if(certificate==IntPtr.Zero)return null;
        var verified=Marshal.PtrToStructure<ProviderCertPrefix>(certificate);
        if(verified.Certificate==IntPtr.Zero)return null;
        var shangxiawen=Marshal.PtrToStructure<CertContextPrefix>(verified.Certificate);
        if(shangxiawen.Der==IntPtr.Zero||shangxiawen.Length==0||shangxiawen.Length>4*1024*1024)return null;
        var zijie=new byte[(int)shangxiawen.Length];
        Marshal.Copy(shangxiawen.Der,zijie,0,zijie.Length);
        using var cert=X509CertificateLoader.LoadCertificate(zijie);
        return cert.Subject;
    }

    public static InstallerInspection VerifyWindows(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new(true, InstallerSignatureStatus.Unavailable, null, "Authenticode verification requires Windows.");
        IntPtr mingcheng=IntPtr.Zero, wenjian=IntPtr.Zero;
        try
        {
            // Require a real PE. A broken signature table or corrupt file is not
            // transformed into the explicitly supported 'unsigned' case.
            bool unsignedPe;
            using (var shujuliu=System.IO.File.OpenRead(path))
            using (var pe=new PEReader(shujuliu))
            {
                var toubu=pe.PEHeaders.PEHeader;
                if(toubu is null || pe.PEHeaders.IsDll) return new(true,InstallerSignatureStatus.Invalid,null,"安装包不是有效的可执行文件。");
                var certificates=toubu.CertificateTableDirectory;
                unsignedPe=certificates.Size==0&&certificates.RelativeVirtualAddress==0;
            }
            mingcheng=Marshal.StringToCoTaskMemUni(System.IO.Path.GetFullPath(path));
            var xinxi=new FileInfo { Size=(uint)Marshal.SizeOf<FileInfo>(), FilePath=mingcheng };
            wenjian=Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
            Marshal.StructureToPtr(xinxi,wenjian,false);
            // No UI during inspection only. Check revocation and MOTW policy;
            // execution subsequently goes through ShellExecute as usual.
            var shuju=new TrustData { Size=(uint)Marshal.SizeOf<TrustData>(), UIChoice=2,
                RevocationChecks=1, UnionChoice=1, File=wenjian, StateAction=1,
                ProviderFlags=0x80|0x2000|0x4000 };
            var caozuo=GenericVerifyV2;
            int zhuangtaiXinxi;
            string? publisher=null;
            try
            {
                zhuangtaiXinxi=WinVerifyTrust(new IntPtr(-1),ref caozuo,ref shuju);
                if(zhuangtaiXinxi==0)publisher=yyzfbz(shuju.StateData);
            }
            finally { shuju.StateAction=2; WinVerifyTrust(new IntPtr(-1),ref caozuo,ref shuju); }
            if(zhuangtaiXinxi==0)
                return string.IsNullOrWhiteSpace(publisher)
                    ? new(true,InstallerSignatureStatus.Unavailable,null,"Windows 未返回可识别的发布者。")
                    : new(true,InstallerSignatureStatus.Trusted,publisher,null);
            if(unchecked((uint)zhuangtaiXinxi)==NoSignature&&unsignedPe)
                return new(true,InstallerSignatureStatus.Unsigned,null,"安装包未作 Authenticode 数字签名。");
            return new(true,InstallerSignatureStatus.Invalid,null,$"Windows 无法验证安装包的发布者签名 (0x{unchecked((uint)zhuangtaiXinxi):X8})。");
        }
        catch(BadImageFormatException)
        {
            return new(true,InstallerSignatureStatus.Invalid,null,"安装包不是有效的 Windows 可执行文件。");
        }
        catch(Exception yichang) when(yichang is IOException or UnauthorizedAccessException or CryptographicException or DllNotFoundException or EntryPointNotFoundException or ArgumentException)
        {
            return new(true,InstallerSignatureStatus.Unavailable,null,"无法完成 Windows 发布者验证。");
        }
        finally
        {
            if(wenjian!=IntPtr.Zero)Marshal.FreeHGlobal(wenjian);
            if(mingcheng!=IntPtr.Zero)Marshal.FreeCoTaskMem(mingcheng);
        }
    }
}
