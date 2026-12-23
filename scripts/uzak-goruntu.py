"""Uzak Windows masaüstündeki KartOnar penceresinin gerçek görüntüsünü SSH ile indirir.

Hedef, ~/.ssh/config takma adı ya da kullanıcı@adres olabilir. KartOnar uzakta açık olmalıdır.
"""
import argparse
import os
import subprocess
import tempfile
import uuid
from pathlib import Path

import baglan

BETIK = Path(__file__).with_suffix(".ps1")


def secenekler(soket):
    # Art arda çağrılar tek bağlantıyı kullanır; anahtar parolası bir kez sorulur.
    if os.name == "nt":
        return []
    return ["-o", "ControlMaster=auto", "-o", "ControlPersist=10m", "-o", f"ControlPath={soket}"]


def al(hedef, cikti, kos=subprocess.run):
    if not hedef or hedef.startswith("-") or any(c.isspace() for c in hedef):
        raise ValueError("Geçersiz SSH hedefi.")
    # Unix soketi yolu kısa olmalı.
    soket = Path(tempfile.gettempdir()) / f"kartonar-{getattr(os, 'getuid', int)()}-%C"
    ortak = secenekler(soket)
    klasor = "KartOnar-goruntu-" + uuid.uuid4().hex

    def ssh(komut, kontrol=True):
        kos(["ssh", *ortak, "--", hedef, f'{baglan.POWERSHELL} -NoProfile -ExecutionPolicy Bypass {komut}'], check=kontrol)

    ssh(f'-Command "New-Item -ItemType Directory {klasor} | Out-Null"')
    try:
        kos(["scp", "-q", *ortak, "--", str(BETIK), f"{hedef}:{klasor}/cek.ps1"], check=True)
        ssh(f"-File {klasor}/cek.ps1")
        kos(["scp", "-q", *ortak, "--", f"{hedef}:{klasor}/goruntu.png", str(cikti)], check=True)
    finally:
        ssh(f'-Command "Remove-Item -Recurse -Force {klasor}"', kontrol=False)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("hedef")
    p.add_argument("--cikti", type=Path, default=Path("kartonar.png"))
    args = p.parse_args()
    try:
        al(args.hedef, args.cikti)
    except (ValueError, OSError, subprocess.CalledProcessError) as hata:
        raise SystemExit(f"Görüntü alınamadı: {hata}")
    print(args.cikti.resolve())


if __name__ == "__main__":
    main()
