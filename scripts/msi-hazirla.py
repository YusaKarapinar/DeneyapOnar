"""Win32-OpenSSH paketini manifestten hazırlar veya yerel kopyayı denetler."""
import argparse
import hashlib
import json
import os
import shutil
import tempfile
import urllib.request
from pathlib import Path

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


def onbellek_yolu():
    dizin = os.getenv("DENEYAP_ONBELLEK")
    if dizin:
        return Path(dizin) / HEDEF.name
    kok = Path(os.environ["LOCALAPPDATA"]) if os.name == "nt" else Path.home() / ".cache"
    return kok / "deneyaponar" / HEDEF.name


def hazirla(paket, kontrol):
    if HEDEF.exists():
        dogrula(HEDEF, paket)
        return
    onbellek = onbellek_yolu()
    with tempfile.TemporaryDirectory(dir=HEDEF.parent) as klasor:
        gecici = Path(klasor) / HEDEF.name
        try:
            shutil.copyfile(onbellek, gecici)
            dogrula(gecici, paket)
        except (FileNotFoundError, ValueError):
            if kontrol:
                dogrula(HEDEF, paket)
                return
            if not paket["url"].startswith("https://") or not paket.get("sha256"):
                raise ValueError("OpenSSH paketinin HTTPS adresi veya SHA256 değeri eksik.")
            with urllib.request.urlopen(paket["url"], timeout=90) as kaynak, gecici.open("wb") as cikti:
                shutil.copyfileobj(kaynak, cikti)
            dogrula(gecici, paket)
            onbellek.parent.mkdir(parents=True, exist_ok=True)
            with tempfile.TemporaryDirectory(dir=onbellek.parent) as ara:
                kopya = Path(ara) / HEDEF.name
                shutil.copyfile(gecici, kopya)
                kopya.replace(onbellek)
        gecici.replace(HEDEF)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    manifest = json.loads((ROOT / "manifest.json").read_text(encoding="utf-8"))
    paket, = [p for p in manifest["packages"] if p["id"] == "Win32-OpenSSH"]
    hazirla(paket, args.check)
    print("OpenSSH.msi SHA256 doğrulandı.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError) as hata:
        raise SystemExit(f"OpenSSH hazırlama hatası: {hata}")
