# Desktop UX regressions

From the checkout root:

    dotnet run --project tests/ESP32CubeMX.UxChecks -c Release

Uses the actual Avalonia MainWindow, the production theme, Skia rendering and scoped keyboard/mouse input. Covers three logical window sizes, ESP picker search/selection, seven navigation destinations, mixed-language paths, clock draft keyboard handling, linked synthetic EDA/assistant/Undo/Redo protections, invalid project session preservation, and power estimates. No board is needed.

For an independent test of an actual compiled Windows executable, use a Python 3 environment containing pywin32 and comtypes (verified with comtypes 1.4.13):

    powershell -File tests/ESP32CubeMX.UxChecks/NativeClockWindow.ps1 -Exe path/to/ESP32CubeMX.exe -Python path/to/python.exe

Uses Windows UI Automation 3 against only its own child process. Writes a disposable .espmx in the temporary directory, prints its location and verifies disk contents. Covers valid clock edits, unreadable JSON and unsupported project-version launch recovery. Does not send system-wide input or flash hardware. The application may perform its usual configured startup update check.