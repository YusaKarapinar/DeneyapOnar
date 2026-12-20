"""Eğitmen anahtarıyla kısa kodun gösterdiği SSH tüneline bağlan."""
import argparse
import json
import re
import shlex
import subprocess
import sys
import urllib.request
from pathlib import Path


def komut(kod):
    if not re.fullmatch(r"[2-9A-HJKMNP-Z]{6}", kod):
        raise ValueError("Geçersiz destek kodu.")
    url = f"https://kartonar-log.nisa5403.workers.dev/log/{kod}?format=json"
    # Cloudflare varsayilan Python-urllib istemcisini 403 ile reddediyor.
    istek = urllib.request.Request(url, headers={"User-Agent": "KartOnar-baglan"})
    with urllib.request.urlopen(istek, timeout=15) as yanit:
        paket = json.load(yanit)
    if (not isinstance(paket, dict) or paket.get("surum") != "tunel-kod"
            or not isinstance(paket.get("log"), str)):
        raise ValueError("Kod bir tünel kaydına ait değil.")
    satirlar = paket["log"].splitlines()
    adresler = [s for s in satirlar if s.startswith("TUNEL ")]
    hesaplar = [s for s in satirlar if s.startswith("KULLANICI ")]
    if len(adresler) != 1 or len(hesaplar) != 1:
        raise ValueError("Tek bir tünel ve kullanıcı gerekli.")
    adres = re.fullmatch(r"TUNEL https://((?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com)", adresler[0])
    kullanici = hesaplar[0].removeprefix("KULLANICI ").split("\\")[-1]
    if not adres or not re.fullmatch(r"[\w][\w. -]*", kullanici):
        raise ValueError("Geçersiz tünel adresi veya kullanıcı.")
    host = adres[1]
    return ["ssh", "-i", str(Path.home() / ".ssh/deneyap_ed25519"),
            "-o", f"ProxyCommand=cloudflared access ssh --hostname {host}", f"{kullanici}@{host}"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("kod", type=str.upper)
    parser.add_argument("--yalniz-yazdir", action="store_true")
    args = parser.parse_args()
    try:
        ssh = komut(args.kod)
        if args.yalniz_yazdir:
            print(shlex.join(ssh))
            return 0
        return subprocess.run(ssh, check=False).returncode
    except (OSError, ValueError) as hata:
        print(f"Bağlantı kurulamadı. {hata}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
