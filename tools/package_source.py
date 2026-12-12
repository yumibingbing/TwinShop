"""Create a clean source snapshot without copying a working tree or Git history."""
import hashlib
from pathlib import Path
import re
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PUBLIC = [
    ".gitignore", "LICENSE", "README.md",
    *("src/" + name for name in """
    Actions.cs CardDialog.cs Catalog.cs CompareBoard.cs Comparison.cs DeviceCheck.cs
    DeviceDialog.cs EntryDialogs.cs FactoryDialog.cs FactoryParser.cs FactoryProfile.cs
    Identity.cs ImageSearch.cs ImageSearchDialog.cs MarketWorkspace.cs NetworkDialog.cs
    Presentation.cs ProductPicture.cs Program.cs PublicCompany.cs ReferencePrices.cs
    RegistryDialog.cs SellerLookup.cs Settings.cs ShopPane.cs SmsLoginWindow.cs
    SourceCandidate.cs SourceSearch.cs SourceReader.cs SourceTable.cs
    app.manifest cards.js image-search.js quote.js sms.js yumibingbing-shopping.ico
    """.split()),
    *("tools/" + name for name in """
    build.py package_source.py BoardChecks.cs SourceChecks.cs ReviewShots.cs Verification.cs PaneHost.cs
    LiveFactory.cs review_factory.py ResponseMeasure.cs measure_response.py
    """.split()),
]
SENSITIVE = re.compile(
    r"(?<![a-zA-Z0-9])1[3-9]\d{9}(?![a-zA-Z0-9])|"
    r"(?:gh[pousr]_|github_pat_|sk-[A-Za-z0-9]{5,})[A-Za-z0-9_-]{16,}|"
    r"-----BEGIN [^-\r\n]*PRIVATE KEY-----|"
    r"(?:[A-Za-z]:[/\\]Users[/\\][^/\\\s]+[/\\])|"
    r"https?://[^\s/\"']+:[^\s/\"']+@|"
    r"(?i:(?:password|api[_-]?key|access[_-]?token|authorization|secret)\s*[:=]\s*['\"][^'\"\r\n]{10,}['\"])"
)


def payload():
    # A new compile input must be reviewed, not silently published or omitted.
    unknown = [p.name for p in (ROOT / "src").iterdir() if p.suffix.lower() in {".js", ".cs"}
               and "src/" + p.name not in PUBLIC]
    if unknown:
        raise ValueError("Review unlisted sources: " + ", ".join(sorted(unknown)))
    for name in sorted(PUBLIC):
        path = ROOT / name
        if path.resolve() != path or not path.is_file():
            raise ValueError("Missing or redirected source file: " + name)
        data = path.read_bytes()
        if name.endswith(".ico"):
            if data[:4] != b"\0\0\1\0":
                raise ValueError("Invalid application icon")
        else:
            content = data.decode("utf-8-sig")
            hit = SENSITIVE.search(content)
            if hit:
                line = content.count("\n", 0, hit.start()) + 1
                raise ValueError(f"Review potentially private text at {name}:{line}")
        yield "TwinShop/" + name, data


def main():
    archive = ROOT / "release" / "TwinShop-source.zip"
    archive.parent.mkdir(parents=True, exist_ok=True)
    files = dict(payload())
    temp = archive.with_suffix(".zip.tmp")
    with zipfile.ZipFile(temp, "w") as z:
        for name, data in files.items():
            info = zipfile.ZipInfo(name, (2020, 1, 1, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            z.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    with zipfile.ZipFile(temp) as z:
        if z.testzip() or z.namelist() != list(files) or any(z.read(k) != v for k, v in files.items()):
            raise ValueError("Source ZIP did not match the reviewed file list")
    temp.replace(archive)
    print(archive, len(files), "files", hashlib.sha256(archive.read_bytes()).hexdigest())


if __name__ == "__main__":
    main()
