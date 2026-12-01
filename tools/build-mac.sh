#!/bin/bash
set -eu
cd "$(dirname "$0")/.."
app="dist/零件建模助手.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources"
res="$app/Resources"
node_modules/.bin/esbuild mac/worker.js --bundle --platform=browser --external:fs --external:path --outfile=build-worker.js
node_modules/.bin/esbuild mac/app.js --external:fs --external:path --bundle --platform=browser --outfile="$res/app.js"
python3 - "$res" <<'PY'
import sys,base64,json,pathlib
p=pathlib.Path
(p(sys.argv[1])/'engine-data.js').write_text('window.workerSource='+json.dumps(p('build-worker.js').read_text())+';window.wasm64="'+base64.b64encode(p('node_modules/replicad-opencascadejs/src/replicad_single.wasm').read_bytes()).decode()+'";')
PY
cp mac/direct-schema.json mac/edit-schema.json mac/planner.txt mac/plan-schema.json mac/index.html "$res/"
cp mac/Info.plist "$app/"
swiftc -O -swift-version 5 -module-cache-path /private/tmp/partpilot-swift-cache mac/main.swift mac/LocalCodex.swift mac/ProjectFiles.swift -o "$app/MacOS/PartPilot"
mkdir -p "$res/Licenses"
for name in replicad replicad-opencascadejs three fflate opentype.js flatbush flatqueue string.prototype.codepointat tiny-inflate; do
 for file in node_modules/"$name"/LICENSE*; do test ! -f "$file" || cp "$file" "$res/Licenses/$name-$(basename "$file")"; done
done
cp licenses/*.txt "$res/Licenses/"
codesign --force --sign - "dist/零件建模助手.app"
ditto -c -k --keepParent "dist/零件建模助手.app" "dist/PartPilot-0.17-Mac-arm64.zip"
