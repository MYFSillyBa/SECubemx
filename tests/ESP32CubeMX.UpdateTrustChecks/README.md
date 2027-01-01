# Windows update trust regression

This executable performs read-only Authenticode inspection of a real publisher-signed PE EXE and a real unsigned PE installer. It uses a new scratch directory for all fake download/state/cache and tampered-copy tests. It does not launch installers, change Windows security settings, or access the installed application's update state.

For example, in PowerShell on a machine with supported .NET SDK and a locally accessible signed executable and a built unsigned installer:

```powershell
$trusted = (Get-Command dotnet.exe).Source
$unsigned = (Resolve-Path 'dist/v1.6.0/ESP32CubeMX-Setup.exe').Path
$out = Join-Path ([IO.Path]::GetTempPath()) ('secubemx-update-trust-'+[Guid]::NewGuid())
dotnet run --project tests/ESP32CubeMX.UpdateTrustChecks -c Release -- $out $trusted $unsigned
```

A signed candidate must really be Authenticode-trusted on the machine (normal OS policy, trust chain and revocation checks apply). A change to its scratch copy must fail signature validation even when the comparison digest matches the changed copy. The unsigned fixture must remain unsigned and must never be invoked. Do not place an `ESP32CubeMX.exe` beside this test runner: it checks that absence to make reaching any real installation launch impossible. No fixture paths or workloads are hard-coded into the program.