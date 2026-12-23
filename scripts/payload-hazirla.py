"""Flaş paketini (KartOnar-Tam.zip) manifest.json'dan hazırlar.

Düzen exe'nin okuduğu yollarla birebir aynıdır (src/Core/Onarim.cs PaketDeposu.Al,
src/Core/Onarim.cs OnarimMotoru.CevrimdisiHazirla):

  payload/<URL dosya adı>                         SHA256'lı her paket (IDE, CLI, kart arşivleri, MSI, sürücü)
  payload/Arduino15/<dizin dosya adı>             kart paket dizinleri (indexSha256)
  payload/Arduino15/staging/packages/<arşiv adı>  pinli platformların Windows araç bağımlılıkları

sha256 değeri null olan paketler atlanır ve listelenir. Özeti tutmayan dosya silinir,
betik hata koduyla biter ve zip üretilmez. --dry-run hiçbir şey indirmeden planı yazar.
"""
import argparse
import hashlib
import json
import re
import shutil
import sys
import tempfile
import urllib.parse
import urllib.request
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
GITHUB_SINIRI = 2 * 1024 ** 3  # GitHub Release varlık sınırı
YUKLEME_SINIRI = int(1.95 * 1024 ** 3)  # release.yml bu boyutun altındaki zip'i yükler
# arduino-cli v1.6.1 internal/arduino/cores/tools.go: Go regexp, çapasız arama.
# windows,amd64 önce tam eşleşmeyi (64 bit), yoksa uyumlu 32 bit sürümü seçer.
X64 = re.compile(r"(amd64|x86_64)-.*(mingw32|cygwin)")
X86 = re.compile(r"i[3456]86-.*(mingw32|cygwin)")
SHA = re.compile(r"^[0-9a-fA-F]{64}$")


class HazirlamaHatasi(Exception):
    pass


def ozet(yol):
    h = hashlib.sha256()
    with open(yol, "rb") as f:
        for blok in iter(lambda: f.read(1 << 20), b""):
            h.update(blok)
    return h.hexdigest()


def ciplak_ad(ad, baglam):
    """Yalnız tek bir dosya adı: boş, '.', '..' veya ayraç içeren ad payload dışına yazabilir."""
    if not isinstance(ad, str) or not ad or ad in (".", "..") or "/" in ad or "\\" in ad or "\0" in ad:
        raise HazirlamaHatasi(f"Geçersiz dosya adı ({baglam}): {ad!r}")
    return ad


def dosya_adi(url):
    # Exe Path.GetFileName(Uri.AbsolutePath) kullanır; yüzde kodlaması çözülmez.
    return ciplak_ad(urllib.parse.urlparse(url).path.rsplit("/", 1)[-1], url)


def indir(url, hedef):
    """URL'yi hedef dosyaya yazar. Testler bu fonksiyonu değiştirir."""
    istek = urllib.request.Request(url, headers={"User-Agent": "KartOnar-payload"})
    with urllib.request.urlopen(istek, timeout=120) as kaynak, open(hedef, "xb") as cikti:
        shutil.copyfileobj(kaynak, cikti, 1 << 20)


class Girdi:
    def __init__(self, kimlik, url, goreli, sha256, boyut=None):
        self.kimlik, self.url, self.goreli, self.sha256, self.boyut = kimlik, url, goreli, sha256.lower(), boyut

    def __repr__(self):
        return f"{self.goreli} <- {self.url}"


def ana_plan(manifest):
    plan, atlanan = [], []
    for p in manifest["packages"]:
        if p.get("sha256") is None:
            atlanan.append((p["id"], p.get("dogrulanmadi") or "SHA256 pinlenmedi"))
        else:
            plan.append(Girdi(p["id"], p["url"], Path(dosya_adi(p["url"])), p["sha256"], p.get("size")))
        if p.get("index"):
            plan.append(Girdi(p["id"] + " dizini", p["index"], Path("Arduino15") / dosya_adi(p["index"]), p["indexSha256"]))
    denetle(plan)
    return plan, atlanan


def denetle(plan):
    goruldu = {}
    for g in plan:
        if not g.url.startswith("https://"):
            raise HazirlamaHatasi(f"HTTPS olmayan adres: {g.kimlik} {g.url}")
        if not SHA.match(g.sha256):
            raise HazirlamaHatasi(f"Geçersiz SHA256: {g.kimlik}")
        anahtar = g.goreli.as_posix().lower()
        if anahtar in goruldu and goruldu[anahtar].sha256 != g.sha256:
            raise HazirlamaHatasi(f"Aynı dosya adı iki farklı özetle: {g.goreli}")
        goruldu.setdefault(anahtar, g)


def windows_sistemi(sistemler):
    for desen in (X64, X86):
        for s in sistemler:
            if desen.search(s.get("host", "")):
                return s
    return None


def surum_anahtari(surum):
    """go.bug.st/relaxed-semver sırası: sayısal çekirdek, ön sürüm < sürüm, kimlikler semver kuralıyla."""
    cekirdek, _, on = surum.partition("+")[0].partition("-")
    parcalar = [int(x) if x.isdigit() else 0 for x in cekirdek.split(".")][:3]
    parcalar += [0] * (3 - len(parcalar))
    kimlikler = [(0, int(k), "") if k.isdigit() else (1, 0, k) for k in on.split(".")] if on else []
    return parcalar, (1,) if not on else (0,), kimlikler


def builtin_plani(manifest, dizinler):
    """arduino-cli Init, yüklü dizinlerdeki "builtin" paketinin her aracının en yeni sürümünü kurar
    (commands/instances.go). Arşivi downloads/packages altında özetiyle bulursa indirmez."""
    surumler = {}
    for d in dizinler:
        for u in d.get("packages", []):
            if u["name"] == "builtin":
                for t in u.get("tools", []):
                    surumler.setdefault(t["name"], []).append(t)
    pinler = {b["name"]: b for b in manifest.get("builtinTools", [])}
    if set(surumler) != set(pinler):
        raise HazirlamaHatasi(f"builtin araçları manifestle uyuşmuyor: dizin {sorted(surumler)}, manifest {sorted(pinler)}")
    plan = []
    for ad, adaylar in sorted(surumler.items()):
        en_yeni = max(adaylar, key=lambda t: surum_anahtari(t["version"]))
        sistem = windows_sistemi(en_yeni.get("systems", []))
        pin = pinler[ad]
        if sistem is None or en_yeni["version"] != pin["version"] or sistem["archiveFileName"] != pin["archiveFileName"] \
                or sistem.get("checksum", "").lower() != "sha-256:" + pin["sha256"].lower() or sistem["url"] != pin["url"]:
            raise HazirlamaHatasi(f"builtin:{ad} pini dizindeki en yeni Windows sürümüyle uyuşmuyor "
                                  f"(dizin {en_yeni['version']}, manifest {pin['version']})")
        plan.append(builtin_girdisi(pin, int(sistem.get("size") or 0)))
    return plan


def builtin_girdisi(pin, boyut=None):
    ad = ciplak_ad(pin.get("archiveFileName"), "builtin:" + str(pin.get("name")))
    return Girdi(f"builtin:{pin['name']}@{pin['version']}", pin["url"],
                 Path("Arduino15", "staging", "packages", ad), pin["sha256"], boyut)


def platform_plani(manifest, dizinler):
    """Pinli platformların araç, keşif ve monitör bağımlılıkları (Windows)."""
    araclar = {}
    for d in dizinler:
        for uretici in d.get("packages", []):
            for t in uretici.get("tools", []):
                araclar.setdefault((uretici["name"], t["name"]), []).append(t)
    plan = []
    for p in manifest["packages"]:
        if not p.get("index"):
            continue
        uretici_adi, mimari = p["id"].split(":")
        platformlar = [pl for d in dizinler for u in d.get("packages", []) if u["name"] == uretici_adi
                       for pl in u.get("platforms", []) if pl["architecture"] == mimari and pl["version"] == p["version"]]
        if not platformlar:
            raise HazirlamaHatasi(f"Dizinde platform yok: {p['id']}@{p['version']}")
        platform = platformlar[0]
        bagimliliklar = (platform.get("toolsDependencies") or []) + (platform.get("discoveryDependencies") or []) + \
            (platform.get("monitorDependencies") or [])
        atlanan = p.get("atlananAraclar", [])
        for dep in (d for d in bagimliliklar if d["name"] not in atlanan):
            adaylar = araclar.get((dep["packager"], dep["name"]), [])
            if dep.get("version"):
                adaylar = [t for t in adaylar if t["version"] == dep["version"]]
            elif adaylar:  # Sürümsüz keşif/monitör bağımlılığı: dizindeki en yeni sürüm.
                adaylar = [max(adaylar, key=lambda t: surum_anahtari(t["version"]))]
            if not adaylar:
                raise HazirlamaHatasi(f"Araç dizinde yok: {dep['packager']}:{dep['name']}@{dep.get('version')}")
            sistem = windows_sistemi(adaylar[0].get("systems", []))
            if sistem is None:
                raise HazirlamaHatasi(f"Windows sürümü yok: {dep['name']}@{adaylar[0]['version']}")
            checksum = sistem.get("checksum", "")
            if not checksum.upper().startswith("SHA-256:"):
                raise HazirlamaHatasi(f"SHA-256 özeti yok: {sistem.get('archiveFileName')}")
            ad = ciplak_ad(sistem.get("archiveFileName"), dep["name"])
            plan.append(Girdi(f"{dep['packager']}:{dep['name']}@{adaylar[0]['version']}", sistem["url"],
                              Path("Arduino15", "staging", "packages", ad), checksum[8:], int(sistem.get("size") or 0)))
    return plan


def arac_plani(manifest, dizinler):
    plan = platform_plani(manifest, dizinler) + builtin_plani(manifest, dizinler)
    tekil = {}
    for g in plan:
        tekil.setdefault(g.goreli.as_posix().lower(), g)
    sonuc = list(tekil.values())
    denetle(sonuc)
    return sonuc


def yerel_kaynak(girdi, manifest):
    """Depoda zaten doğrulanmış kopya (ör. derleme için hazırlanan OpenSSH MSI)."""
    for p in manifest["packages"]:
        if p["id"] == "Win32-OpenSSH" and p.get("sha256", "").lower() == girdi.sha256:
            yol = ROOT / "src" / "Destek" / "OpenSSH.msi"
            if yol.is_file():
                return yol
    return None


def al(girdi, payload, gecici, manifest, yaz):
    hedef = payload / girdi.goreli
    if hedef.is_file():
        if ozet(hedef) == girdi.sha256:
            yaz(f"  hazır      {girdi.goreli}")
            return
        hedef.unlink()
    hedef.parent.mkdir(parents=True, exist_ok=True)
    ara = Path(tempfile.mkdtemp(dir=gecici)) / hedef.name
    yerel = yerel_kaynak(girdi, manifest)
    try:
        if yerel is not None:
            shutil.copyfile(yerel, ara)
            yaz(f"  kopyalandı {girdi.goreli} <- {yerel.relative_to(ROOT)}")
        else:
            yaz(f"  indiriliyor {girdi.goreli} <- {girdi.url}")
            indir(girdi.url, ara)
        gercek = ozet(ara)
        if gercek != girdi.sha256:
            raise HazirlamaHatasi(f"SHA256 tutmadı, dosya silindi: {girdi.goreli} (beklenen {girdi.sha256}, gelen {gercek})")
        shutil.move(str(ara), hedef)
    finally:
        shutil.rmtree(ara.parent, ignore_errors=True)


def boyut_yaz(n):
    return f"{n / 1024 ** 2:.1f} MiB"


def calistir(argv=None, yaz=print):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--manifest", type=Path, default=ROOT / "manifest.json")
    ap.add_argument("--exe", type=Path, default=ROOT / "src" / "bin" / "Release" / "net48" / "KartOnar.exe")
    ap.add_argument("--cikti", type=Path, default=ROOT / "dist", help="payload ve zip burada oluşur")
    ap.add_argument("--dry-run", action="store_true", help="indirmeden planı yazar")
    args = ap.parse_args(argv)

    manifest = json.loads(args.manifest.read_text(encoding="utf-8"))
    plan, atlanan = ana_plan(manifest)
    payload = args.cikti / "payload"
    zip_yolu = args.cikti / "KartOnar-Tam.zip"

    yaz("Plan (payload\\ düzeni):")
    for g in plan:
        yaz(f"  payload/{g.goreli.as_posix():52} {g.kimlik}")
    yaz("Atlanan (sha256: null):" if atlanan else "Atlanan paket yok.")
    for kimlik, neden in atlanan:
        yaz(f"  {kimlik}: {neden}")

    if args.dry_run:
        dizinler = []
        for g in plan:
            yol = payload / g.goreli
            if g.goreli.parts[0] == "Arduino15" and yol.is_file() and ozet(yol) == g.sha256:
                dizinler.append(json.loads(yol.read_text(encoding="utf-8")))
        if len(dizinler) == sum(1 for g in plan if g.goreli.parts[0] == "Arduino15"):
            araclar = arac_plani(manifest, dizinler)
            toplam = sum(g.boyut or 0 for g in araclar)
            yaz(f"Araçlar ({len(araclar)}, dizine göre {boyut_yaz(toplam)}):")
            for g in araclar:
                yaz(f"  payload/{g.goreli.as_posix():52} {g.kimlik}")
            if toplam > YUKLEME_SINIRI:
                yaz("Uyarı: araçlar tek başına 1.95 GiB yükleme sınırını aşıyor; zip yalnız yerelde kullanılabilir.")
        else:
            yaz("Kart araçları: paket dizinleri indirilince belirlenir (staging\\packages).")
            yaz(f"builtin araçları (manifest pini, {len(manifest.get('builtinTools', []))}):")
            for b in manifest.get("builtinTools", []):
                g = builtin_girdisi(b)
                yaz(f"  payload/{g.goreli.as_posix():52} {g.kimlik}")
        yaz(f"Zip: {zip_yolu} (KartOnar.exe + payload\\). --dry-run: hiçbir dosya yazılmadı.")
        return 0

    if not args.exe.is_file():
        raise HazirlamaHatasi(f"Exe bulunamadı: {args.exe}. Önce dotnet build -c Release çalıştırın.")
    payload.mkdir(parents=True, exist_ok=True)
    # Geçici dosyalar payload dışında tutulur; staging\packages'ta fazladan dosya kurulumu bozar.
    gecici = args.cikti / ".indirme"
    gecici.mkdir(exist_ok=True)
    hatalar = []

    def hepsini_al(girdiler):
        for g in girdiler:
            try:
                al(g, payload, gecici, manifest, yaz)
            except (HazirlamaHatasi, OSError) as hata:
                hatalar.append(f"{g.kimlik}: {hata}")
                yaz(f"  HATA {hata}")

    hepsini_al(plan)
    araclar = None
    dizin_girdileri = [g for g in plan if g.goreli.parts[0] == "Arduino15"]
    if any(not (payload / g.goreli).is_file() for g in dizin_girdileri):
        hatalar.append("Paket dizinleri eksik; araçlar belirlenemedi.")
    else:
        try:
            araclar = arac_plani(manifest, [json.loads((payload / g.goreli).read_text(encoding="utf-8")) for g in dizin_girdileri])
        except HazirlamaHatasi as hata:
            hatalar.append(str(hata))
            araclar = None
    if araclar is not None:
        yaz(f"Araçlar ({len(araclar)}):")
        hepsini_al(araclar)
        staging = payload / "Arduino15" / "staging" / "packages"
        staging.mkdir(parents=True, exist_ok=True)  # Exe bu dizini araç olmasa da ister.
        beklenen = {g.goreli.name for g in araclar}
        for dosya in staging.iterdir() if staging.is_dir() else []:
            if dosya.name not in beklenen:
                yaz(f"  planda olmayan dosya silindi: {dosya.relative_to(args.cikti)}")
                shutil.rmtree(dosya) if dosya.is_dir() else dosya.unlink()
    shutil.rmtree(gecici, ignore_errors=True)

    if hatalar:
        yaz("Başarısız, zip üretilmedi:")
        for h in hatalar:
            yaz(f"  {h}")
        return 1

    gecici_zip = zip_yolu.with_suffix(".zip.part")
    # Bağlantılar zip'e hedefinin içeriğini taşır; payload dışından dosya sızabilir.
    for yol in [args.exe, payload, *payload.rglob("*")]:
        if yol.is_symlink():
            raise HazirlamaHatasi(f"Sembolik bağlantı reddedildi: {yol}")
    with zipfile.ZipFile(gecici_zip, "w", zipfile.ZIP_DEFLATED, allowZip64=True) as z:
        z.write(args.exe, "KartOnar.exe")
        for yol in sorted(payload.rglob("*")):
            ad = Path("payload", yol.relative_to(payload)).as_posix()
            if yol.is_file():
                z.write(yol, ad)
            elif not any(yol.iterdir()):
                z.writestr(ad + "/", "")
    gecici_zip.replace(zip_yolu)
    boyut = zip_yolu.stat().st_size
    yaz(f"Hazır: {zip_yolu} ({boyut_yaz(boyut)}, Zip64 etkin)")
    if boyut >= YUKLEME_SINIRI:
        # Zip flaş bellek için yerelde geçerlidir; yalnız GitHub Release'e yüklenemez.
        yaz(f"Uyarı: zip {boyut_yaz(YUKLEME_SINIRI)} yükleme sınırını aşıyor; Release'e yüklenemez, flaşa elle kopyalayın.")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(calistir())
    except (HazirlamaHatasi, OSError, KeyError, ValueError) as hata:
        sys.exit(f"Payload hazırlama hatası: {hata}")
