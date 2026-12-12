"""Run the native 1688 view on a private, never activated Windows desktop.

Requires pywin32 and tools/build.py --verify. Review reads original product XML
into a new output folder, without starting any marketplace search. Live uses
account A for the requested 1688 search only. No profiles go into release/.
"""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import uuid
from xml.etree import ElementTree as ET

import win32api
import win32con
import win32event
import win32process
import win32service


QA = Path(__file__).resolve().parents[1] / "build" / "qa"


def copy_product(source, dest, reopen):
    product = ET.parse(source).getroot()
    if product.tag != "product":
        raise ValueError("Expected an actual saved product")
    attrs = {key: product.attrib[key] for key in ("name", "spec")}
    name = hashlib.sha256("\n".join(attrs.values()).encode()).hexdigest().upper()
    (dest / "products").mkdir(exist_ok=True)
    shutil.copyfile(source, dest / "products" / (name + ".xml"))
    if reopen:
        ET.ElementTree(ET.Element("last", attrs)).write(dest / "last-product.xml", encoding="utf-8")


def run(folder, desktop, args, measure=False, data_root=None, check=None):
    exe = QA / ("board-check.exe" if check else "response-measure.exe" if measure else "live-factory.exe")
    info = win32process.STARTUPINFO()
    info.lpDesktop = "WinSta0\\" + desktop
    info.dwFlags = win32con.STARTF_USESTDHANDLES
    log = folder / (check + ".log" if check else "run.log")
    with log.open("wb") as output, open(os.devnull, "rb") as inp:
        import msvcrt
        info.hStdInput = msvcrt.get_osfhandle(inp.fileno())
        info.hStdError = info.hStdOutput = msvcrt.get_osfhandle(output.fileno())
        for h in (info.hStdInput, info.hStdOutput):
            os.set_handle_inheritable(h, True)
        inputs = [check, str(folder)] if check else [str(data_root or folder), *args]
        cmd = subprocess.list2cmdline([str(exe), *inputs])
        proc, thread, _, _ = win32process.CreateProcess(
            str(exe), cmd, None, None, True, win32con.CREATE_NO_WINDOW, None, str(QA), info)
        thread.Close()
        try:
            # The full offline flow exercises navigation deadlines and verifies
            # price persistence by launching a second process after it finishes.
            timeout = 360000 if check == "fixtures" else 150000 if check or "--rank" in args or "--rank-photo" in args else 115000
            if win32event.WaitForSingleObject(proc, timeout) != win32event.WAIT_OBJECT_0:
                win32api.TerminateProcess(proc, 1)
                raise TimeoutError("Native review timed out")
            status = win32process.GetExitCodeProcess(proc)
        finally:
            proc.Close()
    for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
        if not line.startswith(("CARD ", "page ", "[[")):
            print(line[:340])
    return status


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    group = ap.add_mutually_exclusive_group(required=True)
    group.add_argument("--archive", nargs="+", type=Path)
    group.add_argument("--checks", nargs="*", choices=("image-check", "sources-check", "fixtures", "sku-check", "halt-check", "factory-check"),
                       help="Offline board checks on isolated desktops. Includes restart after fixtures.")
    group.add_argument("--search", nargs=3, metavar=("QUERY", "ID", "SKU"))
    group.add_argument("--discover", metavar="QUERY", help="Select one real 1688 supplier, preferring visible production clues. No image upload.")
    group.add_argument("--link", nargs=2, metavar=("OFFER_URL", "SKU"))
    group.add_argument("--rank", metavar="QUERY", help="Run one live 1688 keyword shortlist on account A.")
    group.add_argument("--rank-photo", type=Path, metavar="PUBLIC_PHOTO", help="Confirm and submit the specified public photo once to 1688 with account A.")
    ap.add_argument("--variant", default="", help="Optional exact label for --rank or --rank-photo")
    ap.add_argument("--market-only", action="store_true", help="Only check 1688, without contacting company websites")
    opts = ap.parse_args()
    name = "FactoryReview" + uuid.uuid4().hex[:8]
    dest = QA / "factory-live" / name
    print(dest, flush=True)
    desktop = win32service.CreateDesktop(name, 0, win32con.GENERIC_ALL, None)
    try:
        if opts.checks is not None:
            rc = 0
            for check in opts.checks or ["image-check", "sources-check", "factory-check", "sku-check", "halt-check", "fixtures"]:
                folder = dest / check
                folder.mkdir(parents=True)
                status = run(folder, name, [], check=check)
                if not status and check == "fixtures":
                    status = run(folder, name, [], check="restart")
                rc |= status
                print(check, "PASS" if not status else "FAIL", flush=True)
            return rc
        result = 0
        for i, source in enumerate(opts.archive or [None]):
            folder = dest / (str(i) if source else "real")
            folder.mkdir(parents=True)
            if source:
                copy_product(source, folder, True)
            if source:
                args = ["--review"]
            elif opts.rank or opts.rank_photo:
                args = [str(opts.rank_photo.resolve()), "--rank-photo", opts.variant] if opts.rank_photo else [opts.rank, "--rank", opts.variant]
                if opts.market_only:
                    args.append("--market-only")
            elif opts.discover:
                args = [opts.discover, "--discover", ""]
            elif opts.link:
                args = [opts.link[0], "", opts.link[1]]
            else:
                args = opts.search
            result |= run(folder, name, args)
        return result
    finally:
        desktop.CloseDesktop()


if __name__ == "__main__":
    sys.exit(main())
