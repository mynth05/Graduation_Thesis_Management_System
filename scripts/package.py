"""Đóng gói bản trình diễn Windows x64. Không đóng gói dữ liệu hoặc bí mật máy phát triển."""
from pathlib import Path
import os
import subprocess as sp
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
os.chdir(root)
scratch = root / ".local-demo"
scratch.mkdir(exist_ok=True)
for key in ("TEMP", "TMP", "TMPDIR"):
    os.environ[key] = str(scratch)
if Path(r"D:\DevTools\dotnet\dotnet.exe").is_file():
    os.environ["DOTNET_ROOT"] = r"D:\DevTools\dotnet"
    os.environ["PATH"] = os.environ["DOTNET_ROOT"] + os.pathsep + os.environ["PATH"]
if Path(r"D:\DevTools\NuGet\packages").is_dir():
    os.environ["NUGET_PACKAGES"] = r"D:\DevTools\NuGet\packages"

sp.run(["node", "frontend/assets.mjs"], check=True)
with tempfile.TemporaryDirectory(dir=scratch) as directory:
    work = Path(directory)
    output = work / "publish"
    sp.run(["dotnet", "publish", "backend/ThesisManagement.API", "-c", "Release",
            "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:DebugType=None",
            "-o", output, "-v:q"], check=True)

    archive = work / "GTMS-win-x64.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=5) as bundle:
        for name in ("ThesisManagement.API.exe", "appsettings.json"):
            bundle.write(output / name, "app/" + name)
        web = output / "wwwroot"
        if not (web / "index.html").is_file() or not (web / "vendor").is_dir():
            raise RuntimeError("Thiếu giao diện hoặc thư viện frontend.")
        for path in sorted(web.rglob("*")):
            if path.is_file() and path.suffix.lower() in {".html", ".js", ".css", ".svg", ".woff", ".woff2"}:
                bundle.write(path, "app/wwwroot/" + path.relative_to(web).as_posix())
        bundle.write(root / "scripts/demo.py", "scripts/demo.py")
        bundle.write(root / "docs/chay-ban-demo.md", "HUONG-DAN.md")
        bundle.writestr("Chay-demo.cmd", '@echo off\r\ncd /d "%~dp0"\r\npython -X utf8 scripts\\demo.py --portable\r\npause\r\n')
    destination = scratch / archive.name
    os.replace(archive, destination)
    print(destination)
