import contextlib
import hashlib
import http.client
import io
import json
import tempfile
import threading
import unittest
from http.server import ThreadingHTTPServer
from pathlib import Path
from unittest.mock import Mock, patch

import dagit


def sha(veri):
    return hashlib.sha256(veri).hexdigest()


class DagitimTest(unittest.TestCase):
    def setUp(self):
        gecici = tempfile.TemporaryDirectory()
        self.addCleanup(gecici.cleanup)
        self.kok = Path(gecici.name)
        self.icerik = {"/msi": b"msi", "/tunel": b"exe", "/sha/" + sha(b"msi"): b"msi"}
        for veri in self.icerik.values():
            (self.kok / sha(veri)).write_bytes(veri)
        gunluk = contextlib.redirect_stderr(io.StringIO())
        gunluk.__enter__()
        self.addCleanup(gunluk.__exit__, None, None, None)
        self.http = ThreadingHTTPServer(("127.0.0.1", 0), dagit.Istek)
        self.http.dosyalar = {yol: self.kok / sha(veri) for yol, veri in self.icerik.items()}
        threading.Thread(target=self.http.serve_forever, args=(0.01,), daemon=True).start()
        self.addCleanup(self.http.server_close)
        self.addCleanup(self.http.shutdown)

    def test_adres_sinirlari(self):
        with dagit.Sunucu(("127.0.0.1", 0), dagit.Istek, bind_and_activate=False) as sunucu:
            for ip, beklenen in (
                ("127.0.0.1", False), ("169.254.169.254", False),
                ("172.15.255.255", False), ("172.16.0.0", True),
                ("172.31.255.255", True), ("172.32.0.0", False),
            ):
                with self.subTest(ip=ip):
                    self.assertEqual(dagit.ozel(ip), beklenen)
                    self.assertEqual(sunucu.verify_request(None, (ip, 57000)), beklenen)

    def test_pilot(self):
        self.assertEqual([yol for yol, _, _ in dagit.paketler()], ["/msi", "/tunel"])

    def test_yalniz_izin_listesi(self):
        ozet = sha(b"msi")
        gizli = self.kok / "gizli"
        gizli.write_bytes(b"gizli")
        for yol in ("/", "/../msi", "/%2e%2e/tunel", "/msi?x", "/msi", "/tunel", "/sha/" + ozet, "/sha/" + ozet.upper(),
                    "/" + ozet, "/sha/" + sha(b"yok"), "/sha/../gizli", str(gizli), "/sha/" + str(gizli)):
            with self.subTest(yol=yol):
                bag = http.client.HTTPConnection(*self.http.server_address, timeout=2)
                self.addCleanup(bag.close)
                bag.request("GET", yol)
                yanit = bag.getresponse()
                if yol in self.icerik:
                    self.assertEqual(yanit.status, 200)
                    self.assertEqual(yanit.read(), self.icerik[yol])
                else:
                    self.assertEqual(yanit.status, 404)

    def test_silinen_dosya_404(self):
        (self.kok / sha(b"exe")).unlink()
        bag = http.client.HTTPConnection(*self.http.server_address, timeout=2)
        self.addCleanup(bag.close)
        bag.request("GET", "/tunel")
        self.assertEqual(bag.getresponse().status, 404)

    def test_indirme_siniri(self):
        url = f"http://127.0.0.1:{self.http.server_port}/msi"
        hedef = self.kok / "hedef"
        with patch.dict("os.environ", {"no_proxy": "127.0.0.1"}):
            dagit.indir(url, hedef, 3)
            self.assertEqual(hedef.read_bytes(), b"msi")
            with self.assertRaises(ValueError):
                dagit.indir(url, hedef, 2)

    def test_yarim_indirme(self):
        yanit = Mock(headers={"Content-Length": "9"})
        yanit.read.side_effect = [b"yarim", b""]
        with patch("urllib.request.urlopen") as ac:
            ac.return_value.__enter__.return_value = yanit
            with self.assertRaises(OSError):
                dagit.indir("https://ornek.test/x", self.kok / "hedef", 100)

    def test_kesif(self):
        udp = Mock()
        adres = ("192.168.1.2", 57000)
        udp.recvfrom.side_effect = [ConnectionResetError(), OSError("geçici"),
                                    (b"KartOnar/1?", ("8.8.8.8", 4567)),
                                    (b"KartOnar/1?x", adres), (b"KartOnar/1?", adres)]
        with self.assertLogs(level="WARNING"), self.assertRaises(StopIteration):
            dagit.kesif(udp)
        udp.sendto.assert_called_once_with(b"KartOnar/1!", adres)


class HazirlikTest(unittest.TestCase):
    def setUp(self):
        gecici = tempfile.TemporaryDirectory()
        self.addCleanup(gecici.cleanup)
        self.onbellek = Path(gecici.name)
        self.ag, self.istekler, self.satirlar = {}, [], []
        yama = patch.object(dagit, "indir", self.indir)
        yama.start()
        self.addCleanup(yama.stop)
        dizin = {"packages": [{"name": "kart", "platforms": [{
            "architecture": "esp", "version": "1", "toolsDependencies": [{"packager": "kart", "name": "gcc", "version": "9"}]}],
            "tools": [{"name": "gcc", "version": "9", "systems": [{
                "host": "x86_64-mingw32", "url": self.ekle("gcc.zip", b"gcc"), "archiveFileName": "gcc.zip",
                "checksum": "SHA-256:" + sha(b"gcc"), "size": "300"}]}]}]}
        veri = json.dumps(dizin).encode()
        self.manifest = {"packages": [
            {"id": "ide", "version": "2", "url": self.ekle("ide.msi", b"ide"), "sha256": sha(b"ide"), "size": 200},
            {"id": "kart:esp", "version": "1", "url": self.ekle("kart.zip", b"kart"), "sha256": sha(b"kart"), "size": 100,
             "index": self.ekle("dizin.json", veri), "indexSha256": sha(veri)}],
            "builtinTools": [{"name": "sd", "version": "1", "url": self.ekle("sd.zip", b"sd"),
                              "archiveFileName": "sd.zip", "sha256": sha(b"sd")}]}
        self.pilot = [("/msi", self.ekle("ssh.msi", b"msi"), sha(b"msi")), ("/tunel", self.ekle("cf.exe", b"exe"), sha(b"exe"))]

    def ekle(self, ad, veri):
        self.ag["https://ornek.test/" + ad] = veri
        return "https://ornek.test/" + ad

    def indir(self, url, hedef, sinir):
        self.istekler.append(url.rsplit("/", 1)[1])
        if self.ag[url] is None:
            raise OSError("ağ yok")
        Path(hedef).write_bytes(self.ag[url])

    def dagitim(self):
        return dagit.Dagitim({}, self.onbellek, self.manifest, self.pilot, self.satirlar.append)

    def test_kucukten_buyuge_hazirlar_ve_yeniden_indirmez(self):
        d = self.dagitim()
        (self.onbellek / "artik.part").write_bytes(b"x")
        d.hazirla(self.fail)
        self.assertEqual(self.istekler, ["ssh.msi", "cf.exe", "dizin.json", "sd.zip", "kart.zip", "ide.msi", "gcc.zip"])
        ozetler = {"/sha/" + sha(v) for v in (b"msi", b"exe", b"sd", b"kart", b"ide", b"gcc")}
        self.assertEqual(set(d.dosyalar), ozetler | {"/msi", "/tunel"})
        self.assertEqual(d.dosyalar["/sha/" + sha(b"gcc")].read_bytes(), b"gcc")
        self.assertEqual(list(self.onbellek.glob("*.part")), [])
        self.istekler.clear()
        (self.onbellek / sha(b"ide")).write_bytes(b"bozuk")
        self.dagitim().hazirla(self.fail)
        self.assertEqual(self.istekler, ["ide.msi"])

    def test_yanlis_ozet_sunulmaz_ve_yinelenmez(self):
        self.ag["https://ornek.test/ide.msi"] = b"degisti"
        d = self.dagitim()
        d.hazirla(self.fail)
        self.assertNotIn("/sha/" + sha(b"ide"), d.dosyalar)
        self.assertNotIn("/sha/" + sha(b"degisti"), d.dosyalar)
        self.assertIn("/sha/" + sha(b"gcc"), d.dosyalar)
        self.assertEqual(self.istekler.count("ide.msi"), 1)

    def test_ag_hatasi_digerlerini_engellemez_ve_yeniden_denenir(self):
        d = self.dagitim()
        dizin = self.ag["https://ornek.test/dizin.json"]
        self.ag["https://ornek.test/dizin.json"] = self.ag["https://ornek.test/sd.zip"] = None

        def bekle(_):
            self.assertIn("/sha/" + sha(b"ide"), d.dosyalar)
            self.assertNotIn("/sha/" + sha(b"gcc"), d.dosyalar)
            self.ag.update({"https://ornek.test/dizin.json": dizin, "https://ornek.test/sd.zip": b"sd"})
        d.hazirla(bekle)
        self.assertIn("/sha/" + sha(b"gcc"), d.dosyalar)
        self.assertIn("/sha/" + sha(b"sd"), d.dosyalar)
        self.assertEqual(self.istekler.count("ide.msi"), 1)

    def test_dizin_degisirse_guncel_dizin_kullanilir(self):
        self.manifest["packages"][1]["indexSha256"] = "0" * 64
        d = self.dagitim()
        d.hazirla(self.fail)
        self.assertIn("/sha/" + sha(b"gcc"), d.dosyalar)
        self.assertTrue(any("güncel dizin" in s for s in self.satirlar))
        self.ag["https://ornek.test/dizin.json"] = None
        d = self.dagitim()
        d.hazirla(self.fail)
        self.assertIn("/sha/" + sha(b"gcc"), d.dosyalar)

    def test_disk_doluysa_indirme_baslamaz(self):
        with patch("shutil.disk_usage", return_value=Mock(free=150)):
            d = self.dagitim()
            self.assertFalse(d.tur())
        self.assertNotIn("ide.msi", self.istekler)
        self.assertIn("/sha/" + sha(b"kart"), d.dosyalar)

    def test_gercek_manifest_plani_kurulur(self):
        manifest = json.loads((dagit.ph.ROOT / "manifest.json").read_text(encoding="utf-8"))
        ana, atlanan = dagit.ph.ana_plan(manifest)
        self.assertEqual(atlanan, [])
        self.assertTrue(all(g.boyut for g in ana if g.goreli.parts[0] != "Arduino15"))
        pilot = {ozet for _, _, ozet in dagit.paketler()}
        self.assertLessEqual(pilot, {g.sha256 for g in ana})
