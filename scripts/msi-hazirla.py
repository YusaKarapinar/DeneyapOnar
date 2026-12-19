"""Win32-OpenSSH paketini manifestten hazırlar veya yerel kopyayı denetler."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import tempfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
HEDEF = ROOT / "src" / "Destek" / "OpenSSH.msi"


def dogrula(yol, paket):
    if not yol.is_file():
        raise ValueError("OpenSSH.msi eksik. Önce python scripts/msi-hazirla.py çalıştırın.")
    with yol.open("rb") as kaynak:
        ozet = hashlib.sha256()
        for blok in iter(lambda: kaynak.read(65536), b""):
            ozet.update(blok)
    if ozet.hexdigest() != paket["sha256"].lower():
        raise ValueError("OpenSSH.msi SHA256 uyuşmuyor. Dosyayı kaldırıp hazırlama adımını tekrarlayın.")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    manifest = json.loads((ROOT / "manifest.json").read_text(encoding="utf-8"))
    paket, = [p for p in manifest["packages"] if p["id"] == "Win32-OpenSSH"]
    if not args.check and not HEDEF.exists():
        if not paket["url"].startswith("https://") or not paket.get("sha256"):
            raise ValueError("OpenSSH paketinin HTTPS adresi veya SHA256 değeri eksik.")
        with tempfile.TemporaryDirectory(dir=HEDEF.parent) as klasor:
            gecici = Path(klasor) / "OpenSSH.msi"
            with urllib.request.urlopen(paket["url"], timeout=90) as kaynak, gecici.open("xb") as cikti:
                shutil.copyfileobj(kaynak, cikti)
            dogrula(gecici, paket)
            gecici.replace(HEDEF)
    dogrula(HEDEF, paket)
    print("OpenSSH.msi SHA256 doğrulandı.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError) as hata:
        raise SystemExit(f"OpenSSH hazırlama hatası: {hata}")
