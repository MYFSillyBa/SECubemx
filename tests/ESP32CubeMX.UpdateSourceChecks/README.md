# Independent update-source regression

Run from the repository root, choosing a previously unused scratch directory:

~~~powershell
dotnet run --project tests/ESP32CubeMX.UpdateSourceChecks -c Release -- artifacts/new-update-source-run
~~~

The deterministic HTTP/time matrix checks official static/REST/mirror selection,
strict manifest shape and trusted paths, ETag/304 behavior, stale and malformed
releases, real download digest verification, manual caching, minute polling,
failure backoff, and rate-limit deadlines across restarts. It never launches an
installer or modifies the normal installed application's update state.

The optional live mode simulates only REST service unavailability while
requesting the actual fixed official static manifest and published installer.
Provide an independently verified public tag, expected SHA-256 and exact byte
length, and one of the allowed simulated REST error codes: 403, 429, 503.
The installed version must be older. It performs no installation.

~~~text
--live <new scratch directory> <installed X.Y.Z> <public vX.Y.Z> <expected SHA> <exact byte length> <simulated REST code>
~~~
