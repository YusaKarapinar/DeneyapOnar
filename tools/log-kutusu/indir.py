"""Eğitmen arşivini günceller. Anahtar komut satırına yazılmaz."""

import getpass
import json
import os
import re
import sys
from datetime import datetime
from pathlib import Path
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener


class YonlendirmeYok(HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def indir(adres, anahtar, kok, yalniz=None):
    url = urlsplit(adres)
    if (
        url.scheme != "https"
        or not url.hostname
        or url.username is not None
        or url.password is not None
        or url.path.strip("/")
        or url.query
        or url.fragment
    ):
        raise ValueError("Worker HTTPS kök adresi gerekli.")
    istemci = build_opener(YonlendirmeYok())
    # Cloudflare, Python-urllib kimliğini bot sayıp 403 döndürür.
    istemci.addheaders = [("User-Agent", "KartOnar-indir/1")]
    headers = {"Authorization": "Bearer " + anahtar}
    istek = Request(adres.rstrip("/") + "/liste?tumu=1", headers=headers)
    with istemci.open(istek, timeout=30) as yanit:
        liste = json.load(yanit)
    for kayit in liste:
        kod = kayit["kod"]
        if not re.fullmatch("[2-9A-HJ-KM-NP-Z]{6}", kod):
            raise ValueError("Geçersiz kod.")
        if yalniz and kod != yalniz:
            continue
        tarih = datetime.fromisoformat(kayit["zaman"]).date()
        pc = re.sub("[^a-zA-Z0-9_-]", "_", kayit["bilgisayar"])
        numara, kimlik = kayit.get("numara"), kayit.get("kimlik")
        if type(numara) is int and 1 <= numara <= 999:
            pc = f"PC{numara}-{pc}"
        if isinstance(kimlik, str) and re.fullmatch("[0-9a-f]{32}", kimlik):
            pc += "-" + kimlik[:8]
        yol = kok / str(tarih) / f"{pc}-{kod}.log"
        if yol.exists():
            continue
        yol.parent.mkdir(parents=True, exist_ok=True)
        istek = Request(adres.rstrip("/") + "/log/" + kod + "?indir=1", headers=headers)
        with istemci.open(istek, timeout=30) as yanit:
            veri = yanit.read()
        gecici = yol.with_suffix(".tmp")
        gecici.write_bytes(veri)
        gecici.replace(yol)
        print(yol)


if __name__ == "__main__":
    indir(
        sys.argv[1],
        os.getenv("EGITMEN_ANAHTARI") or getpass.getpass("Eğitmen anahtarı: "),
        Path.home() / "KartOnarLoglar",
    )
