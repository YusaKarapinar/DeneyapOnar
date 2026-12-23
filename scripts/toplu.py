"""Seçilen atölye bilgisayarlarında aynı teşhisi, onarımı veya KartOnar güncellemesini çalıştırır.

  toplu.py 12,15,20-25 teshis      yalnız denetler
  toplu.py 12,15 onar CH340        verilen bileşeni onarır
  toplu.py hepsi onar hepsi        bulunan bütün bilgisayarlarda hatalı bileşenleri onarır
  toplu.py hepsi guncelle          KartOnar'ı günceller

Başlamadan önce bilgisayarları gösterir ve onay ister. Uzak desteği kapalı bilgisayar bulunamaz.
"""
import argparse
import base64
import binascii
import re
import sys
import time
from pathlib import Path

# "python3 -I" betiğin klasörünü yola eklemez. Sona eklenir, standart kitaplığın önüne geçemez.
sys.path.append(str(Path(__file__).resolve().parent))
import baglan
import gecmis
import sinif

# Uygulamanın --onar için kabul ettiği değerler. Yazımı src/Core/Kontroller.cs belirler.
BILESENLER = ("port", "arduino-ide", "deneyap:esp32", "arduino:avr", "CP210x", "CH340", "kutuphaneler", "hepsi")
AYNI_ANDA = 4  # Onarım yüzlerce MB indirebilir. Okul ağı ve ortak indirme kaynağı dolmasın.
# Beklemeyi bırakmak bağlantıyı kapatır, sonuç da öğrenilemez. Bu yüzden onarım, uzak desteğin kendi süresi
# kadar beklenir.
ONARIM_SURESI = baglan.DESTEK_SURESI
GUNCELLEME_SURESI = 15 * 60
CIKTI_SINIRI = 64 << 10  # Karakter. Sonuç çıktının sonundadır.
# Kısa ağ kesintisi işi durdurmaz. Kopan bağlantı yaklaşık beş dakikada anlaşılır.
SECENEKLER = (*sinif.SORUSUZ, "-o", "ServerAliveInterval=15", "-o", "ServerAliveCountMax=20")
# Bu hatalar bağlantı kurulmadan oluşur. Uzakta hiçbir şey başlamamıştır.
BAGLANAMADI = re.compile(r"ssh: connect to host |Host key verification failed|\S+: Permission denied \(")
BASARILI = ("başarılı", "sağlam", "sorunlu")
BASARISIZ = ("başarısız", "yanıt vermedi", "bakılamadı")
ISARET = {"başarılı": ("✓", "32"), "sağlam": sinif.ISARET["sağlam"], "başarısız": ("✗", "31"),
          "sorunlu": sinif.ISARET["sorunlu"], "yeniden başlatılmalı": ("!", "33"), "bilinmiyor": ("?", "33"),
          "yanıt vermedi": sinif.ISARET["yanıt vermedi"], "bakılamadı": sinif.ISARET["bakılamadı"],
          "başlamadı": ("-", "2")}
# "Hata: " öneki olmadan yazılan iletiler. Metinlerini src/Core/Oturum.cs yazar.
KESILDI = {"Konsol kullanıcısı değişti.":
           "İş sürerken Windows'ta oturum açan kullanıcı değişti. Öğrencinin oturumunu açıp yeniden deneyin.",
           "Manifest okunamadı; onarım durduruldu.":
           "KartOnar kendi dosyasını okuyamadı. KartOnar'ı yeniden kurup deneyin."}
# Metni src/Core/KonsolSonucu.cs yazar.
KAPATMA_ONAYI = "Süreç kapatma için onay gerekiyor."
ANLASILMADI = "KartOnar beklenen yanıtı vermedi. Bilgisayara bağlanıp KartOnar'ı açarak bakın."

# Yalnız Program Files kopyası çalıştırılır. İş bitene kadar beklenir, çünkü betik biterse Windows SSH sunucusu
# altındaki süreçleri de kapatabilir.
CALISTIR = f"""$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$exe=[IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'),'KartOnar','KartOnar.exe')
if(-not [IO.File]::Exists($exe)){{'YOK';exit 0}}
$suren=@(Get-CimInstance Win32_Process -Filter "Name='KartOnar.exe'" |
 Where-Object {{ $_.CommandLine -match ' --(onar|guncelle)( |$)' }})
if($suren.Count){{'SURUYOR';exit 0}}
$b=New-Object Diagnostics.ProcessStartInfo $exe,'@ARGUMAN@'
$b.UseShellExecute=$false; $b.CreateNoWindow=$true; $b.RedirectStandardOutput=$true
$b.StandardOutputEncoding=New-Object Text.UTF8Encoding $false
try{{$s=[Diagnostics.Process]::Start($b)}}catch{{'BASLAMADI';exit 0}}
$m=$s.StandardOutput.ReadToEndAsync().Result
$s.WaitForExit()
if($m.Length -gt {CIKTI_SINIRI}){{$m=$m.Substring($m.Length-{CIKTI_SINIRI})}}
[string]$s.ExitCode+' '+[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($m))
"""


# --- Seçim ---

def numaralar(metin):
    """"12,15,20-25" metnini sayılara çevirir."""
    sonuc = set()
    for parca in metin.split(","):
        m = re.fullmatch(r"([0-9]{1,3})(?:-([0-9]{1,3}))?", parca.strip())
        ilk, son = (int(m[1]), int(m[2] or m[1])) if m else (0, 0)
        if not 1 <= ilk <= son:
            raise argparse.ArgumentTypeError("numaralar 12,15,20-25 biçiminde ve 1-999 arasında olmalı")
        sonuc.update(range(ilk, son + 1))
    return sonuc


def hedefler(metin):
    return None if metin == "hepsi" else numaralar(metin)


def kumele(liste):
    """Aynı numarayı veya kurulum kimliğini taşıyan kayıtları bir araya toplar."""
    kumeler = []
    for b in liste:
        ayni = [k for k in kumeler
                if any(b.numara and b.numara == x.numara or b.kimlik and b.kimlik == x.kimlik for x in k)]
        kumeler = [k for k in kumeler if k not in ayni] + [[x for k in ayni for x in k] + [b]]
    return kumeler


def sec(liste, istenen):
    """İstenen bilgisayarları verir. Aynı numarayı veya kimliği taşıyanları eğitmene sorar."""
    secilen = []
    # Kümeler bütün listeden kurulur. İstenenin kimliği başka numarada da varsa o da sorulur.
    for kume in kumele(liste):
        if istenen is not None and not any(b.numara in istenen for b in kume):
            continue
        if len(kume) > 1:
            print("", "Bu bilgisayarların numarası veya kimliği aynı, biri yanlış olabilir.",
                  *baglan.tablo(kume, time.time(), sirali=True), sep="\n", file=sys.stderr)
            yanit = baglan.sor("Hangileri? (ör. 1 veya 1,2; hiçbiri için Enter): ")
            try:
                sira = numaralar(yanit) if yanit else set()
            except argparse.ArgumentTypeError:
                sira = {0}
            if not sira <= set(range(1, len(kume) + 1)):
                raise ValueError("Bu sırada bir bilgisayar yok. Komutu yeniden çalıştırıp listedeki sıra numarasını yazın.")
            kume = [b for i, b in enumerate(kume, 1) if i in sira]
            if len({b.kimlik for b in kume}) < len(kume):
                raise ValueError("Kimliği aynı olanlardan yalnız birini seçin. Komutu yeniden çalıştırın.")
        secilen += kume
    return [b for b in liste if b in secilen]


# --- Uzak işlem ---

def kisalt(metin):
    return " ".join(metin.split())[:200]


def hata_metni(metin):
    """Uygulamanın hatasını yapılacak işe çevirir. Tanınmayan hata olduğu gibi yazılır."""
    if metin.startswith(KAPATMA_ONAYI):
        return "Açık bir program işi engelliyor. Arduino IDE'yi ve kartı kullanan programları kapatıp yeniden deneyin."
    return "KartOnar şu hatayı verdi: " + metin


def onarim_sonucu(kod, metin, bilesen):
    """--onar çıktısını yorumlar. Takılı kart olmaması çıkış kodunu 1 yapar ama başarısızlık sayılmaz."""
    satirlar = metin.splitlines()
    teshis = {m[1]: (m[2], m[3]) for s in satirlar
              if (m := re.fullmatch(r"(\w[\w:. -]{0,39}) \| (Tamam|Bilgi|Uyari|Hata) \| (.*)", s))}
    if kesildi := next((KESILDI[s] for s in satirlar if s in KESILDI), None):
        return "başarısız", kesildi
    if hata := next((s.removeprefix("Hata: ") for s in satirlar if s.startswith("Hata: ")), None):
        return "başarısız", hata_metni(hata)
    if not teshis:
        return "başarısız", ANLASILMADI
    if "Teşhis" in teshis:
        return "başarısız", "Onarımdan sonra bilgisayar kontrol edilemedi. Yeniden deneyin."
    if "Yeniden başlatma gerekli." in satirlar:
        return "yeniden başlatılmalı", "Bilgisayarı yeniden başlatın, sonra teşhisle bakın."
    if kod == 0:
        return "başarılı", ""
    if bilesen != "hepsi" and not any(re.match(r"\[\d+/\d+\] ", s) for s in satirlar):
        return "başarısız", "Onarım başlamadı. KartOnar şunu yazdı: " + satirlar[0]
    kart_yok = bilesen != "port" and teshis.get("port", ("", ""))[1].startswith(sinif.KART_YOK)
    sorunlu = {ad: durum for ad, (durum, _) in teshis.items()
               if durum in ("Uyari", "Hata") and not (ad == "port" and kart_yok)}
    kalan = ", ".join(sinif.ADLAR.get(ad, ad) + (" (uyarı)" if d == "Uyari" else "") for ad, d in sorunlu.items())
    if bilesen == "hepsi":
        # hepsi uyarıları onarmaz, yeniden denemek de değiştirmez. Satırı eksik bileşen onarılmış sayılmaz.
        tamam = "Hata" not in sorunlu.values() and teshis.keys() >= set(BILESENLER) - {"hepsi"}
    else:
        tamam = teshis.get(bilesen, ("", ""))[0] == "Tamam"
    if not tamam:
        return "başarısız", f"Hâlâ sorunlu: {kalan}. Bilgisayara bağlanıp bakın." if kalan else ANLASILMADI
    if sorunlu:
        return "başarılı", "Başka sorunlar da var: " + kalan
    return ("başarılı", "Kart takılı değil.") if kart_yok else ("başarısız", ANLASILMADI)


def guncelleme_sonucu(kod, metin):
    if kod == 0 and (m := re.search(r"^(Güncel|Güncellendi): (?:\S+ → )?([0-9A-Za-z.+-]{1,40})$", metin, re.MULTILINE)):
        return "başarılı", "Zaten günceldi." if m[1] == "Güncel" else "Güncellendi.", m[2]
    hata = re.search(r"^Hata: (.+)", metin, re.MULTILINE | re.DOTALL)
    return "başarısız", hata_metni(hata[1]) if hata else ANLASILMADI, "-"


def bilinmiyor(b, neden):
    nasil = f"Önce şunu yazın: toplu {b.numara} teshis" if b.numara else "Önce bilgisayara gidip bakın."
    return sinif.Sonuc(b, "bilinmiyor", f"{neden} İş sürüyor veya yarım kalmış olabilir. {nasil}")


def calistir(b, islem, bilesen):
    """Onarımı veya güncellemeyi çalıştırır. Sonuç alınamadıysa başarılı ya da başarısız saymaz."""
    if islem == "onar" and bilesen in BILESENLER:
        arguman, sure = "--onar " + bilesen, ONARIM_SURESI
    elif islem == "guncelle" and bilesen is None:
        arguman, sure = "--guncelle", GUNCELLEME_SURESI
    else:
        raise ValueError("Geçersiz işlem.")
    betik = CALISTIR.replace("@ARGUMAN@", arguman)

    def sonuc(durum, ayrinti, surum="-"):
        return sinif.Sonuc(b, durum, kisalt(ayrinti), surum)
    try:
        yanit = gecmis.uzakta(b, betik, CIKTI_SINIRI * 5, sure, SECENEKLER).strip()
    except gecmis.YanitYok:
        return bilinmiyor(b, "Çok uzun sürdü, beklemeyi bıraktık.")
    except ValueError as hata:
        if not BAGLANAMADI.search(str(hata)):
            return bilinmiyor(b, "Bağlantı koptu.")
        if "ssh: connect to host" in str(hata):
            return sonuc("başarısız", "Bilgisayara ulaşılamadı. Açık ve aynı ağda olduğundan emin olup yeniden deneyin.")
        return sonuc("başarısız", sinif.neden(b, str(hata)))
    except OSError as hata:
        return sonuc("başarısız", f"Bu bilgisayarda ssh programı açılamadı, kurulu olduğundan emin olun. ({hata})")
    if baslamadi := {"YOK": "KartOnar bu bilgisayarda kurulu değil. Önce kurun.",
                     "SURUYOR": "Önceki onarım veya güncelleme hâlâ sürüyor. Bitince yeniden deneyin.",
                     "BASLAMADI": "KartOnar açılamadı. Bilgisayarı yeniden başlatıp deneyin."}.get(yanit):
        return sonuc("başarısız", baslamadi)
    try:
        kod, _, veri = yanit.partition(" ")
        if not re.fullmatch("-?[0-9]{1,11}", kod):
            raise ValueError(kod)
        metin = gecmis.temizle(base64.b64decode(veri, validate=True).decode("utf-8", "replace"))
    except (binascii.Error, ValueError):
        return bilinmiyor(b, "Bilgisayarın yanıtı anlaşılamadı.")
    if islem == "guncelle":
        return sonuc(*guncelleme_sonucu(int(kod), metin))
    return sonuc(*onarim_sonucu(int(kod), metin, bilesen))


# --- Komut ---

def islem_adi(islem, bilesen):
    return {"teshis": "Teşhis", "guncelle": "KartOnar güncellemesi"}.get(islem) or f"Onarım · {bilesen}"


def onayla(liste, islem, bilesen, uyar):
    print("", *baglan.tablo(liste, time.time()), "", sep="\n", file=sys.stderr)
    uyar(f"İşlem: {islem_adi(islem, bilesen)}")
    if bilesen in ("arduino-ide", "hepsi"):
        uyar("Arduino IDE onarılırsa ayarları yedeklenip sıfırlanır. Sketch dosyaları korunur.")
    if islem == "onar":
        uyar("Öğrenciler Arduino IDE'yi kapatsın. Açık programlar zorla kapatılmaz, onarım o bilgisayarda durur.")
    return baglan.sor(f"{len(liste)} bilgisayarda başlatılsın mı? (e/H): ").lower() == "e"


def yurut(liste, islem, bilesen, ilerle):
    """İşlemi çalıştırıp sonuçları yazar. Başarısız olanlar için her seferinde yeniden onay ister."""
    sonuclar = {}

    def calis(b):
        sonuclar[b] = bilinmiyor(b, "Yarıda kestiniz.")
        sonuclar[b] = sinif.denetle(b) if islem == "teshis" else calistir(b, islem, bilesen)
        return sonuclar[b]

    def yaz():
        ilerle("")
        sinif.yaz([sonuclar.get(b) or sinif.Sonuc(b, "başlamadı") for b in liste], ISARET)
    kalan = liste
    while kalan:
        for b in kalan:
            sonuclar.pop(b, None)
        try:
            sinif.hepsini_denetle(kalan, ilerle, calis, sinif.AYNI_ANDA if islem == "teshis" else AYNI_ANDA,
                                  "tamamlandı")
        except KeyboardInterrupt:
            yaz()
            raise
        yaz()
        kalan = [b for b in liste if sonuclar[b].durum in BASARISIZ]
        if kalan and baglan.sor(f"Olmayan {len(kalan)} bilgisayarda yeniden denensin mi? (e/H): ").lower() != "e":
            break
    return all(s.durum in BASARILI for s in sonuclar.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("bilgisayarlar", type=hedefler, help="atölye numaraları (12,15,20-25) veya hepsi")
    parser.add_argument("islem", choices=("teshis", "onar", "guncelle"))
    parser.add_argument("bilesen", nargs="?", choices=BILESENLER, help="yalnız onar ile: " + ", ".join(BILESENLER),
                        metavar="bilesen")
    parser.add_argument("--ag", action="append", type=baglan.ag_secenegi, metavar="192.168.1.0/24",
                        help=f"taranacak özel ağ, en çok /{baglan.EN_GENIS}; yinelenebilir")
    args = parser.parse_args()
    if (args.islem == "onar") != (args.bilesen is not None):
        parser.error("bileşen yalnız onar ile ve zorunlu olarak verilir: " + ", ".join(BILESENLER))

    yazdir, ilerle = sinif.ekran()

    def uyar(metin):
        yazdir(gecmis.temizle(str(metin)))

    try:
        ilerle("Bilgisayarlar aranıyor…")
        # Tünel kayıtlarına bakılmaz. Log kutusuna herkes kayıt ekleyebilir.
        liste = baglan.birlestir(baglan.yerelde_bul(args.ag or baglan.aglar(uyar), uyar), [])
        ilerle("")
        baglan.kimlik_uyar(liste, uyar)
        eksik = sorted((args.bilgisayarlar or set()) - {b.numara for b in liste})
        if eksik:
            uyar(f"Bulunamayan numaralar: {', '.join(map(str, eksik))}. Bu bilgisayarlarda uzak desteği açın.")
        secilen = sec(liste, args.bilgisayarlar)
        if not secilen:
            uyar("İşlem yapılacak bilgisayar yok. Bilgisayarlarda uzak desteği açıp yeniden deneyin.")
            return 1
        if not onayla(secilen, args.islem, args.bilesen, uyar):
            uyar("Onay vermediniz, hiçbir şey yapılmadı.")
            return 1
        return 0 if yurut(secilen, args.islem, args.bilesen, ilerle) and not eksik else 1
    except (OSError, ValueError) as hata:
        uyar(hata)
        return 1
    except KeyboardInterrupt:
        return 130


if __name__ == "__main__":
    baglan.calistir(main)
