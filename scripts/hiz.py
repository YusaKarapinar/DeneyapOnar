"""Uygulamanın nerede zaman harcadığını günlüklerdeki sürelerden gösterir.

  hiz.py                  uzak desteği açık bütün bilgisayarlar
  hiz.py 12               yalnız 12 numara
  hiz.py --son 5          bilgisayar başına yalnız son 5 günlük
  hiz.py --dosya a.log    SSH yerine eldeki günlükler

Yalnız okur, bilgisayarda yeni ölçüm başlatmaz.
"""
import argparse
import base64
import binascii
import re
import statistics
import sys
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from pathlib import Path

# "python3 -I" betiğin klasörünü yola eklemez. Sona eklenir, standart kitaplığın önüne geçemez.
sys.path.append(str(Path(__file__).resolve().parent))
import baglan
import gecmis
import sinif

YANIT_SINIRI = 4 << 20
EN_COK_PARCA = 8
# Satırları src/Core/GunlukSatiri.cs (Sure) ve UzakDestek.Adim yazar.
DAMGA = r"(?:\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d )?"
SURE = re.compile(rf"^{DAMGA}Süre • (.+?) • (.+)$")
ADIM = re.compile(rf"^{DAMGA}([^•]+) • (?:çıkış 0 • )?(\d+) ms$")
PARCA = re.compile(r"^(.*?) ?(\d+(?:,\d+)?) (ms|sn)(?: \(.*\))?$")
# Bu işlemler her aşamada baştan beri geçen süreyi yazar.
BIRIKEN = ("Açılış", "Uzak destek açılışı", "Uzak destek kapanışı", "Tünel denemesi")
ADIMLAR = "Uzak destek ve onarım adımları"

OKU = gecmis.DIZIN + f"""$a=@(Get-ChildItem -LiteralPath $d -Filter *.log -File |
 Where-Object {{ $_.Name -cmatch '^{gecmis.GUNLUK}$' -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }} |
 Sort-Object Name -Descending | Select-Object -First @SON@)
[Array]::Reverse($a)
$s=New-Object Text.StringBuilder
foreach($g in $a){{
 $f=[IO.File]::Open($g.FullName,'Open','Read','ReadWrite,Delete')
 try{{
  [void]$f.Seek(-[Math]::Min($f.Length,{gecmis.UZAK_BAYT}),'End')
  $o=New-Object IO.StreamReader $f
  while($null -ne ($l=$o.ReadLine())){{ if($l.EndsWith(' ms') -or $l.Contains('Süre ')){{ [void]$s.Append($l).Append("`n") }} }}
 }}finally{{$f.Dispose()}}
}}
[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s.ToString()))
"""


@dataclass
class Islem:
    toplam: list = field(default_factory=list)
    parca: dict = field(default_factory=dict)


def parcala(metin):
    """"ad 12 ms" ve "ad 1,2 sn" parçalarını saniyeye çevirir. Ayraç içindeki ayrıntı atlanır."""
    for p in re.split(r", (?![^(]*\))", metin):
        if m := PARCA.match(p):
            yield m[1], float(m[2].replace(",", ".")) / (1000 if m[3] == "ms" else 1)


def topla(metinler):
    """İşlem adına göre her çalışmanın toplamını ve parçalarını toplar. Sıra günlükteki sıradır."""
    islemler, takilma = {}, []
    for satir in (s for metin in metinler for s in metin.splitlines()):
        if m := SURE.match(satir):
            konu, parcalar = m[1].split(",")[0], list(parcala(m[2]))
            if konu == "Arayüz":
                takilma += [s for ad, s in parcalar if ad == "toplam"]
                continue
            if konu == "Tünel programı":
                # Parçalar kaynak adı, saat aralığı ve süredir.
                parcalar = [(m[2].split(", ")[0], s) for _, s in parcalar]
            if not parcalar:
                continue
            if konu in BIRIKEN:
                onceki, farklar = 0.0, []
                for ad, s in parcalar:
                    if ad != "toplam":
                        farklar.append((ad, max(0.0, s - onceki)))
                        onceki = s
                # Onayda geçen süre uygulamanın değil, kişinindir.
                parcalar = [(ad, s) for ad, s in farklar if ad != "onay"]
                toplam = sum(s for _, s in parcalar)
                if bitis := [s for ad, s in parcala(m[2]) if ad == "toplam"]:
                    son = max(0.0, bitis[0] - onceki)
                    if son >= 0.1:
                        parcalar.append(("kalan", son))
                        toplam += son
            else:
                toplam = next((s for ad, s in parcalar if ad == "toplam"), sum(s for _, s in parcalar))
                parcalar = [(ad, s) for ad, s in parcalar if ad != "toplam"]
            i = islemler.setdefault(konu, Islem())
            i.toplam.append(toplam)
        # Program satırları aynı süreyi adımdan ayrıca yazar, iki kez sayılmaz.
        elif (m := ADIM.match(satir)) and not re.search(r"\.exe$|çıkış -?\d+$", m[1]):
            i = islemler.setdefault(ADIMLAR, Islem())
            parcalar = [(m[1], int(m[2]) / 1000)]
        else:
            continue
        for ad, s in parcalar:
            i.parca.setdefault(ad, []).append(s)
    return islemler, takilma


def sn(s):
    return f"{s:.1f}".replace(".", ",") + " sn"


def rapor(islemler, takilma):
    """En uzun süren işlem üstte. Parçalar ortanca süreye göre sıralanır."""
    orta = statistics.median
    adimlar = islemler.get(ADIMLAR)
    for ad, i in sorted(((a, i) for a, i in islemler.items() if a != ADIMLAR), key=lambda x: -orta(x[1].toplam)):
        yield f"{ad} · {len(i.toplam)} kez · ortanca {sn(orta(i.toplam))}, en uzun {sn(max(i.toplam))}, son {sn(i.toplam[-1])}"
        yield from _parcalar(i.parca)
        yield ""
    if adimlar:
        yield ADIMLAR
        yield from _parcalar(adimlar.parca)
        yield ""
    if takilma:
        yield f"Pencere takılması · {len(takilma)} kayıt, toplam {sn(sum(takilma))}"


def _parcalar(parca):
    orta = {ad: statistics.median(s) for ad, s in parca.items()}
    secilen = [ad for ad in sorted(orta, key=orta.get, reverse=True) if orta[ad] >= 0.05][:EN_COK_PARCA]
    if not secilen:
        return
    en, enuzun = max(map(len, secilen)), orta[secilen[0]]
    for ad in secilen:
        cubuk = "█" * max(1, round(20 * orta[ad] / enuzun))
        yield f"  {ad.ljust(en)}  {sn(orta[ad]):>8}  {cubuk.ljust(20)}  son {sn(parca[ad][-1])}"


def bilgisayardan(b, son):
    yanit = gecmis.uzakta(b, OKU.replace("@SON@", str(son)), YANIT_SINIRI, secenekler=sinif.SORUSUZ)
    try:
        return gecmis.temizle(base64.b64decode(yanit.strip(), validate=True).decode("utf-8", "replace"))
    except binascii.Error as hata:
        raise ValueError("Günlük yanıtı geçersiz.") from hata


def adet(metin):
    if not re.fullmatch("[0-9]{1,3}", metin) or not int(metin):
        raise ValueError(metin)
    return int(metin)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("numara", nargs="?", type=gecmis.numara_coz, help="atölye numarası, 1-999")
    parser.add_argument("--son", type=adet, default=50, help="bilgisayar başına okunan son günlük sayısı (50)")
    parser.add_argument("--dosya", nargs="+", type=Path, help="bilgisayar yerine bu günlükler okunur")
    parser.add_argument("--ag", action="append", type=baglan.ag_secenegi, metavar="192.168.1.0/24",
                        help="taranacak özel ağ; yinelenebilir")
    args = parser.parse_args()

    def uyar(metin):
        print(gecmis.temizle(str(metin)), file=sys.stderr)

    try:
        if args.dosya:
            metinler = [gecmis.temizle(d.read_text("utf-8-sig", "replace")) for d in args.dosya]
        else:
            liste = baglan.birlestir(baglan.yerelde_bul(args.ag or baglan.aglar(uyar), uyar), [])
            liste = [b for b in liste if args.numara in (None, b.numara)]
            if not liste:
                uyar("Uzak desteği açık bilgisayar bulunamadı.")
                return 1

            def oku(b):
                try:
                    return bilgisayardan(b, args.son)
                except (OSError, ValueError) as hata:
                    uyar(f"{b.ad}: " + sinif.neden(b, str(hata)))
                    return None
            with ThreadPoolExecutor(sinif.AYNI_ANDA) as havuz:
                sonuc = list(zip(liste, havuz.map(oku, liste)))
            metinler = [m for _, m in sonuc if m is not None]
            print("Bilgisayar: " + ", ".join(gecmis.temizle(b.ad) for b, m in sonuc if m is not None) + "\n")
        islemler, takilma = topla(metinler)
        if not islemler:
            uyar("Günlüklerde süre kaydı bulunamadı.")
            return 1
        print(*rapor(islemler, takilma), sep="\n")
        return 0
    except OSError as hata:
        uyar(hata)
        return 1
    except KeyboardInterrupt:
        return 130


if __name__ == "__main__":
    baglan.calistir(main)
