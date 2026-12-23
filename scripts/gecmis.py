"""Atölye numarası verilen bilgisayarın günlüklerini gösterir.

  gecmis.py 12            günlükleri listeler, seçileni gösterir
  gecmis.py 12 --hepsi    bütün günlükleri sormadan yazdırır

Son 7 günün günlükleri log kutusundan okunur. Bunun için EGITMEN_ANAHTARI ortam değişkeni kullanılır, yoksa
anahtar sorulur. Uzak destek açıksa bilgisayardaki eski günlükler de SSH ile okunur.
"""
import argparse
import base64
import binascii
import getpass
import http.client
import os
import re
import subprocess
import sys
import threading
import unicodedata
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path

# "python3 -I" betiğin klasörünü yola eklemez. Sona eklenir, standart kitaplığın önüne geçemez.
sys.path.append(str(Path(__file__).resolve().parent))
import baglan

KAYIT_SINIRI = 50
UZAK_ADET = 50
UZAK_BAYT = 1 << 20  # Bir günlüğün okunan son bölümü.
SSH_SINIRI = 60
GUNLUK = r"[0-9]{8}-[0-9]{6}-[0-9]{3}-[0-9a-f]{32}\.log"
# Başlığı src/Core/OtomatikGonderim.cs yazar.
BASLIK = re.compile(rf"^--- Oturum ({GUNLUK}) ---$", re.MULTILINE)

# Yalnız günlük dizini okunur. Bağlantılar izlenmez.
DIZIN = """$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$d=[IO.Path]::Combine([Environment]::GetFolderPath('CommonApplicationData'),'KartOnar','logs')
if((Get-Item -LiteralPath $d -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){exit 3}
"""
LISTELE = DIZIN + f"""Get-ChildItem -LiteralPath $d -Filter *.log -File |
 Where-Object {{ $_.Name -cmatch '^{GUNLUK}$' -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }} |
 Sort-Object Name -Descending | Select-Object -First {UZAK_ADET} | ForEach-Object {{ $_.Name + ' ' + $_.Length }}
"""
OKU = DIZIN + f"""$y=[IO.Path]::Combine($d,'@AD@')
if([IO.File]::GetAttributes($y) -band [IO.FileAttributes]::ReparsePoint){{exit 3}}
$f=[IO.File]::Open($y,'Open','Read','ReadWrite,Delete')
try{{
 $n=[int][Math]::Min($f.Length,{UZAK_BAYT}); [void]$f.Seek(-$n,'End'); $b=New-Object byte[] $n; $i=0
 while($i -lt $n){{ $k=$f.Read($b,$i,$n-$i); if($k -le 0){{break}}; $i+=$k }}
}}finally{{$f.Dispose()}}
[Convert]::ToBase64String($b,0,$i)
"""


@dataclass(frozen=True)
class Gunluk:
    zaman: str
    kaynak: str
    boyut: int
    ad: str | None = None  # Bilgisayardaki dosya adı; elle paylaşılan kayıtta bilinmez.
    metin: str | None = None
    bilgisayar: baglan.Bilgisayar | None = None
    kimlik: str | None = None


def temizle(metin):
    """Terminali yönetebilen kaçış dizilerini ve yazıyı ters çeviren görünmez karakterleri etkisizleştirir."""
    return "".join(c if c in "\n\t" or unicodedata.category(c)[0] != "C" and c not in "\u2028\u2029" else "\ufffd"
                   for c in metin.replace("\r\n", "\n"))


def ad_zamani(ad):
    return f"{ad[:4]}-{ad[4:6]}-{ad[6:8]} {ad[9:11]}:{ad[11:13]}"


def yerel_zaman(metin):
    try:
        return datetime.fromisoformat(metin).astimezone().strftime("%Y-%m-%d %H:%M")
    except (TypeError, ValueError, OverflowError, OSError):
        return "?"


# --- Log kutusu ---

def numaranin(kayit, numara):
    # Numarayı listeye koymayan eski kutuda otomatik kayıtlar adından tanınır.
    return kayit.get("surum") != "tunel-kod" and (
        type(kayit.get("numara")) is int and kayit["numara"] == numara
        or kayit.get("bilgisayar") == f"PC-{numara}-otomatik")


def ayir(kod, zaman, metin, kimlik=None):
    """Otomatik kaydı oturumlarına böler. Başlıksız kayıt tek günlük sayılır."""
    parca = BASLIK.split(metin)
    kaynak = "kutu " + kod
    if len(parca) == 1:
        return [Gunluk(zaman, kaynak, len(metin.encode("utf-8", "replace")), metin=metin, kimlik=kimlik)]
    return [Gunluk(ad_zamani(ad), kaynak, len(govde.encode("utf-8", "replace")), ad, govde.strip("\n"),
                   kimlik=kimlik)
            for ad, govde in zip(parca[1::2], parca[2::2])]


def kutudan(numara, anahtar, uyar):
    oku = baglan.kutu_okuyucu(anahtar)
    kayitlar = [k for k in baglan.kutu_listesi(oku) if numaranin(k, numara)]
    if len(kayitlar) > KAYIT_SINIRI:
        uyar(f"{len(kayitlar)} kaydın yalnız son {KAYIT_SINIRI} tanesi okundu.")

    def getir(k):
        try:
            paket = oku(f"/log/{k['kod']}?format=json")
            if isinstance(paket, dict) and paket.get("numara") == numara and isinstance(paket.get("log"), str):
                kimlik = paket.get("kimlik")
                gecerli = isinstance(kimlik, str) and re.fullmatch(baglan.KIMLIK, kimlik)
                return ayir(k["kod"], yerel_zaman(k.get("zaman")), paket["log"], kimlik if gecerli else None)
        except (OSError, ValueError, RecursionError, http.client.HTTPException):
            pass
        return None  # Tek bozuk veya silinmiş kayıt listeyi durdurmaz.

    with ThreadPoolExecutor(8) as havuz:
        sonuc = list(havuz.map(getir, kayitlar[:KAYIT_SINIRI]))
    if None in sonuc:
        uyar(f"{sonuc.count(None)} kayıt okunamadı.")
    return [g for liste in sonuc if liste for g in liste]


# --- SSH ---

class YanitYok(ValueError):
    """Bilgisayar süresi içinde yanıt vermedi."""


def uzakta(b, betik, sinir, sure_siniri=None, secenekler=()):
    """Betiği çalıştırır. Çıktının boyutu ve süresi sınırlıdır, karşı tarafın hata metni temizlenir."""
    ssh, *kalan = baglan.ssh_komutu(b)
    kod = base64.b64encode(betik.encode("utf-16-le")).decode("ascii")
    komut = [ssh, "-T", "-o", "ConnectTimeout=15", *secenekler, *kalan,
             baglan.POWERSHELL + " -NoLogo -NoProfile -NonInteractive -EncodedCommand " + kod]
    with subprocess.Popen(komut, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.PIPE) as surec:
        doldu = threading.Event()

        def durdur():
            doldu.set()
            surec.kill()
        sure = threading.Timer(sure_siniri or SSH_SINIRI, durdur)
        sure.start()
        try:
            with ThreadPoolExecutor(1) as havuz:
                hata = havuz.submit(surec.stderr.read, 4096)
                veri = surec.stdout.read(sinir + 1)
                if len(veri) > sinir:
                    surec.kill()
                    raise ValueError("Bilgisayar beklenenden büyük yanıt verdi.")
                hata = hata.result()
            # Sınırı dolduran hata akışı süreci bekletmesin.
            if len(hata) == 4096:
                surec.kill()
            surec.wait()
        finally:
            sure.cancel()
            if surec.poll() is None:
                surec.kill()
    if surec.returncode:
        if doldu.is_set():
            raise YanitYok("SSH ile okunamadı. Süre doldu.")
        raise ValueError("SSH ile okunamadı. " + temizle(hata.decode("utf-8", "replace")).strip())
    return veri.decode("ascii", "replace")


def uzaktakiler(b):
    sonuc = []
    for satir in uzakta(b, LISTELE, 64 << 10).splitlines():
        # Karşı taraftan gelen ad sonraki betiğe girer; yalnız uygulamanın kendi ad biçimi kabul edilir.
        if eslesme := re.fullmatch(rf"({GUNLUK}) ([0-9]{{1,12}})", satir):
            sonuc.append(Gunluk(ad_zamani(eslesme[1]), "bilgisayar", int(eslesme[2]), eslesme[1], bilgisayar=b,
                                kimlik=b.kimlik))
    return sonuc[:UZAK_ADET]


def metni(g):
    if g.metin is not None:
        return g.metin
    if not re.fullmatch(GUNLUK, g.ad):
        raise ValueError("Geçersiz günlük adı.")
    yanit = uzakta(g.bilgisayar, OKU.replace("@AD@", g.ad), UZAK_BAYT * 4 // 3 + 64)
    try:
        metin = base64.b64decode(yanit.strip(), validate=True).decode("utf-8-sig", "replace")
    except binascii.Error as hata:
        raise ValueError("Günlük yanıtı geçersiz.") from hata
    return ("(Yalnız son 1 MB gösteriliyor.)\n" if g.boyut > UZAK_BAYT else "") + metin


def bilgisayardan(args, anahtar, uyar):
    liste = baglan.bul(args, uyar, anahtar)
    if not any(b.numara == args.numara for b in liste):
        uyar("Uzak desteği açık değil, bilgisayardaki eski günlükler okunamadı.")
        return []
    return uzaktakiler(baglan.sec(liste, args.numara))


# --- Komut ---

def birlestir(kutu, uzak):
    """Aynı oturum iki kez gösterilmez. Bilgisayardaki tam metin, adları gizlenmiş kopyaya yeğlenir."""
    uzaktaki = {(g.kimlik, g.ad) for g in uzak}
    sonuc = {}
    for g in uzak + [k for k in kutu if k.ad is None or (k.kimlik, k.ad) not in uzaktaki]:
        # Yarıda kalan gönderim yinelenmiş olabilir. İçeriği farklı kayıt gizlenmez.
        sonuc.setdefault((g.kimlik, g.ad, g.metin) if g.ad else g.kaynak, g)
    return sorted(sonuc.values(), key=lambda g: (g.zaman, g.ad or ""), reverse=True)


def goster(g):
    metin = temizle(metni(g))
    print(f"\n=== {g.zaman} · {(g.kimlik or '-')[:8]} · {g.kaynak} ===\n{metin}")


def numara_coz(metin):
    if not re.fullmatch("[0-9]{1,3}", metin) or not int(metin):
        raise ValueError(metin)
    return int(metin)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("numara", type=numara_coz, help="atölye numarası, 1-999")
    parser.add_argument("--hepsi", action="store_true", help="bütün günlükleri sormadan yazdırır")
    parser.add_argument("--ag", action="append", type=baglan.ag_secenegi, metavar="192.168.1.0/24",
                        help="taranacak özel ağ; yinelenebilir")
    args = parser.parse_args()
    args.tunel = False  # Anahtar burada bir kez sorulur.

    def uyar(metin):
        print(temizle(str(metin)), file=sys.stderr)

    def dene(ad, islev, *girdi):
        try:
            return islev(*girdi)
        except (OSError, ValueError, RecursionError, http.client.HTTPException) as hata:
            uyar(f"{ad} okunamadı. {hata}")
            return []

    try:
        anahtar = os.environ.get("EGITMEN_ANAHTARI") or getpass.getpass("Eğitmen anahtarı (boş bırakılırsa yalnız SSH): ")
        kutu = dene("Log kutusu", kutudan, args.numara, anahtar, uyar) if anahtar else []
        liste = birlestir(kutu, dene("Bilgisayardaki günlükler", bilgisayardan, args, anahtar, uyar))
        if not liste:
            uyar(f"{args.numara} numaralı bilgisayarın günlüğü bulunamadı.")
            return 1
        kimlikler = sorted({g.kimlik[:8] for g in liste if g.kimlik})
        if len({g.kimlik for g in liste if g.kimlik}) > 1:
            uyar(f"{args.numara} numarası birden çok kurulumda var: {', '.join(kimlikler)}."
                 " Numara iki bilgisayara verilmiş veya bir kayıt taklit olabilir. " + baglan.NUMARA_DUZELT)
        if args.hepsi:
            for g in liste:
                dene("Günlük", goster, g)
            return 0
        while True:
            for i, g in enumerate(liste, 1):
                print(f"{i:3}) {g.zaman}  {(g.kimlik or '-')[:8]:8}  {max(1, g.boyut // 1024):5} KB  {g.kaynak}")
            yanit = baglan.sor(f"Hangisi? (1-{len(liste)}, çıkmak için Enter): ")
            if not yanit:
                return 0
            if re.fullmatch("[0-9]{1,4}", yanit) and 1 <= int(yanit) <= len(liste):
                dene("Günlük", goster, liste[int(yanit) - 1])
    except (KeyboardInterrupt, EOFError):
        return 130


if __name__ == "__main__":
    baglan.calistir(main)
