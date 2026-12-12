"""Time the compiled WinForms application on a separate Windows desktop.

Use --archive for UI-only work with saved products. --photo waits for the
real vendor image. --startup stops at the first usable frame with the normal
Shown event. --boot also waits for background page dispatch. --search performs
one 1688 search as A.
"""
import argparse
import hashlib
import os
import shutil
import statistics
import subprocess
import sys
import uuid
from pathlib import Path
import win32con
import win32service
from review_factory import QA, copy_product, run


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--exe", type=Path, nargs="+", required=True)
    parser.add_argument("--count", type=int, default=1)
    group=parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--archive", type=Path)
    group.add_argument("--photo", type=Path)
    group.add_argument("--boot", type=Path)
    group.add_argument("--startup",type=Path)
    group.add_argument("--search", nargs=3, metavar=("SEARCH", "OFFER_ID", "SKU"))
    group.add_argument("--empty", action="store_true")
    parser.add_argument("--switch-to", type=Path, help="Check a second real product in the same running window")
    parser.add_argument("--reopen-photo", action="store_true",
                        help="Preserve each version's own anonymous browser profile and local image across --photo runs")
    opts=parser.parse_args()
    if (opts.search or opts.boot) and (opts.count!=1 or len(opts.exe)!=1):
        parser.error("Use a single run for online work")
    if opts.switch_to and (not (opts.photo or opts.archive) or opts.reopen_photo):
        parser.error("--switch-to needs --archive or --photo and separate per-run profiles")
    mode="search" if opts.search else "boot" if opts.boot else "startup" if opts.startup else "photo" if opts.photo else "local"
    src=Path(__file__).with_name("ResponseMeasure.cs").resolve()
    csc=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([str(csc),"/nologo","/optimize+","/codepage:65001","/platform:x64",
                    "/win32manifest:"+str(src.parent.parent/"src/app.manifest"),
                    "/out:"+str(QA/"response-measure.exe"),str(src)],check=True)
    tag="Response"+uuid.uuid4().hex[:8]
    root=QA/"response"/tag
    print(str(root),flush=True)
    desktop=win32service.CreateDesktop(tag,0,win32con.GENERIC_ALL,None)
    times={i:[] for i in range(len(opts.exe))}
    try:
        for i,exe in enumerate(opts.exe):
            print(i,exe,hashlib.sha256(exe.read_bytes()).hexdigest())
        for trial in range(opts.count):
            order=list(range(len(opts.exe)))
            if trial%2: order.reverse()
            for index in order:
                folder=root/str(index)/str(trial)
                folder.mkdir(parents=True)
                source=opts.archive or opts.boot or opts.photo or opts.startup
                data=root/str(index)/"0" if opts.photo and opts.reopen_photo else folder
                if source and data==folder: copy_product(source,folder,True)
                if opts.switch_to:
                    second=folder/"second"
                    second.mkdir()
                    copy_product(opts.switch_to,second,True)
                status=run(folder,tag,[str(opts.exe[index].resolve()),mode,*(opts.search or [])],measure=True,data_root=data)
                if status: return status
                if data!=folder and (data/"displayed.png").exists():
                    shutil.copy2(data/"displayed.png",folder/"displayed.png")
                text=(folder/"run.log").read_text("utf-8-sig")
                line=next(line for line in text.splitlines() if line.startswith("RESULT "))
                times[index].append({key:float(value) for key,value in (part.split("=") for part in line.split()[1:])})
        for index,runs in times.items():
            print("MEDIAN",index," ".join(k+"="+str(round(statistics.median(r[k] for r in runs),2)) for k in runs[0]))
    finally:
        desktop.CloseDesktop()
    return 0


if __name__=="__main__":
    sys.exit(main())
