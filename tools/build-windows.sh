#!/bin/bash
set -eu
cd "$(dirname "$0")/.."
m="${MONO_ROOT:-/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MonoBleedingEdge}"
api="${SW_API_DIR:-/private/tmp/drawingpilot-api}"
refs=()
for name in mscorlib System System.Core System.Windows.Forms System.Drawing System.Web.Extensions System.IO.Compression System.IO.Compression.FileSystem Microsoft.CSharp; do refs+=("/reference:$m/lib/mono/4.8-api/$name.dll"); done
mkdir -p dist/Windows
"$m/bin/mono" "$m/lib/mono/4.5/csc.exe" /nologo /nostdlib+ /platform:x64 /optimize+ /target:winexe /out:dist/Windows/PartPilot.exe "${refs[@]}" "/link:$api/SolidWorks.Interop.sldworks.dll" windows/*.cs
