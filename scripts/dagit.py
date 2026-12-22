"""Eğitmen bilgisayarında onarım paketlerini bir kez indirip sınıf ağına dağıtır.

Dosyalar SHA256 ile doğrulanır, diskteki önbellekte tutulur ve hazır oldukça /sha/<özet> yolundan sunulur.
Pilot betiği ve eski istemciler /msi ve /tunel yollarını kullanmayı sürdürür.
"""
import http.client
import importlib.util
import ipaddress
import json
import logging
import os
import re
import shutil
import socket
import threading
import time
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

PORT = 42842
AGLAR = tuple(map(ipaddress.ip_network, ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")))
BLOK = 1 << 18
BOYUT_SINIRI = 1 << 30
DIZIN_SINIRI = 64 << 20
DURGUNLUK = 60  # Toplam süre sınırı yoktur; bu kadar saniye veri gelmezse aktarım kesilir.
YENIDEN_DENEME = 60


def betik(ad):
    """Adında tire bulunan komşu betiği modül olarak yükler."""
    spec = importlib.util.spec_from_file_location(ad.replace("-", "_"), Path(__file__).with_name(ad + ".py"))
    modul = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(modul)
    return modul


ph = betik("payload-hazirla")


def onbellek_dizini():
    return betik("msi-hazirla").onbellek_yolu().parent / "dagit"


def ozel(ip):
    return any(ipaddress.ip_address(ip) in ag for ag in AGLAR)


def paketler():
    pilot = Path(__file__).with_name("pilot-ssh-ac.ps1").read_text(encoding="ascii")
    for ad in ("Msi", "Tunel"):
        url, = re.findall(rf"^\${ad}Url = '(https://github.com/[^']+)'$", pilot, re.MULTILINE)
        sha, = re.findall(rf"^\${ad}Sha = '([0-9a-f]{{64}})'$", pilot, re.MULTILINE)
        yield "/" + ad.lower(), url, sha


def indir(url, hedef, sinir):
    """URL'yi belleğe almadan hedef dosyaya yazar. Yarım aktarım OSError, sınır aşımı ValueError verir."""
    with urllib.request.urlopen(url, timeout=DURGUNLUK) as yanit, open(hedef, "wb") as cikti:
        beklenen = yanit.headers.get("Content-Length")
        alinan = 0
        while blok := yanit.read(BLOK):
            alinan += len(blok)
            if alinan > sinir:
                raise ValueError(f"Dosya beklenenden büyük. {url}")
            cikti.write(blok)
    if beklenen is not None and alinan != int(beklenen):
        raise OSError(f"Aktarım yarıda kaldı. {url}")


class Dagitim:
    """Sunulacak dosyaları hazırlar. `dosyalar` yalnız doğrulanmış dosyaların izin listesidir."""

    def __init__(self, dosyalar, onbellek, manifest, pilot, yaz=print):
        self.dosyalar, self.onbellek, self.manifest, self.yaz = dosyalar, onbellek, manifest, yaz
        self.pilot = [(yol, ph.Girdi("pilot " + yol, url, Path(sha), sha)) for yol, url, sha in pilot]
        self.dizinler, self.bozuk, self.duyuruldu = {}, set(), False

    def al(self, girdi):
        hedef = self.onbellek / girdi.sha256
        if hedef.is_file():
            if ph.ozet(hedef) == girdi.sha256:
                return hedef
            hedef.unlink()
        if shutil.disk_usage(self.onbellek).free < (girdi.boyut or 0):
            raise OSError("Önbellek diskinde yeterli boş alan yok.")
        self.yaz(f"İndiriliyor: {girdi.kimlik} <- {girdi.url}")
        ara = hedef.with_suffix(".part")
        try:
            indir(girdi.url, ara, girdi.boyut or BOYUT_SINIRI)
            if ph.ozet(ara) != girdi.sha256:
                raise ValueError(f"SHA256 uyuşmuyor. {girdi.url}")
            ara.replace(hedef)
        finally:
            ara.unlink(missing_ok=True)
        return hedef

    def sun(self, girdi, *yollar):
        """Dosya sonradan yeniden denenecekse False döner."""
        yollar = ("/sha/" + girdi.sha256, *yollar)
        if girdi.sha256 in self.bozuk or all(yol in self.dosyalar for yol in yollar):
            return True
        try:
            dosya = self.al(girdi)
        except ValueError as hata:
            # Kaynak değişmiş. Aynı büyük dosyayı yavaş hattan yeniden indirmek sonucu değiştirmez.
            self.bozuk.add(girdi.sha256)
            self.yaz(f"Sunulmayacak: {girdi.kimlik}. {hata}")
            return True
        except (OSError, http.client.HTTPException) as hata:
            self.yaz(f"Alınamadı, yeniden denenecek: {girdi.kimlik}. {hata}")
            return False
        for yol in yollar:
            self.dosyalar[yol] = dosya
        self.yaz(f"Hazır: {girdi.kimlik}")
        return True

    def dizin_al(self, girdi):
        """Kart dizini sunulmaz, yalnız araç listesini verir. Sabitlenen sürüm yayından kalktıysa
        HTTPS ile gelen güncel dizin kullanılır; istemci özetleri kendi dizininden denetler."""
        hedef = self.onbellek / girdi.goreli.name
        if not hedef.is_file() or ph.ozet(hedef) != girdi.sha256:
            ara = self.onbellek / (girdi.goreli.name + ".part")
            try:
                indir(girdi.url, ara, DIZIN_SINIRI)
                json.loads(ara.read_text(encoding="utf-8"))
                if ph.ozet(ara) != girdi.sha256:
                    self.yaz(f"Uyarı: {girdi.kimlik} manifestteki sürümden farklı, güncel dizin kullanılıyor.")
                ara.replace(hedef)
            except (OSError, http.client.HTTPException, ValueError) as hata:
                if not hedef.is_file():
                    raise
                self.yaz(f"Uyarı: {girdi.kimlik} indirilemedi, önbellekteki kopya kullanılıyor. {hata}")
            finally:
                ara.unlink(missing_ok=True)
        return json.loads(hedef.read_text(encoding="utf-8"))

    def araclar(self, dizin_girdileri):
        for g in dizin_girdileri:
            if g.kimlik not in self.dizinler:
                self.dizinler[g.kimlik] = self.dizin_al(g)
        plan = ph.platform_plani(self.manifest, list(self.dizinler.values()))
        ph.denetle(plan)
        return plan

    def tur(self):
        """Eksikleri küçükten büyüğe bir kez dener. Hepsi sonuçlandıysa True döner."""
        tamam = True
        for yol, girdi in self.pilot:
            tamam &= self.sun(girdi, yol)
        if not self.duyuruldu and all(yol in self.dosyalar for yol, _ in self.pilot):
            self.duyuruldu = True
            self.yaz(f"Dağıtım hazır. UDP ve TCP {PORT}. Diğer paketler hazır oldukça eklenir. Durdurmak için Ctrl+C.")
        ana, _ = ph.ana_plan(self.manifest)
        dizinler = [g for g in ana if g.goreli.parts[0] == "Arduino15"]
        plan = [g for g in ana if g not in dizinler]
        plan += [ph.builtin_girdisi(b) for b in self.manifest.get("builtinTools", [])]
        try:
            plan += self.araclar(dizinler)
        except ph.HazirlamaHatasi as hata:
            self.yaz(f"Kart araçları sunulmayacak. {hata}")
        except (OSError, http.client.HTTPException, ValueError) as hata:
            tamam = False
            self.yaz(f"Kart dizini alınamadı, yeniden denenecek. {hata}")
        for girdi in sorted(plan, key=lambda g: g.boyut or 0):
            tamam &= self.sun(girdi)
        return tamam

    def hazirla(self, bekle=time.sleep):
        for artik in self.onbellek.glob("*.part"):
            artik.unlink()
        while not self.tur():
            bekle(YENIDEN_DENEME)
        self.yaz(f"Bitti. {len(self.dosyalar)} yol sunuluyor"
                 + (f", {len(self.bozuk)} dosya doğrulanamadı." if self.bozuk else "."))


class Istek(BaseHTTPRequestHandler):
    timeout = 60

    def do_GET(self):
        # İstek metni yalnız sözlük anahtarıdır, dosya yoluna katılmaz.
        yol = self.server.dosyalar.get(self.path)
        if yol is None:
            self.send_error(404)
            return
        try:
            with open(yol, "rb") as dosya:
                self.gonder(dosya)
        except (FileNotFoundError, PermissionError):
            self.send_error(404)

    def gonder(self, dosya):
        try:
            self.send_response(200)
            self.send_header("Content-Type", "application/octet-stream")
            self.send_header("Content-Length", str(os.fstat(dosya.fileno()).st_size))
            self.end_headers()
            shutil.copyfileobj(dosya, self.wfile, BLOK)
        except (ConnectionError, TimeoutError) as hata:
            self.close_connection = True
            self.log_error("Aktarım kesildi: %s", hata)


class Sunucu(ThreadingHTTPServer):
    daemon_threads = True
    request_queue_size = 64

    def verify_request(self, request, client_address):
        return ozel(client_address[0])


def kesif(udp):
    while True:
        try:
            veri, adres = udp.recvfrom(65535)
            if veri == b"KartOnar/1?" and ozel(adres[0]):
                udp.sendto(b"KartOnar/1!", adres)
        except ConnectionResetError:
            continue  # Windows'ta kapanmış istemciden ICMP gelebilir.
        except OSError as hata:
            if udp.fileno() == -1:
                return
            logging.getLogger(__name__).warning("UDP keşif hatası: %s", hata)


def main():
    manifest = json.loads((ph.ROOT / "manifest.json").read_text(encoding="utf-8"))
    onbellek = onbellek_dizini()
    onbellek.mkdir(parents=True, exist_ok=True)
    print(f"Önbellek: {onbellek}", flush=True)
    with Sunucu(("", PORT), Istek) as sunucu, socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
        sunucu.dosyalar = {}
        udp.bind(("", PORT))
        dagitim = Dagitim(sunucu.dosyalar, onbellek, manifest, paketler(), lambda s: print(s, flush=True))
        threading.Thread(target=kesif, args=(udp,), daemon=True).start()
        threading.Thread(target=dagitim.hazirla, daemon=True).start()
        sunucu.serve_forever()


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
    except (OSError, ValueError) as hata:
        raise SystemExit(f"Dağıtım başlatılamadı. {hata}") from None
