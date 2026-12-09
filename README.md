# Spire Ink

A Windows tool that converts a picture into mouse strokes for the Slay the Spire 2 map. Everything runs locally. It uses WPF, the .NET Framework and Win32 mouse input. No game files are modified.

## Build

On Windows 10 or 11 with .NET Framework 4.8, run these commands from the repository root in PowerShell.

```powershell
.\Source\build.cmd
.\SpireInk.exe
```

The build script uses the .NET Framework C# compiler. There are no packages to restore.

## Draw

1. Open a PNG or JPEG, drop a file onto the window, or paste an image with Ctrl+V. The example button generates a test raster and traces it through the same pipeline.
2. Start with **Illustration**, **Medium**, and **480 px**. Try a larger size if facial features merge. Check the result with **Replay** or **Save PNG**.
3. Select **Open practice pad** to try the actual mouse controls in a blank window.
4. In the game, open the map and leave both the quill and eraser deselected. Point at a clear area away from nodes, toolbars and edges.
5. Press **F7** to preview, move to position the drawing, then press **F8** and leave the mouse still. **F9** cancels. The preview checks window bounds only. It cannot detect the map or UI controls.

Switching windows or moving the pointer off course cancels playback. Completed marks stay on the map. A low frame rate can merge or skip samples. Try Careful speed if the actual drawing has fewer details than the preview. The game determines line width, color and co-op visibility.

## Human stroke order (experimental)

Turn on **Human stroke order** below Draw speed and press **Replay** to compare the sequence. The switch is off by default. It affects the practice pad and live playback.

The planner starts with a large contour, then favors nearby strokes that continue the current direction. It can reverse open paths and move the starting vertex of closed loops. Each stroke still gets its own pen lift. The planner preserves drawn segments, sample count and scheduled duration. It uses geometry alone, so it can still switch between unrelated features that happen to be close together.

## Tracing

| Mode | Best for | Method |
| --- | --- | --- |
| Illustration | Shaded cartoons and line art | Multiscale dark ridges, contrast boundaries, and outer contour tracing on light backgrounds |
| Ink | Dark strokes on light paper | Global threshold followed by centerline thinning |
| Edges | High-contrast shape boundaries | Directional gradients and non-maximum suppression |

The importer composites transparency on white and scales the input to a maximum of 1,280 pixels on its longest side, with at most 3× enlargement. Illustration switches to Ink for near-binary artwork. Fine texture, clipped borders and tonal gradients can produce extra strokes or missing lines.

The tracer applies hysteresis, thins connected bands, and walks an eight-neighbor pixel graph. It favors tangent continuity through junctions and stitches nearby, aligned endpoints. It ranks paths by length, contrast and isolation, then smooths and simplifies the retained polylines. Compact dark regions get short fill strokes. A second simplification pass in screen space limits redundant mouse events. The preview and the Win32 driver consume the same plan.

WebP support depends on the Windows imaging codec. PNG is the most portable input.

## Headless export and checks

Use a fresh output filename. The optional positional arguments after the filename select the longest side in pixels (140–840), mode (0 Illustration, 1 Ink, 2 Edges) and detail (0 Low, 1 Medium, 2 High). The export has a 20 px white margin on each side. It does not move the cursor.

```powershell
$p = Start-Process .\SpireInk.exe -ArgumentList '--trace input.jpg trace.png 480 0 1' -Wait -PassThru
$p.ExitCode
```

Exit codes are 0 for success, 1 for a processing error, and 2 for an out-of-range setting or existing output file.

```powershell
New-Item -ItemType Directory -Force .\verify | Out-Null
Start-Process .\SpireInk.exe -ArgumentList '--verify verify' -Wait
Get-Content .\verify\results.txt
```

The checks exercise all mode/detail combinations, plan bounds, stroke ordering, timing, cancellation, simulated input failures and practice-pad rendering. They never send live mouse input and do not exercise the game or multiplayer synchronization.

Append image paths to the verification arguments to compare pen-up travel on your own images. The report checks that both orders retain the same segments and timing at 480 px, Illustration mode and Medium detail.

```powershell
Start-Process .\SpireInk.exe -ArgumentList '--verify verify input.jpg "second input.png"' -Wait
```
