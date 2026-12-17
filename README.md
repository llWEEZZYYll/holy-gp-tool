Holy GP Tool downloads

## Source

`src/HolyGPTool` is the tool's source code (version 1.0.55). It was recovered by decompiling
`HolyGPTool.exe`, so original comments and some local variable names are gone, but it
builds and publishes the same single-file exe.

- `www/`: the web interface shown in the app (HTML, CSS, JS)
- `kit/`: the Lua resource kit
- `presets/`: built-in lighting presets
- `libs/CodeWalker.Core.dll`: prebuilt CodeWalker library the tool uses

Build (Windows, .NET 10 SDK):

    dotnet publish "src/HolyGPTool/Holy GP Tool.csproj" -c Release -o publish
