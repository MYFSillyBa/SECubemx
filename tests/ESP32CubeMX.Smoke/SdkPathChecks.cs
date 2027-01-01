using System.Text.Json;
using ESP32CubeMX.Core;

internal static class SdkPathChecks
{
    public static int Run(string output)
    {
        int checks=0;
        void Check(bool pass,string label)
        {
            if(!pass)throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
            checks++;
        }
        // Separate disposable directories prevent tests from modifying actual IDF installations.
        string root=Path.Combine(output,"sdk-path-checks",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string Fixture(string path,string? version)
        {
            Directory.CreateDirectory(Path.Combine(path,"tools"));
            File.WriteAllText(Path.Combine(path,"tools","idf.py"),"# test marker only");
            if(version is not null)File.WriteAllText(Path.Combine(path,"version.txt"),version);
            return path;
        }
        void CmakeMarker(string path,Version version)
        {
            string cmake=Path.Combine(path,"tools","cmake");
            Directory.CreateDirectory(cmake);
            File.WriteAllText(Path.Combine(cmake,"version.cmake"),$"set(IDF_VERSION_MAJOR {version.Major})\nset(IDF_VERSION_MINOR {version.Minor})\nset(IDF_VERSION_PATCH {version.Build})\n");
        }
        string? Find(string location,string version)=>EspIdfInstaller.FindInstalledIdfPath(location,version);
        string baseDir=Path.Combine(root,"mixed");
        string older=Fixture(Path.Combine(baseDir,"frameworks","esp-idf-v5.5.4"),"v5.5.4");
        Check(Find(baseDir,"v5.5.4")==older,"EIM legacy frameworks direct layout");
        Check(Find(baseDir,"v6.1.1")==null,"EIM cannot substitute an older supported SDK when requested release is absent");
        string expected=EspIdfInstaller.ExpectedIdfPath(baseDir,"v6.1.1");
        Fixture(expected,null);
        Check(Find(baseDir,"v6.1.1")==null,"EIM ignores partial expected SDK without readable version");
        Fixture(expected,"v5.5.4");
        Check(Find(baseDir,"v6.1.1")==null,"EIM ignores mismatched release in expected directory");
        string nested=Fixture(Path.Combine(baseDir,"frameworks","new","esp-idf"),"v6.1.1");
        Check(Find(baseDir,"6.1.1")==nested,"EIM fallback uses matching numeric version in nested framework");
        Fixture(expected,"v6.1.1");
        Check(Find(baseDir,"v6.1.1")==expected,"EIM exact configured location takes precedence over legacy matches");
        string direct=Fixture(Path.Combine(root,"direct"),"v5.2.7");
        Check(Find(direct,"v5.2.7")==direct,"existing root is itself a complete SDK layout");
        string nestedRoot=Path.Combine(root,"nested");
        string nestedSdk=Fixture(Path.Combine(nestedRoot,"installed","esp-idf"),"v5.5.4");
        Check(Find(nestedRoot,"v5.5.4")==nestedSdk,"legacy nested installation root");
        string directChildRoot=Path.Combine(root,"direct-child");
        string directChild=Fixture(Path.Combine(directChildRoot,"esp-idf-v5.5.4"),"v5.5.4");
        Check(Find(directChildRoot,"v5.5.4")==directChild,"shared discovery supports direct SDK child");
        Check(Find(baseDir,"latest")==null,"branch alias never inferred from unrelated installed numeric release");
        string alias=Fixture(EspIdfInstaller.ExpectedIdfPath(baseDir,"latest"),"v6.1.1");
        Check(Find(baseDir,"latest")==alias,"alias accepted only at EIM configured destination");
        string branch=Fixture(EspIdfInstaller.ExpectedIdfPath(baseDir,"release/v5.5"),"v6.1.1");
        Check(Find(baseDir,"release/v5.5")==null,"release branch rejects mismatched major/minor");
        Fixture(branch,"v5.5.7");
        Check(Find(baseDir,"release/v5.5")==branch,"configured release branch accepts matching series");
        Check(Find(baseDir,"v6.1.1-rc1")==null,"different release tag not confused with inferred numeric stable version");
        string rc=Fixture(EspIdfInstaller.ExpectedIdfPath(baseDir,"v6.1.1-rc1"),"v6.1.1");
        Check(Find(baseDir,"v6.1.1-rc1")==rc,"prerelease CMake numeric marker accepted at configured tagged destination");
        string suffixRoot=Path.Combine(root,"explicit-suffix");
        string mislabeled=Fixture(EspIdfInstaller.ExpectedIdfPath(suffixRoot,"v6.1.1"),"v6.1.1-rc2");
        Check(Find(suffixRoot,"v6.1.1")==null,"explicit prerelease metadata cannot masquerade as stable at expected location");
        string differentTagRoot=Path.Combine(root,"different-suffix");
        Fixture(EspIdfInstaller.ExpectedIdfPath(differentTagRoot,"v6.1.1-rc1"),"v6.1.1-rc2");
        Check(Find(differentTagRoot,"v6.1.1-rc1")==null,"explicitly reported different prerelease rejected even at configured location");
        Check(Find(suffixRoot,"v6.1.1-rc2")==mislabeled,"exact reported prerelease tag recognized in legacy layout");
        string bothRoot=Path.Combine(root,"both-markers");
        string both=Fixture(EspIdfInstaller.ExpectedIdfPath(bothRoot,"v6.1.1"),"v6.1.1-rc2");
        CmakeMarker(both,new(6,1,1));
        Check(SdkRunner.ReadVersion(both)=="v6.1.1","usual discovery preserves historical CMake-first version behavior");
        Check(Find(bothRoot,"v6.1.1")==null,"installer detects additional explicit prerelease marker despite numeric CMake marker");
        Check(Find(bothRoot,"v6.1.1-rc2")==both,"matching explicit prerelease read from coexisting text marker");
        Fixture(both,"v5.5.4");
        Check(Find(bothRoot,"v6.1.1")==null&&Find(bothRoot,"v5.5.4")==null,"installer rejects conflicting numeric CMake and text version markers");
        Fixture(both,"v6.1.1");
        Check(Find(bothRoot,"v6.1.1")==both,"matching numeric CMake and text markers accepted");
        Check(File.ReadAllText(Path.Combine(older,"version.txt"))=="v5.5.4","SDK path discovery does not alter old installation");

        const string idfVar="IDF_PATH",toolsVar="IDF_TOOLS_PATH";
        string? oldIdf=Environment.GetEnvironmentVariable(idfVar),oldTools=Environment.GetEnvironmentVariable(toolsVar);
        string registrations=Path.Combine(root,"registry");
        Directory.CreateDirectory(registrations);
        string registered=Fixture(Path.Combine(root,"registered"),"v6.1.1");
        string registrationFile=Path.Combine(registrations,"eim_idf.json");
        string json=JsonSerializer.Serialize(new {idfInstalled=new[]{new {path=registered},new {path=direct}}});
        File.WriteAllText(registrationFile,json);
        try
        {
            // Process-local only; no persistent environment/settings edits.
            Environment.SetEnvironmentVariable(idfVar,direct+Path.DirectorySeparatorChar);
            Environment.SetEnvironmentVariable(toolsVar,registrations);
            var installations=SdkRunner.DiscoverAll();
            Check(installations.First().Path==direct,"explicit IDF_PATH priority retained even when older and trailing separator differs");
            Check(installations.Count(s=>string.Equals(s.Path,direct,StringComparison.OrdinalIgnoreCase))==1,"same SDK path normalized across explicit path and legacy registration");
            Check(installations.Any(s=>s.Path==registered&&s.Version=="v6.1.1"),"IDF_TOOLS_PATH legacy registration still discovered");
            Check(File.ReadAllText(registrationFile)==json,"registration files used read-only");
        }
        finally
        {
            Environment.SetEnvironmentVariable(idfVar,oldIdf);
            Environment.SetEnvironmentVariable(toolsVar,oldTools);
        }
        return checks;
    }
}
