#!/bin/bash
set -eu
cd "$(dirname "$0")/.."
tmp=$(mktemp -d)
python3 - "$tmp" <<'PY'
import zipfile,json,hashlib,sys
from pathlib import Path
with zipfile.ZipFile('samples/plate.partjob') as z: src={k:z.read(k) for k in z.namelist()}
for case in ('hash','units','path','overlap'):
 files=src.copy()
 if case=='path': files['../bad']=b'x'
 else:
  p=json.loads(files['plan.json'])
  if case=='units':p['units']='inch'
  else:p['parameters']['marginX']=1
  files['plan.json']=json.dumps(p).encode()
  if case!='hash':
   m=json.loads(files['manifest.json']);m['hashes']['plan.json']=hashlib.sha256(files['plan.json']).hexdigest();files['manifest.json']=json.dumps(m).encode()
 with zipfile.ZipFile(Path(sys.argv[1])/(case+'.partjob'),'w') as z:
  for k,v in files.items():z.writestr(k,v)
PY
m="${MONO_ROOT:-/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MonoBleedingEdge}"
"$m/bin/mono" "$m/lib/mono/4.5/csc.exe" /nologo /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /out:"$tmp/check.exe" windows/Job.cs windows/Step.cs tools/verify-jobs.cs
DYLD_LIBRARY_PATH="$m/../Frameworks/MonoBleedingEdge/MonoEmbedRuntime/osx" "$m/bin/mono" "$tmp/check.exe" samples/plate.partjob samples/sleeve.partjob samples/plate-d8.partjob samples/angle-bracket.partjob "$tmp"/*.partjob
