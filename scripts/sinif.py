"""Uzak desteği açık bütün atölye bilgisayarlarında teşhis çalıştırır ve durumu tek ekranda gösterir.

  sinif.py                      yerel ağdaki bilgisayarları denetler
  sinif.py --ag 10.20.4.0/22    taranacak ağı elle verir

Yalnız okur, onarım yapmaz. Uzak desteği kapalı bilgisayar listede görünmez.
"""
import argparse
import base64
import binascii
import json
import re
import sys
import threading
from collections import Counter
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import dataclass
from pathlib import Path

# "python3 -I" betiğin klasörünü yola eklemez. Sona eklenir, standart kitaplığın önüne geçemez.
sys.path.append(str(Path(__file__).resolve().parent))
import baglan
import gecmis

AYNI_ANDA = 48  # Bir sınıf tek seferde denetlenir, takılan bilgisayarlar sırayı tıkamaz.
SATIR_SINIRI = 40
TESHIS_SURESI = 150
SSH_SURESI = TESHIS_SURESI + 30
YANIT_SINIRI = 256 << 10
# Aynı anda çok bağlantı açılır. Parola veya sunucu anahtarı sorusu karışır, bu yüzden soru yerine hata alınır.
SORUSUZ = ("-o", "BatchMode=yes")
# Kart takılı olmaması arayüzde olduğu gibi sorun sayılmaz. Metni src/Core/Kontroller.cs yazar.
KART_YOK = "Desteklenen kart takılı değil."

# Yalnız yöneticinin yazabildiği Program Files kopyası çalıştırılır. Taşınabilir kopya yönetici yetkisiyle açılmaz.
TESHIS = f"""$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$exe=[IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'),'KartOnar','KartOnar.exe')
if(-not [IO.File]::Exists($exe)){{'YOK';exit 0}}
function Calistir([string]$arguman){{
 $b=New-Object Diagnostics.ProcessStartInfo $exe,$arguman
 $b.UseShellExecute=$false; $b.CreateNoWindow=$true; $b.RedirectStandardOutput=$true
 $b.StandardOutputEncoding=New-Object Text.UTF8Encoding $false
 $s=[Diagnostics.Process]::Start($b)
 $o=$s.StandardOutput.ReadToEndAsync()
 if(-not $o.Wait({TESHIS_SURESI * 1000})){{$s.Kill();return $null}}
 $o.Result.Trim()
}}
$surum=Calistir '--surum'
$sonuc=Calistir '--teshis --json'
if($null -eq $surum -or $null -eq $sonuc){{'SURE';exit 0}}
foreach($m in $surum,$sonuc){{[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($m))}}
"""


@dataclass(frozen=True)
class Sonuc:
    bilgisayar: baglan.Bilgisayar
    durum: str
    ayrinti: str = ""
    surum: str = "-"


def coz(yanit):
    """Karşı taraftan gelen sürümü ve teşhisi doğrular. Sürümü ve sorunlu denetimleri verir."""
    try:
        surum, teshis = (base64.b64decode(s, validate=True).decode("utf-8") for s in yanit.split())
        satirlar = json.loads(teshis)
    except (binascii.Error, ValueError, RecursionError) as hata:
        raise ValueError("Teşhis yanıtı geçersiz.") from hata
    if not (re.fullmatch(r"[0-9A-Za-z.+-]{1,40}", surum) and isinstance(satirlar, list)
            and 0 < len(satirlar) <= SATIR_SINIRI):
        raise ValueError("Teşhis yanıtı geçersiz.")
    sorunlar = []
    for s in satirlar:
        if not (isinstance(s, dict) and isinstance(s.get("id"), str) and re.fullmatch(r"\w[\w:. -]{0,39}", s["id"])
                and s.get("durum") in ("Tamam", "Bilgi", "Uyari", "Hata")):
            raise ValueError("Teşhis yanıtı geçersiz.")
        if s["durum"] in ("Tamam", "Bilgi") or s["id"] == "port" and str(s.get("mesaj")).startswith(KART_YOK):
            continue
        sorunlar.append(s["id"] + (" (uyarı)" if s["durum"] == "Uyari" else ""))
    return surum, sorunlar


def neden(b, metin):
    """SSH hatasını eğitmenin yapacağı işe çevirir."""
    if "Host key verification failed" in metin:
        if "IDENTIFICATION HAS CHANGED" in metin:
            return "sunucu anahtarı değişmiş, bilgisayar taklit olabilir"
        nasil = f"baglan {b.numara} ile" if b.numara else "elle"
        return f"sunucu anahtarı henüz onaylanmadı, önce {nasil} bağlanın"
    if "Permission denied" in metin:
        return "eğitmen anahtarı kabul edilmedi, ssh-add ~/.ssh/deneyap_ed25519 ile yükleyin"
    return " ".join(metin.split())[:120]


def denetle(b):
    try:
        yanit = gecmis.uzakta(b, TESHIS, YANIT_SINIRI, SSH_SURESI, SORUSUZ).strip()
        if yanit == "YOK":
            return Sonuc(b, "denetlenemedi", "KartOnar Program Files'a kurulu değil")
        if yanit == "SURE":
            return Sonuc(b, "yanıt vermedi", "teşhis süresinde bitmedi")
        surum, sorunlar = coz(yanit)
        return Sonuc(b, "sorunlu" if sorunlar else "sağlam", ", ".join(sorunlar), surum)
    except gecmis.YanitYok:
        return Sonuc(b, "yanıt vermedi")
    except (OSError, ValueError) as hata:
        metin = str(hata)
        if re.search("timed out|No route to host", metin):
            return Sonuc(b, "yanıt vermedi")
        return Sonuc(b, "denetlenemedi", neden(b, metin))


def hepsini_denetle(liste, ilerle):
    sonuclar = {}
    dur = threading.Event()

    def calis(b):
        # Ctrl+C açık bağlantıları kapatınca boşalan iş parçacığı sıradakini başlatmasın.
        return None if dur.is_set() else denetle(b)
    havuz = ThreadPoolExecutor(AYNI_ANDA)
    try:
        isler = {havuz.submit(calis, b): i for i, b in enumerate(liste)}
        for adet, biten in enumerate(as_completed(isler), 1):
            sonuclar[isler[biten]] = biten.result()
            ilerle(f"{adet}/{len(liste)} bilgisayar denetlendi")
    except KeyboardInterrupt:
        dur.set()
        raise
    finally:
        havuz.shutdown(cancel_futures=True)
    return [sonuclar[i] for i in range(len(liste))]


def ozet(sonuclar):
    adet = Counter(s.durum for s in sonuclar)
    return ", ".join(f"{adet[d]} {d}" for d in ("sağlam", "sorunlu", "yanıt vermedi", "denetlenemedi")
                     if adet[d] or d in ("sağlam", "sorunlu"))


def rapor(sonuclar):
    yield ozet(sonuclar)
    yield "Uzak desteği kapalı bilgisayarlar görünmez."
    yield ""
    satirlar = [("No", "Bilgisayar", "Sürüm", "Sonuç")]
    satirlar += [(str(s.bilgisayar.numara or "-"), s.bilgisayar.ad, s.surum,
                  s.durum + (": " + s.ayrinti if s.ayrinti else "")) for s in sonuclar]
    enler = [max(map(len, sutun)) for sutun in zip(*satirlar)]
    for satir in satirlar:
        yield "  ".join(h.ljust(en) for h, en in zip(satir, enler)).rstrip()

    def yerler(secilen):
        return ", ".join(f"{b.ad} ({b.ip})" for b in secilen)
    bilgisayarlar = [s.bilgisayar for s in sonuclar]
    notlar = []
    if numarasiz := [b for b in bilgisayarlar if b.numara is None]:
        notlar.append("Numarası olmayan: " + yerler(numarasiz))
    for numara, kac in sorted(Counter(b.numara for b in bilgisayarlar if b.numara).items()):
        if kac > 1:
            notlar.append(f"Aynı numara ({numara}): " + yerler(b for b in bilgisayarlar if b.numara == numara))
    if notlar:
        yield ""
        yield from notlar


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--ag", action="append", type=baglan.ag_secenegi, metavar="192.168.1.0/24",
                        help=f"taranacak özel ağ, en çok /{baglan.EN_GENIS}; yinelenebilir")
    args = parser.parse_args()

    def uyar(metin):
        print(metin, file=sys.stderr)

    try:
        # Tünel kayıtlarına bakılmaz. Log kutusuna herkes kayıt ekleyebilir, tek tek onay gerekirdi.
        liste = baglan.birlestir(baglan.yerelde_bul(args.ag or baglan.aglar(uyar), uyar), [])
        if not liste:
            uyar("Uzak desteği açık bilgisayar bulunamadı. Uzak desteği kapalı bilgisayarlar görünmez.")
            return 1
        baglan.kimlik_uyar(liste, uyar)
        sonuclar = hepsini_denetle(liste, uyar)
        print(*rapor(sonuclar), sep="\n")
        return 0 if all(s.durum == "sağlam" for s in sonuclar) else 1
    except KeyboardInterrupt:
        return 130


if __name__ == "__main__":
    sys.exit(main())
