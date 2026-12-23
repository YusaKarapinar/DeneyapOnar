"""Uzak desteği açık atölye bilgisayarlarını listeler ve eğitmen anahtarıyla SSH bağlantısı kurar.

  baglan.py            açık bilgisayarları listeler
  baglan.py 12         12 numaralı bilgisayara bağlanır
  baglan.py K7M2QX     destek kodunun gösterdiği tünele bağlanır

Bilgisayarlar yerel ağda 22 numaralı portun SSH sürüm satırından bulunur. EGITMEN_ANAHTARI ortam
değişkeni varsa veya --tunel verilirse log kutusundaki tünel kayıtları da kullanılır.
"""
import argparse
import base64
import binascii
import getpass
import http.client
import ipaddress
import json
import os
import re
import shlex
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, replace
from pathlib import Path

SUNUCU = "https://kartonar-log.nisa5403.workers.dev"
# Cloudflare varsayilan Python-urllib istemcisini 403 ile reddediyor.
ISTEMCI = {"User-Agent": "KartOnar-baglan"}
OZEL = tuple(map(ipaddress.ip_network, ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")))
EN_GENIS = 20  # Daha geniş ağ taranmaz.
SSH_SURESI = 1.5
DESTEK_SURESI = 2 * 60 * 60
YANIT_SINIRI = 4 << 20
KAYIT_SINIRI = 100

KOD = r"[2-9A-HJKMNP-Z]{6}"
KIMLIK = r"[0-9a-f]{32}"
AD = r"\w[\w.-]{0,62}"
HESAP = r"[\w][\w. -]*"
TUNEL = r"(?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com"
# Biçim src/Core/AtolyeKimligi.cs içindeki AtolyeDuyurusu ile ortaktır. MSI ile kurulan sshd araya kendi adını yazar.
DUYURU = re.compile(rf"SSH-2\.0-\S+(?: Win32-OpenSSH-GitHub)? KartOnar/1 (-|[1-9][0-9]{{0,2}}) ({KIMLIK}) ([0-9]{{1,12}})"
                    r" ([A-Za-z0-9_-]+) ([A-Za-z0-9_-]+)")


@dataclass(frozen=True)
class Bilgisayar:
    """Alanlar ağdan gelir; yalnız doğrulanmış değerlerle oluşturulur."""
    numara: int | None
    ad: str
    hesap: str
    kimlik: str | None = None
    bitis: int | None = None
    ip: str | None = None
    tunel: str | None = None


# Uzak kabuk cmd.exe veya PowerShell olabilir. Boşluksuz tam yol ikisinde de tırnaksız çalışır.
POWERSHELL = r"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
# Duyuru taklit edilebilir; sahte sunucu parola isteyemez, SSH ajanını kullanamaz ve başka anahtarları göremez.
ANAHTAR = Path.home() / ".ssh/deneyap_ed25519"
GUVENLI = ("-o", "IdentitiesOnly=yes", "-o", "PreferredAuthentications=publickey", "-o", "ForwardAgent=no")


def anahtari_ac():
    """Atölye anahtarı kilitliyse parolasını bir kez sorar. Anahtar 4 saat bütün terminallerde açık kalır."""
    acik_anahtar = Path(f"{ANAHTAR}.pub")
    dizin = os.environ.get("XDG_RUNTIME_DIR")
    if not (acik_anahtar.exists() and dizin and sys.stdin.isatty()):
        return

    def ekle(*arg, **k):
        return subprocess.run(["ssh-add", *map(str, arg)], check=False, **k).returncode
    sessiz = {"stdout": subprocess.DEVNULL, "stderr": subprocess.DEVNULL}
    if ekle("-T", acik_anahtar, **sessiz) == 0:
        return
    soket = Path(dizin, "kartonar-ssh.sock")
    os.environ["SSH_AUTH_SOCK"] = str(soket)
    if ekle("-l", **sessiz) == 2:  # Aracı çalışmıyor.
        soket.unlink(missing_ok=True)
        subprocess.run(["ssh-agent", "-a", str(soket), "-t", "4h"], check=False, **sessiz)
    if ekle("-T", acik_anahtar, **sessiz):
        print("Atölye bilgisayarlarına girmek için anahtar parolanızı yazıp Enter'a basın.\n"
              "Yazarken ekranda görünmez. 4 saat yeniden sorulmaz.", file=sys.stderr)
        ekle("-q", ANAHTAR)


def calistir(main):
    """Komut satırı girişi. Bilgisayara bağlanmayacak çağrıda parola sorulmaz."""
    try:
        if not {"-h", "--help", "--dosya", "--yalniz-yazdir"}.intersection(sys.argv):
            anahtari_ac()
    except KeyboardInterrupt:
        sys.exit(130)
    except OSError:
        pass  # ssh-add yoksa parolayı ssh sorar.
    sys.exit(main())


def ssh_komutu(b):
    komut = ["ssh", "-i", str(ANAHTAR), *GUVENLI]
    if b.kimlik:
        # Sunucu anahtarı IP'ye değil kuruluma bağlanır; adres değişince denetim sürer.
        komut += ["-o", f"HostKeyAlias=kartonar-{b.kimlik}"]
    if not b.ip:
        komut += ["-o", f"ProxyCommand=cloudflared access ssh --hostname {b.tunel}"]
    return [*komut, f"{b.hesap}@{b.ip or b.tunel}"]


# --- Yerel ağ ---

def _coz64(metin):
    return base64.b64decode(metin + "=" * (-len(metin) % 4), altchars=b"-_", validate=True).decode("utf-8")


def duyuru_coz(satir, ip):
    """SSH sürüm satırındaki duyuruyu doğrular. Duyuru yoksa veya bozuksa None döner."""
    eslesme = DUYURU.fullmatch(satir)
    if not eslesme:
        return None
    numara, kimlik, bitis, ad, hesap = eslesme.groups()
    try:
        ad, hesap = _coz64(ad), _coz64(hesap)
    except (binascii.Error, UnicodeDecodeError):
        return None
    if not re.fullmatch(AD, ad) or not re.fullmatch(HESAP, hesap):
        return None
    return Bilgisayar(None if numara == "-" else int(numara), ad, hesap, kimlik, int(bitis), ip=ip)


def surum_satiri(ip):
    """Kimlik doğrulamadan yalnız sunucunun ilk satırını okur."""
    try:
        with socket.create_connection((ip, 22), timeout=SSH_SURESI) as baglanti:
            son = time.monotonic() + SSH_SURESI
            veri = b""
            while b"\n" not in veri and len(veri) < 256:
                baglanti.settimeout(max(0.01, son - time.monotonic()))
                parca = baglanti.recv(256)
                if not parca:
                    break
                veri += parca
    except OSError:
        return None
    satir, ayrac, _ = veri.partition(b"\n")
    try:
        return satir.rstrip(b"\r").decode("ascii") if ayrac else None
    except UnicodeDecodeError:
        return None


def ozel_ag(ag):
    return any(ag.subnet_of(ozel) for ozel in OZEL)


def ag_secenegi(metin):
    ag = ipaddress.IPv4Network(metin, strict=False)
    if not ozel_ag(ag) or ag.prefixlen < EN_GENIS:
        raise ValueError(metin)
    return ag


def linux_aglari(tablo, fiziksel):
    """/proc/net/route içinden fiziksel kartlara doğrudan bağlı ağları verir."""
    for satir in tablo.splitlines()[1:]:
        alan = satir.split()
        if len(alan) < 8 or not fiziksel(alan[0]) or int(alan[2], 16) or not int(alan[1], 16):
            continue
        hedef, maske = (ipaddress.IPv4Address(int(alan[i], 16).to_bytes(4, "little")) for i in (1, 7))
        yield ipaddress.ip_network(f"{hedef}/{maske}")


def kendi_adresleri():
    adresler = set()
    try:
        # UDP connect paket göndermez, yalnız çıkış adresini seçer.
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
            udp.connect(("192.0.2.1", 9))
            adresler.add(udp.getsockname()[0])
    except OSError:
        pass
    try:
        adresler.update(socket.gethostbyname_ex(socket.gethostname())[2])
    except OSError:
        pass
    return adresler


def aglar(uyar):
    try:
        bulunan = set(linux_aglari(Path("/proc/net/route").read_text(encoding="ascii"),
                                   lambda ad: Path("/sys/class/net", ad, "device").exists()))
    except (OSError, ValueError):
        bulunan = set()
    ozeller = {ag for ag in bulunan if ozel_ag(ag)}
    sonuc = {ag for ag in ozeller if ag.prefixlen >= EN_GENIS}
    if not sonuc or sonuc != ozeller:
        # Maske bilinmiyor veya ağ çok geniş; yalnız yakın adresler taranır.
        yakin = {ipaddress.ip_network(ip + "/24", strict=False) for ip in kendi_adresleri()}
        sonuc |= {ag for ag in yakin if ozel_ag(ag) and not any(ag.subnet_of(s) for s in sonuc)}
        uyar("Yerel ağın yalnız bir bölümü taranıyor: " + (", ".join(sorted(map(str, sonuc))) or "ağ bulunamadı")
             + ". Gerekirse --ag ile ağı verin.")
    return sonuc


def yerelde_bul(taranacak, uyar):
    adresler = sorted({ip for ag in taranacak for ip in (ag.hosts() if ag.prefixlen < 31 else ag)})
    with ThreadPoolExecutor(256) as havuz:
        satirlar = list(zip(map(str, adresler), havuz.map(surum_satiri, map(str, adresler))))
    bulunan = [duyuru_coz(satir, ip) for ip, satir in satirlar if satir]
    bilinen = {b.ip for b in bulunan if b}
    eski = [ip for ip, satir in satirlar
            if satir and satir.startswith("SSH-2.0-OpenSSH_for_Windows") and ip not in bilinen]
    if eski:
        uyar("Numara bilgisi vermeyen Windows SSH sunucuları: " + ", ".join(eski))
    return [b for b in bulunan if b]


# --- Log kutusu ---

def tunel_coz(paket):
    """Tünel kaydını doğrular. Numarasız eski kayıtlar geçerlidir."""
    if (not isinstance(paket, dict) or paket.get("surum") != "tunel-kod"
            or not isinstance(paket.get("log"), str)):
        raise ValueError("Kod bir tünel kaydına ait değil.")
    satirlar = paket["log"].splitlines()
    adresler = [s for s in satirlar if s.startswith("TUNEL ")]
    hesaplar = [s for s in satirlar if s.startswith("KULLANICI ")]
    if len(adresler) != 1 or len(hesaplar) != 1:
        raise ValueError("Tek bir tünel ve kullanıcı gerekli.")
    adres = re.fullmatch(rf"TUNEL https://({TUNEL})", adresler[0])
    hesap = hesaplar[0].removeprefix("KULLANICI ").split("\\")[-1]
    if not adres or not re.fullmatch(HESAP, hesap):
        raise ValueError("Geçersiz tünel adresi veya kullanıcı.")
    numara, kimlik, bitis, ad = (paket.get(a) for a in ("numara", "kimlik", "bitis", "bilgisayar"))
    return Bilgisayar(
        numara if type(numara) is int and 1 <= numara <= 999 else None,
        ad if isinstance(ad, str) and re.fullmatch(AD, ad) else "?",
        hesap,
        kimlik if isinstance(kimlik, str) and re.fullmatch(KIMLIK, kimlik) else None,
        bitis if type(bitis) is int and 0 < bitis < 10**12 else None,
        tunel=adres[1])


def kod_kaydi(kod):
    if not re.fullmatch(KOD, kod):
        raise ValueError("Geçersiz destek kodu.")
    url = f"https://kartonar-log.nisa5403.workers.dev/log/{kod}?format=json"
    istek = urllib.request.Request(url, headers=ISTEMCI)
    with urllib.request.urlopen(istek, timeout=15) as yanit:
        return tunel_coz(json.loads(yanit.read(YANIT_SINIRI)))


def komut(kod):
    return ssh_komutu(kod_kaydi(kod))


class YonlendirmeYok(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def tunel_acik(host):
    """Kapanmış geçici tünelin adı çözülmez veya Cloudflare 530 döndürür. Belirsizlikte açık sayılır."""
    try:
        istek = urllib.request.Request(f"https://{host}/", headers=ISTEMCI, method="HEAD")
        with urllib.request.build_opener(YonlendirmeYok()).open(istek, timeout=5):
            return True
    except urllib.error.HTTPError as hata:
        with hata:
            return hata.code != 530
    except urllib.error.URLError as hata:
        return not isinstance(hata.reason, socket.gaierror)
    except (OSError, http.client.HTTPException):
        return True


def kutu_okuyucu(anahtar):
    """Eğitmen anahtarıyla log kutusundan JSON okuyan işlevi verir."""
    if not re.fullmatch(r"[\x21-\x7e]+", anahtar):
        raise ValueError("Eğitmen anahtarı boş veya geçersiz karakter içeriyor.")
    # Anahtar başka bir adrese yönlendirilmez.
    istemci = urllib.request.build_opener(YonlendirmeYok())

    def oku(yol):
        istek = urllib.request.Request(SUNUCU + yol, headers={**ISTEMCI, "Authorization": "Bearer " + anahtar})
        with istemci.open(istek, timeout=8) as yanit:
            return json.loads(yanit.read(YANIT_SINIRI))
    return oku


def kutu_listesi(oku):
    liste = oku("/liste?tumu=1")
    if not (isinstance(liste, list) and all(isinstance(k, dict) for k in liste)):
        raise ValueError("Liste yanıtı geçersiz.")
    # Liste yeniden eskiye sıralıdır.
    return [k for k in liste if isinstance(k.get("kod"), str) and re.fullmatch(KOD, k["kod"])]


def tunelleri_bul(anahtar, uyar):
    oku = kutu_okuyucu(anahtar)

    def kayit(kod):
        try:
            b = tunel_coz(oku(f"/log/{kod}?format=json"))
            return b if tunel_acik(b.tunel) else None
        except (OSError, ValueError, RecursionError, http.client.HTTPException):
            return None  # Tek bozuk veya silinmiş kayıt listeyi durdurmaz.

    kodlar = [k["kod"] for k in kutu_listesi(oku) if k.get("surum") == "tunel-kod"]
    if len(kodlar) > KAYIT_SINIRI:
        uyar(f"{len(kodlar)} tünel kaydının yalnız son {KAYIT_SINIRI} tanesi okundu. Aradığınız bilgisayar yoksa"
             " destek kodunu kullanın.")
    sonuc = {}
    with ThreadPoolExecutor(8) as havuz:
        for b in havuz.map(kayit, kodlar[:KAYIT_SINIRI]):
            if b:
                # Yalnız tümüyle aynı kayıt atılır; taklit kayıt gerçeğini gizleyemez.
                sonuc.setdefault(replace(b, bitis=None), b)
    return list(sonuc.values())


# --- Komutlar ---

def kunye(b):
    return b.kimlik, b.numara, b.ad, b.hesap


def birlestir(yerel, tuneller):
    """Künyesi aynı yerel ve tünel kaydını tek satırda toplar. Bağlantı yerel ağı yeğler."""
    sonuc = list(yerel)
    for t in tuneller:
        ayni = [i for i, b in enumerate(yerel) if t.kimlik and kunye(b) == kunye(t)]
        if len(ayni) == 1:
            sonuc[ayni[0]] = replace(sonuc[ayni[0]], tunel=t.tunel)
        else:
            sonuc.append(t)
    return sorted(sonuc, key=lambda b: (b.numara is None, b.numara or 0, b.ad, b.ip or ""))


def kalan(bitis, simdi):
    # Süre yenilenince duyuru değişmez; gerçek süre gösterilenden uzun olabilir.
    if bitis is None or bitis <= simdi:
        return "bilinmiyor"
    dakika = min(bitis - simdi, DESTEK_SURESI) // 60
    return f"en az {int(dakika // 60)}:{int(dakika % 60):02}"


def tablo(liste, simdi, sirali=False):
    satirlar = [("No", "Bilgisayar", "Kimlik", "Adres", "Kalan")]
    satirlar += [(str(b.numara or "-"), b.ad, (b.kimlik or "-")[:8],
                  " + ".join(a for a in (b.ip, b.tunel) if a), kalan(b.bitis, simdi)) for b in liste]
    enler = [max(map(len, sutun)) for sutun in zip(*satirlar)]
    for i, satir in enumerate(satirlar):
        bas = (f"{i}) " if i else "").rjust(4) if sirali else ""
        yield bas + "  ".join(h.ljust(en) for h, en in zip(satir, enler)).rstrip()


def bul(args, uyar, anahtar=None):
    anahtar = anahtar or os.environ.get("EGITMEN_ANAHTARI")
    if args.tunel and not anahtar:
        anahtar = getpass.getpass("Eğitmen anahtarı: ")
    with ThreadPoolExecutor(1) as havuz:
        tuneller = havuz.submit(tunelleri_bul, anahtar, uyar) if anahtar else None
        yerel = yerelde_bul(args.ag or aglar(uyar), uyar)
        try:
            uzak = tuneller.result() if tuneller else []
        except (OSError, ValueError, http.client.HTTPException) as hata:
            uyar(f"Tünel kayıtları okunamadı, yalnız yerel ağ gösteriliyor. {hata}")
            uzak = []
    liste = birlestir(yerel, uzak)
    kimlik_uyar(liste, uyar)
    numara_uyar(liste, uyar)
    return liste


# Numara uygulamadan değiştirilemez. Dosyayı src/Core/AtolyeKimligi.cs yazar.
NUMARA_DUZELT = ("Yanlış olanda yönetici olarak C:\\ProgramData\\KartOnar\\atolye.txt içindeki NUMARA satırını silin,"
                 " uygulamayı yeniden açıp doğru numarayı girin.")


def numara_uyar(liste, uyar):
    """Farklı kurulumlardaki aynı numarayı bildirir. Tek kurulumun iki yoldan görünmesi sorun değildir."""
    kurulumlar = {}
    for b in liste:
        if b.numara and b.kimlik:
            kurulumlar.setdefault(b.numara, {}).setdefault(b.kimlik, b.ad)
    yinelenen = {numara: adlar for numara, adlar in kurulumlar.items() if len(adlar) > 1}
    for numara, adlar in sorted(yinelenen.items()):
        uyar(f"{numara} numarası birden çok bilgisayarda var: "
             + ", ".join(f"{ad} ({kimlik[:8]})" for kimlik, ad in adlar.items()) + ".")
    if yinelenen:
        uyar(NUMARA_DUZELT)


def kimlik_uyar(liste, uyar):
    kimlikler = Counter(b.kimlik for b in liste if b.kimlik)
    yinelenen = sorted(k[:8] for k, adet in kimlikler.items() if adet > 1)
    if yinelenen:
        uyar("Aynı kimlik birden çok kayıtta var, biri taklit olabilir: " + ", ".join(yinelenen)
             + ". Emin değilseniz destek kodunu kullanın.")


def sor(metin):
    print(metin, end="", file=sys.stderr, flush=True)
    return sys.stdin.readline().strip()


def sec(liste, numara):
    adaylar = [b for b in liste if b.numara == numara]
    if not adaylar:
        raise ValueError(f"{numara} numaralı, uzak desteği açık bilgisayar bulunamadı.")
    if len(adaylar) == 1:
        b, = adaylar
        # Log kutusuna herkes kayıt ekleyebilir; yalnız tünelden bulunan bilgisayar onaysız açılmaz.
        if not b.ip:
            print(*tablo(adaylar, time.time()), sep="\n", file=sys.stderr)
            if sor("Bilgisayar yalnız tünel kaydında bulundu. Bağlanılsın mı? (e/H): ").lower() != "e":
                raise ValueError("Bağlantı onaylanmadı.")
        return b
    print(*tablo(adaylar, time.time(), sirali=True), sep="\n", file=sys.stderr)
    yanit = sor(f"Hangisi? (1-{len(adaylar)}): ")
    if not re.fullmatch("[0-9]{1,4}", yanit) or not 1 <= int(yanit) <= len(adaylar):
        raise ValueError("Seçim yapılmadı.")
    return adaylar[int(yanit) - 1]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("hedef", nargs="?", type=str.upper, metavar="numara|kod")
    parser.add_argument("--yalniz-yazdir", action="store_true", help="bağlanmadan SSH komutunu yazdırır")
    parser.add_argument("--ag", action="append", type=ag_secenegi, metavar="192.168.1.0/24",
                        help=f"taranacak özel ağ, en çok /{EN_GENIS}; yinelenebilir")
    parser.add_argument("--tunel", action="store_true", help="log kutusu için eğitmen anahtarını sorar")
    args = parser.parse_args()

    def uyar(metin):
        print(metin, file=sys.stderr)

    try:
        if args.hedef is None:
            liste = bul(args, uyar)
            if not liste:
                uyar("Uzak desteği açık bilgisayar bulunamadı.")
                return 1
            print(*tablo(liste, time.time()), sep="\n")
            return 0
        if re.fullmatch("[0-9]{1,3}", args.hedef):
            if not int(args.hedef):
                raise ValueError("Numara 1 ile 999 arasında olmalı.")
            ssh = ssh_komutu(sec(bul(args, uyar), int(args.hedef)))
        else:
            ssh = komut(args.hedef)
        if args.yalniz_yazdir:
            print(shlex.join(ssh))
            return 0
        return subprocess.run(ssh, check=False).returncode
    except (OSError, ValueError, RecursionError, http.client.HTTPException) as hata:
        uyar(f"Bağlantı kurulamadı. {hata}")
        return 1
    except KeyboardInterrupt:
        return 130


if __name__ == "__main__":
    calistir(main)
