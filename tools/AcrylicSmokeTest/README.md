# Acrylic smoke test

Requires Windows 11 and .NET 8. Runs the actual runtime host and box renderer with in-memory boxes and an isolated temporary data directory. It does not change saved user settings or take over the real Explorer icon view.

From the repository root:

```powershell
# Animated red/blue stripes behind two standalone box renderers (7 seconds).
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release

# Exercise DesktopSurfaceManager creation, separated icon/backdrop/foreground
# parents, hide/show and refresh three times. Uses a synthetic Explorer parent
# and icon view owned by this process.
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release -- --manager

# Real desktop background, full-monitor host and two Show Desktop transitions.
# Temporarily minimizes application windows and restores them afterwards.
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release -- --wallpaper --full-monitor --desktop-cycle

# Validate physical pointer hover expansion and exit collapse (11 seconds).
# Restores the cursor and minimized application windows after completion.
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release -- --wallpaper --full-monitor --interaction
```

The program prints its evidence directory under `%TEMP%/CrabDesk-AcrylicSmokeTest`. It uses the production standalone foreground path and defers its first bitmap until desktop attachment. Its Windows compatibility manifest enables layered child windows. Inspect screenshots for live background blur, sharp titles, rounded edges, and correct expanded/collapsed geometry. The pointer classification should be true when the test boxes are unobscured. `--interaction` fails if the physical pointer cannot expand box B, if leaving does not collapse it, or if its hover timer remains active after collapse.

The default visual probe uses fixed screen coordinates near `(610,275)` and requires enough visible screen space. It does not provide mixed-DPI hardware coverage. `--desktop-cycle` is intended for use with `--wallpaper`.

## Acrylic regression checks

Enable Windows transparency effects. Keep the test windows unobstructed and the pointer outside the capture area. Run each mode separately.

```powershell
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release -r win-x64 -- --background-controls
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Release -r win-x64 -- --widget-popup-cards
```

`--background-controls` uses an 800 × 460 pattern at screen position (570, 210). It checks box and Note widget blur at 0, 25, 50, 75 and 100, opacity, independent widget overrides, and the widget center with a sharp foreground marker. It saves 12 PNGs in the printed evidence directory. The probe fails if its reference stripes are missing.

`--widget-popup-cards` checks the Todo and Lyrics cards over a centered pattern, comparing stripe contrast with and without acrylic. It writes to `%TEMP%/CrabDesk-WidgetPopupCards`. A window covering the reference stripes invalidates the check.

To compare against the previous Win2D factory, build the optional reference into the tool and run both factories on the same display. Compare matching PNGs in the two evidence directories. The final build restores the default dependency graph.

```powershell
$project = 'tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj'
$probe = 'tools/AcrylicSmokeTest/bin/Release/net8.0-windows10.0.19041.0/win-x64/CrabDesk.AcrylicSmokeTest.exe'
dotnet build $project -c Release -r win-x64 -p:CompareWin2D=true
& $probe --background-controls --win2d
dotnet build $project -c Release -r win-x64
& $probe --background-controls
```

## Inter-box blur experiment

```powershell
dotnet run --project tools/AcrylicSmokeTest/AcrylicSmokeTest.csproj -c Debug -- --overlap
```

Uses two overlapping synthetic boxes, without changing the user's desktop or
settings. `overlap.png` should show a sharp upper title and a blurred covered
portion of the lower title. Prints median/p95 of 20 warmed-up two-box render
frames (CPU drawing/upload submission, not end-to-end display latency).
Run separately from the other smoke modes. Temporarily displays a topmost
pattern source; it closes automatically after three seconds.
