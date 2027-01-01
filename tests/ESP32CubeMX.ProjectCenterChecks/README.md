# Project center regression

Run from the repository with an independent folder and existing ESP-IDF 5.5.x:

```powershell
dotnet run --project tests/ESP32CubeMX.ProjectCenterChecks -c Release -- D:\secubemx-test D:\Espressif\frameworks\esp-idf-v5.5.4
```

A unique fixture directory contains generated configuration files, the isolated recent-projects JSON and genuine headless Skia screenshots of the project center. The suite drives real Avalonia buttons and verifies changed disk content, cancellation, undo, recent history and file preservation. Generation uses the production generator without flashing or accessing a real hardware target. It does not run an installer.
