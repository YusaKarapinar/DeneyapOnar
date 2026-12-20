"""Pilotun doğrulanmış iki paketini sınıf ağına dağıt."""
import hashlib
import ipaddress
import logging
import re
import socket
import threading
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

PORT = 42842
AGLAR = tuple(map(ipaddress.ip_network, ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")))


def ozel(ip):
    return any(ipaddress.ip_address(ip) in ag for ag in AGLAR)


def paketler():
    pilot = Path(__file__).with_name("pilot-ssh-ac.ps1").read_text(encoding="ascii")
    for ad in ("Msi", "Tunel"):
        url, = re.findall(rf"^\${ad}Url = '(https://github.com/[^']+)'$", pilot, re.MULTILINE)
        sha, = re.findall(rf"^\${ad}Sha = '([0-9a-f]{{64}})'$", pilot, re.MULTILINE)
        yield "/" + ad.lower(), url, sha


def indir(url, sha):
    with urllib.request.urlopen(url, timeout=600) as yanit:
        veri = yanit.read(80 * 1024 * 1024 + 1)
    if len(veri) > 80 * 1024 * 1024 or hashlib.sha256(veri).hexdigest() != sha:
        raise ValueError(f"Boyut veya SHA256 uyuşmuyor. {url}")
    return veri


class Istek(BaseHTTPRequestHandler):
    timeout = 60

    def do_GET(self):
        veri = self.server.dosyalar.get(self.path)
        if veri is None:
            self.send_error(404)
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/octet-stream")
        self.send_header("Content-Length", str(len(veri)))
        self.end_headers()
        self.wfile.write(veri)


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
    dosyalar = {}
    for yol, url, sha in paketler():
        print(f"İndiriliyor ve doğrulanıyor… {url}", flush=True)
        dosyalar[yol] = indir(url, sha)
    with Sunucu(("", PORT), Istek) as http, socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
        http.dosyalar = dosyalar
        udp.bind(("", PORT))
        threading.Thread(target=kesif, args=(udp,), daemon=True).start()
        print(f"Dağıtım hazır. UDP ve TCP {PORT}. Durdurmak için Ctrl+C.", flush=True)
        http.serve_forever()


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
    except (OSError, ValueError) as hata:
        raise SystemExit(f"Dağıtım başlatılamadı. {hata}") from None
