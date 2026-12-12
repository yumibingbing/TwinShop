"""Build a portable x64 app using the Windows .NET Framework compiler."""
import argparse
import filecmp
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from urllib.request import urlopen
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "release" / "同屏比价"
SDK = "1.0.3405.78"
DIGEST = "d035807b2aaba871e8c014759626f566e96934e6ce6f0587056ee81d5228c373"
MANAGED = ["Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll"]


def dependencies():
    cache = Path(tempfile.gettempdir()) / ("twinshop-webview2-" + SDK + ".nupkg")
    if not cache.exists() or hashlib.sha256(cache.read_bytes()).hexdigest() != DIGEST:
        base = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/"
        with urlopen(base + SDK + "/microsoft.web.webview2." + SDK + ".nupkg", timeout=45) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != DIGEST:
            raise ValueError("WebView2 SDK checksum mismatch")
        cache.write_bytes(data)
    entries = {"lib/net462/" + name: name for name in MANAGED}
    entries.update({"runtimes/win-x64/native/WebView2Loader.dll": "WebView2Loader.dll",
                    "LICENSE.txt": "WebView2-LICENSE.txt"})
    with zipfile.ZipFile(cache) as package:
        for source, destination in entries.items():
            path = OUT / destination
            data = package.read(source)
            if not path.exists() or path.read_bytes() != data:
                path.write_bytes(data)


def build(verify):
    OUT.mkdir(parents=True, exist_ok=True)
    dependencies()
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    flags = [str(compiler), "/nologo", "/utf8output", "/codepage:65001", "/optimize+", "/platform:x64",
             "/win32manifest:" + str(ROOT / "src/app.manifest"), "/win32icon:" + str(ROOT / "src/yumibingbing-shopping.ico"), "/r:System.Windows.Forms.dll",
             "/r:System.Drawing.dll", "/r:System.Xml.Linq.dll", "/r:System.Security.dll", "/r:System.Web.Extensions.dll", "/r:System.Net.Http.dll"]
    for resource in ["sms.js", "quote.js", "cards.js", "image-search.js"]:
        flags.append("/resource:" + str(ROOT / "src" / resource) + ",TwinShop." + resource)
    flags.extend("/r:" + str(OUT / name) for name in MANAGED)
    sources = [str(p) for p in sorted((ROOT / "src").glob("*.cs"))]
    app = OUT / "同屏比价.exe"
    subprocess.run(flags + ["/target:winexe", "/out:" + str(app)] + sources, check=True)
    shutil.copyfile(ROOT / "README.md", OUT / "使用说明.txt")
    shutil.copyfile(ROOT / "LICENSE", OUT / "LICENSE.txt")
    archive = OUT.parent / "同屏比价-Windows-x64.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for item in [app.name, *MANAGED, "WebView2Loader.dll", "WebView2-LICENSE.txt", "LICENSE.txt", "使用说明.txt"]:
            z.write(OUT / item, "同屏比价/" + item)
    print(app, archive, sep="\n", flush=True)
    if verify:
        test_dir = ROOT / "build" / "qa"
        test_dir.mkdir(parents=True, exist_ok=True)
        for item in [*MANAGED, "WebView2Loader.dll"]:
            destination = test_dir / item
            if not destination.exists() or not filecmp.cmp(OUT / item, destination, shallow=False):
                shutil.copyfile(OUT / item, destination)
        subprocess.run(flags + ["/target:exe", "/main:TwinShop.Verification",
                       "/out:" + str(test_dir / "verify.exe"), str(ROOT / "tools/Verification.cs"), str(ROOT / "tools/PaneHost.cs")] + sources, check=True)
        subprocess.run(flags + ["/target:exe", "/main:TwinShop.BoardChecks",
                       "/out:" + str(test_dir / "board-check.exe"), str(ROOT / "tools/BoardChecks.cs"),str(ROOT / "tools/SourceChecks.cs"),str(ROOT / "tools/ReviewShots.cs")] + sources, check=True)
        subprocess.run(flags + ["/target:exe", "/main:TwinShop.LiveFactory",
                       "/out:" + str(test_dir / "live-factory.exe"), str(ROOT / "tools/LiveFactory.cs")] + sources, check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--verify", action="store_true", help="Also compile the integration verifier")
    build(parser.parse_args().verify)
