"""Yayından sonra canlı log kutusunu dener. Yedi gün sonra silinen tek bir deneme kaydı bırakır.

  EGITMEN_ANAHTARI="$(cat <anahtar dosyası>)" python tools/log-kutusu/duman.py https://kartonar-log.HESAP.workers.dev
"""

import getpass
import json
import os
import sys
import tempfile
import time
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, build_opener

import indir

KIMLIK = "0" * 32
PAKET = {"bilgisayar": "DUMAN", "surum": "duman", "log": "Yayın sonrası deneme kaydı.", "numara": 999, "kimlik": KIMLIK}


def dene(adres, anahtar, bekle=time.sleep):
    adres = adres.rstrip("/")
    istemci = build_opener(indir.YonlendirmeYok())
    istemci.addheaders = [("User-Agent", "KartOnar-duman/1")]

    def ac(yol, basliklar=None, veri=None):
        with istemci.open(Request(adres + yol, data=veri, headers=basliklar or {}), timeout=30) as yanit:
            return yanit.read()

    try:
        ac("/liste")
    except HTTPError as hata:
        with hata:
            if hata.code != 401:
                raise
    else:
        raise ValueError("Liste anahtarsız açılıyor.")
    print("Anahtarsız liste reddedildi.")

    kod = json.loads(ac("/log", {"Content-Type": "application/json"}, json.dumps(PAKET).encode()))["kod"]
    print("Kayıt yüklendi:", kod)
    if json.loads(ac(f"/log/{kod}?format=json")) != PAKET:
        raise ValueError("Kayıt yüklendiği gibi okunmadı.")
    print("Kayıt kodla okundu.")

    # KV listesi yeni kaydı gecikmeli gösterebilir.
    for kalan in range(6, -1, -1):
        liste = json.loads(ac("/liste?tumu=1", {"Authorization": "Bearer " + anahtar}))
        kayit = next((k for k in liste if k["kod"] == kod), None)
        if kayit or not kalan:
            break
        bekle(10)
    if not kayit:
        raise ValueError("Kayıt listede görünmedi.")
    if kayit.get("numara") != PAKET["numara"] or kayit.get("kimlik") != KIMLIK:
        raise ValueError("Liste numarayı göstermiyor; eski sürüm yayında olabilir.")
    print("Kayıt numarasıyla listede.")

    with tempfile.TemporaryDirectory() as klasor:
        indir.indir(adres, anahtar, Path(klasor), yalniz=kod)
        dosya, = Path(klasor).rglob("*.log")
        if dosya.read_text(encoding="utf-8") != PAKET["log"]:
            raise ValueError("İndirilen günlük farklı.")
    print("indir.py kaydı indirdi. Log kutusu çalışıyor.")


if __name__ == "__main__":
    try:
        dene(sys.argv[1], os.getenv("EGITMEN_ANAHTARI") or getpass.getpass("Eğitmen anahtarı: "))
    except (OSError, ValueError, KeyError) as hata:
        raise SystemExit(f"Log kutusu denemesi başarısız: {hata}")
