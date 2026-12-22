"""Aynı Release derlemesinden kurulumlu ve taşınabilir Windows paketlerini üretir."""

import hashlib
import os
import shutil
import subprocess
from pathlib import Path

KOK = Path(__file__).resolve().parents[1]
EXE = KOK / "src/bin/Release/net48/KartOnar.exe"
CIKTI = KOK / "dist/windows"


def paketle():
    derleyici = shutil.which("makensis")
    if not derleyici:
        derleyici = Path(os.environ.get("ProgramFiles(x86)", "")) / "NSIS/makensis.exe"
        if not derleyici.is_file():
            raise SystemExit("NSIS 3 gerekli. makensis bulunamadı.")
    CIKTI.mkdir(parents=True, exist_ok=True)
    # Eski sürümlerin yerinde güncellemesi KartOnar.exe adını bekliyor.
    for ad in ("KartOnar.exe", "KartOnar-Portable.exe"):
        shutil.copyfile(EXE, CIKTI / ad)
    parametreler = ["/INPUTCHARSET", "UTF8"] if os.name == "nt" else []
    subprocess.run([derleyici, *parametreler, KOK / "kurulum/KartOnar.nsi"], check=True)
    for ad in ("KartOnar.exe", "KartOnar-Portable.exe", "KartOnar-Setup.exe"):
        ozet = hashlib.sha256((CIKTI / ad).read_bytes()).hexdigest()
        (CIKTI / (ad + ".sha256")).write_bytes(f"{ozet}  {ad}\n".encode("ascii"))


if __name__ == "__main__":
    paketle()
