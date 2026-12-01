from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
root=Path(__file__).resolve().parents[1]
with ZipFile(root/'dist/PartPilot-0.15-Windows-x64.zip','w',ZIP_DEFLATED) as target:
    target.write(root/'dist/Windows/PartPilot.exe','PartPilot.exe')
    target.write(root/'快速开始.md','快速开始.txt')
    for sample in sorted((root/'samples').glob('*.partjob')):
        target.write(sample,'samples/'+sample.name)
