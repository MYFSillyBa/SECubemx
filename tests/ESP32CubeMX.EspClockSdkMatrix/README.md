# Independent ESP clock/SDK regression

This executable compares SECubemx against the actual `components/esp_hw_support/port/<target>/Kconfig.rtc` of each supplied official ESP-IDF checkout. It checks exposed clocks, supported/unsupported targets, selected-source-dependent RTC calibration limits, rejection without partial mutation, real user persistence and regenerating existing projects. Also covers DFS vs boot frequencies, fixed S3 vs selectable ESP32 crystals, SDK defaults, flash/PSRAM dependencies and reciprocal GPTimer integer target/prescaler edits.

Supply at least one ESP-IDF 5.5.x SDK. Extra SDK versions extend target and range coverage; unavailable targets are explicit negatives. The output folder must be new/empty. For example, from the repository root set IDF_PATH to your 5.5.x checkout and IDF_52_PATH / IDF_61_PATH to optional installed SDKs:

```powershell
dotnet run --project tests/ESP32CubeMX.EspClockSdkMatrix -c Release -- artifacts/new-esp-clock-run "$env:IDF_52_PATH" "$env:IDF_PATH" "$env:IDF_61_PATH"
```

Outputs a machine-readable `matrix.json`, disposable user projects, and `sdk-build-firmware`, which can be passed to normal ESP-IDF build tools to check the final `build/config/sdkconfig.h`, ELF and BIN. The regression itself does not download tools, flash hardware or measure oscillator frequencies.
