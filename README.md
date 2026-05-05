# Prorpesenter Next

New desktop rewrite of Prorpesenter 2.0 on C# + WPF.

## Why this rewrite exists

The previous PowerShell/WPF prototype was useful for fast UI experiments, but it is not a good foundation for a heavier presenter app. This version starts a cleaner architecture for:

- multiple independent output windows;
- playlist and event workflows;
- media library import;
- future PPTX slide cache;
- future YouTube download via `yt-dlp`;
- future video backend replacement with VLC/mpv/FFmpeg.

## Current state

Implemented first foundation:

- C# WPF desktop app;
- main layout: playlists, event, preview, media library;
- import images/video/audio/presentations;
- presentations go to the `Presentations` playlist as placeholders;
- output window opens fullscreen on selected monitor;
- video/audio output in the output window uses LibVLCSharp + native VLC runtime.

The preview panel is still lightweight; the serious playback path is the output window. The next important steps are persistence, drag/drop parity with the prototype, PPTX slide conversion, and YouTube download via `yt-dlp`.

## Build

The repo includes a local .NET SDK under `..\ .dotnet` if it was installed by Codex.

```powershell
$env:DOTNET_CLI_HOME='E:\proect\Propresenter\.dotnet-home'
$env:NUGET_PACKAGES='E:\proect\Propresenter\.nuget\packages'
& 'E:\proect\Propresenter\.dotnet\dotnet.exe' build 'E:\proect\PropresenterNext\PropresenterNext.csproj'
```

## Run

Use `Start Prorpesenter Next.cmd`, or run the published app:

```powershell
& 'E:\proect\PropresenterNext\dist\PropresenterNext.exe'
```

For development:

```powershell
& 'E:\proect\Propresenter\.dotnet\dotnet.exe' run --project 'E:\proect\PropresenterNext\PropresenterNext.csproj'
```

