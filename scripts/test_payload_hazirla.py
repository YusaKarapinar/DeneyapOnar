"""payload-hazirla.py için ağsız testler: python3 -m unittest discover -s scripts"""
import hashlib
import importlib.util
import json
import tempfile
import unittest
import zipfile
from pathlib import Path

YOL = Path(__file__).resolve().with_name("payload-hazirla.py")
spec = importlib.util.spec_from_file_location("payload_hazirla", YOL)
ph = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ph)


def sha(veri):
    return hashlib.sha256(veri).hexdigest()


class SahteAg:
    def __init__(self):
        self.dosyalar, self.istekler = {}, []

    def ekle(self, url, veri):
        self.dosyalar[url] = veri
        return sha(veri)

    def __call__(self, url, hedef):
        self.istekler.append(url)
        if url not in self.dosyalar:
            raise OSError("404 " + url)
        Path(hedef).write_bytes(self.dosyalar[url])


class PayloadTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.kok = Path(self.tmp.name)
        self.ag = SahteAg()
        self.eski = ph.indir
        ph.indir = self.ag
        ag = self.ag
        arac_x64 = ag.ekle("https://ornek.test/gcc-win64.zip", b"gcc64")
        arac_x86 = ag.ekle("https://ornek.test/uploader-win32.zip", b"upl32")
        ag.ekle("https://ornek.test/gcc-linux.tgz", b"linux")
        dizin = {"packages": [{
            "name": "kart", "platforms": [{
                "architecture": "esp", "version": "1.0.0", "archiveFileName": "kart-1.0.0.zip",
                "checksum": "SHA-256:" + sha(b"platform"),
                "toolsDependencies": [{"packager": "kart", "name": "gcc", "version": "9"},
                                      {"packager": "kart", "name": "uploader", "version": "2"}],
                "discoveryDependencies": [{"packager": "kart", "name": "kesif"}]}],
            "tools": [
                {"name": "gcc", "version": "9", "systems": [
                    {"host": "x86_64-linux-gnu", "url": "https://ornek.test/gcc-linux.tgz",
                     "archiveFileName": "gcc-linux.tgz", "checksum": "SHA-256:" + sha(b"linux"), "size": "5"},
                    {"host": "i686-mingw32", "url": "https://ornek.test/gcc-win32.zip",
                     "archiveFileName": "gcc-win32.zip", "checksum": "SHA-256:" + "0" * 64, "size": "5"},
                    {"host": "x86_64-mingw32", "url": "https://ornek.test/gcc-win64.zip",
                     "archiveFileName": "gcc-win64.zip", "checksum": "SHA-256:" + arac_x64, "size": "5"}]},
                {"name": "uploader", "version": "2", "systems": [
                    {"host": "i686-mingw32", "url": "https://ornek.test/uploader-win32.zip",
                     "archiveFileName": "uploader-win32.zip", "checksum": "SHA-256:" + arac_x86, "size": "5"}]},
                {"name": "kesif", "version": "1.2.0", "systems": [
                    {"host": "i686-mingw32", "url": "https://ornek.test/kesif-1.2.0.zip",
                     "archiveFileName": "kesif-1.2.0.zip", "checksum": "SHA-256:" + ag.ekle("https://ornek.test/kesif-1.2.0.zip", b"k12"), "size": "3"}]},
                {"name": "kesif", "version": "1.10.0", "systems": [
                    {"host": "i686-mingw32", "url": "https://ornek.test/kesif-1.10.0.zip",
                     "archiveFileName": "kesif-1.10.0.zip", "checksum": "SHA-256:" + ag.ekle("https://ornek.test/kesif-1.10.0.zip", b"k110"), "size": "4"}]},
            ]}, {
            "name": "builtin", "platforms": [], "tools": [
                {"name": "serial-discovery", "version": "1.4.3", "systems": [
                    {"host": "x86_64-mingw32", "url": "https://ornek.test/sd-1.4.3.zip", "archiveFileName": "sd-1.4.3.zip",
                     "checksum": "SHA-256:" + "1" * 64, "size": "1"}]},
                {"name": "serial-discovery", "version": "1.10.0", "systems": [
                    {"host": "i686-mingw32", "url": "https://ornek.test/sd-1.10.0-32.zip", "archiveFileName": "sd-1.10.0-32.zip",
                     "checksum": "SHA-256:" + "2" * 64, "size": "1"},
                    {"host": "amd64-pc-cygwin", "url": "https://ornek.test/sd-1.10.0-64.zip", "archiveFileName": "sd-1.10.0-64.zip",
                     "checksum": "SHA-256:" + ag.ekle("https://ornek.test/sd-1.10.0-64.zip", b"sd"), "size": "2"}]},
            ]}]}
        dizin_baytlari = json.dumps(dizin).encode()
        self.manifest = {"packages": [
            {"id": "ide", "version": "2", "url": "https://ornek.test/indir/ide_2.msi", "sha256": ag.ekle("https://ornek.test/indir/ide_2.msi", b"ide")},
            {"id": "kart:esp", "version": "1.0.0", "url": "https://ornek.test/kart-1.0.0.zip", "sha256": ag.ekle("https://ornek.test/kart-1.0.0.zip", b"platform"),
             "index": "https://ornek.test/package_kart_index.json", "indexSha256": ag.ekle("https://ornek.test/package_kart_index.json", dizin_baytlari)},
            {"id": "CH340", "version": "4", "url": "https://ornek.test/CH341SER.ZIP", "sha256": None, "dogrulanmadi": "özet yok"},
        ], "boards": [], "builtinTools": [
            {"name": "serial-discovery", "version": "1.10.0", "url": "https://ornek.test/sd-1.10.0-64.zip",
             "archiveFileName": "sd-1.10.0-64.zip", "sha256": sha(b"sd")}]}
        self.manifest_yolu = self.kok / "manifest.json"
        self.manifest_yolu.write_text(json.dumps(self.manifest), encoding="utf-8")
        self.exe = self.kok / "KartOnar.exe"
        self.exe.write_bytes(b"MZ")
        self.cikti = self.kok / "dist"

    def tearDown(self):
        ph.indir = self.eski
        self.tmp.cleanup()

    def calistir(self, *ek):
        satirlar = []
        kod = ph.calistir(["--manifest", str(self.manifest_yolu), "--exe", str(self.exe), "--cikti", str(self.cikti), *ek],
                          yaz=satirlar.append)
        return kod, "\n".join(satirlar)

    def test_tam_paket_duzeni(self):
        kod, cikti = self.calistir()
        self.assertEqual(kod, 0, cikti)
        with zipfile.ZipFile(self.cikti / "KartOnar-Tam.zip") as z:
            adlar = set(z.namelist())
        self.assertEqual(adlar, {
            "KartOnar.exe",
            "payload/ide_2.msi",
            "payload/kart-1.0.0.zip",
            "payload/Arduino15/package_kart_index.json",
            "payload/Arduino15/staging/packages/gcc-win64.zip",
            "payload/Arduino15/staging/packages/uploader-win32.zip",
            "payload/Arduino15/staging/packages/kesif-1.10.0.zip",
            "payload/Arduino15/staging/packages/sd-1.10.0-64.zip",
        })
        self.assertIn("CH340: özet yok", cikti)
        self.assertNotIn("https://ornek.test/CH341SER.ZIP", self.ag.istekler)
        self.assertNotIn("https://ornek.test/gcc-linux.tgz", self.ag.istekler)
        self.assertFalse((self.cikti / ".indirme").exists())
        # İkinci çalıştırma doğrulanmış dosyaları yeniden indirmez.
        self.ag.istekler.clear()
        self.assertEqual(self.calistir()[0], 0)
        self.assertEqual(self.ag.istekler, [])

    def test_bozuk_ozet_dosyayi_siler_ve_hata_verir(self):
        self.ag.dosyalar["https://ornek.test/indir/ide_2.msi"] = b"bozuk"
        kod, cikti = self.calistir()
        self.assertEqual(kod, 1)
        self.assertIn("SHA256 tutmadı", cikti)
        self.assertFalse((self.cikti / "payload" / "ide_2.msi").exists())
        self.assertFalse((self.cikti / "KartOnar-Tam.zip").exists())
        self.assertEqual(list((self.cikti / ".indirme").glob("*")) if (self.cikti / ".indirme").exists() else [], [])

    def test_bozuk_arac_staging_disinda_kalir(self):
        self.ag.dosyalar["https://ornek.test/gcc-win64.zip"] = b"degisti"
        kod, _ = self.calistir()
        self.assertEqual(kod, 1)
        staging = self.cikti / "payload" / "Arduino15" / "staging" / "packages"
        self.assertNotIn("gcc-win64.zip", [p.name for p in staging.iterdir()])

    def test_planda_olmayan_staging_dosyasi_silinir(self):
        staging = self.cikti / "payload" / "Arduino15" / "staging" / "packages"
        staging.mkdir(parents=True)
        (staging / "eski.zip").write_bytes(b"x")
        self.assertEqual(self.calistir()[0], 0)
        self.assertFalse((staging / "eski.zip").exists())

    def test_dry_run_hicbir_sey_yazmaz(self):
        kod, cikti = self.calistir("--dry-run")
        self.assertEqual(kod, 0)
        self.assertEqual(self.ag.istekler, [])
        self.assertFalse(self.cikti.exists())
        self.assertIn("payload/ide_2.msi", cikti)
        self.assertIn("Arduino15/package_kart_index.json", cikti)
        self.assertIn("dizinleri indirilince belirlenir", cikti)
        self.assertIn("CH340", cikti)
        self.assertIn("payload/Arduino15/staging/packages/sd-1.10.0-64.zip", cikti)

    def test_dry_run_yerel_dizinden_araclari_listeler(self):
        hedef = self.cikti / "payload" / "Arduino15"
        hedef.mkdir(parents=True)
        (hedef / "package_kart_index.json").write_bytes(self.ag.dosyalar["https://ornek.test/package_kart_index.json"])
        kod, cikti = self.calistir("--dry-run")
        self.assertEqual(kod, 0)
        self.assertIn("staging/packages/gcc-win64.zip", cikti)
        self.assertIn("staging/packages/uploader-win32.zip", cikti)
        self.assertEqual(self.ag.istekler, [])

    def test_https_disi_ve_cakisan_ad_reddedilir(self):
        self.manifest["packages"][0]["url"] = "http://ornek.test/ide_2.msi"
        self.manifest_yolu.write_text(json.dumps(self.manifest), encoding="utf-8")
        with self.assertRaises(ph.HazirlamaHatasi):
            self.calistir("--dry-run")
        self.manifest["packages"][0]["url"] = "https://ornek.test/b/kart-1.0.0.zip"
        self.manifest_yolu.write_text(json.dumps(self.manifest), encoding="utf-8")
        with self.assertRaises(ph.HazirlamaHatasi):
            self.calistir("--dry-run")

    def test_builtin_pini_dizinle_uyusmazsa_hata(self):
        self.manifest["builtinTools"][0]["version"] = "1.4.3"
        self.manifest_yolu.write_text(json.dumps(self.manifest), encoding="utf-8")
        kod, cikti = self.calistir()
        self.assertEqual(kod, 1)
        self.assertIn("builtin:serial-discovery pini", cikti)
        self.assertFalse((self.cikti / "KartOnar-Tam.zip").exists())

    def test_atlanan_arac_plana_girmez(self):
        dizin = {"packages": [{"name": "kart", "platforms": [{
            "architecture": "esp", "version": "1", "toolsDependencies": [
                {"packager": "kart", "name": "gcc", "version": "9"}, {"packager": "kart", "name": "gdb", "version": "1"}]}],
            "tools": [{"name": "gcc", "version": "9", "systems": [
                {"host": "x86_64-mingw32", "url": "https://ornek.test/gcc.zip", "archiveFileName": "gcc.zip",
                 "checksum": "SHA-256:" + "0" * 64}]}]}]}
        manifest = {"packages": [{"id": "kart:esp", "version": "1", "index": "x", "atlananAraclar": ["gdb"]}]}
        self.assertEqual(["kart:gcc@9"], [g.kimlik for g in ph.platform_plani(manifest, [dizin])])

    def test_surum_sirasi_ve_host(self):
        surumler = ["1.4.3", "1.10.0", "5.8-arduino11", "5.8-arduino12", "5.8", "0.12.0-esp32-20260424"]
        self.assertEqual(sorted(surumler, key=ph.surum_anahtari),
                         ["0.12.0-esp32-20260424", "1.4.3", "1.10.0", "5.8-arduino11", "5.8-arduino12", "5.8"])
        sistemler = [{"host": "i686-mingw32"}, {"host": "x86_64-w64-mingw32"}]
        self.assertEqual(ph.windows_sistemi(sistemler)["host"], "x86_64-w64-mingw32")
        self.assertEqual(ph.windows_sistemi([{"host": "i686-w64-mingw32"}])["host"], "i686-w64-mingw32")
        self.assertIsNone(ph.windows_sistemi([{"host": "x86_64-linux-gnu"}]))
        self.assertEqual(ph.dosya_adi("https://a.test/x/b%20c.cab?q=1"), "b%20c.cab")

    def test_ciplak_olmayan_adlar_reddedilir(self):
        for ad in ["", ".", "..", "a/b.zip", "..\\x.zip", "x\\y"]:
            with self.assertRaises(ph.HazirlamaHatasi, msg=ad):
                ph.ciplak_ad(ad, "test")
        self.assertEqual(ph.ciplak_ad("ok-1.0.zip", "test"), "ok-1.0.zip")
        with self.assertRaises(ph.HazirlamaHatasi):
            ph.dosya_adi("https://a.test/dizin/")
        with self.assertRaises(ph.HazirlamaHatasi):
            ph.builtin_girdisi({"name": "x", "version": "1", "url": "https://a.test/x", "archiveFileName": "../x.zip", "sha256": "0" * 64})
        # Dizindeki arşiv adı payload dışına çıkamaz.
        dizin = json.loads(self.ag.dosyalar["https://ornek.test/package_kart_index.json"])
        dizin["packages"][0]["tools"][0]["systems"][2]["archiveFileName"] = "..\\..\\kotu.zip"
        with self.assertRaises(ph.HazirlamaHatasi):
            ph.arac_plani(self.manifest, [dizin])

    def test_sembolik_baglanti_zipe_girmez(self):
        dis = self.kok / "gizli.txt"
        dis.write_text("sır")
        staging = self.cikti / "payload" / "Arduino15"
        staging.mkdir(parents=True)
        (self.cikti / "payload" / "baglanti.txt").symlink_to(dis)
        kod_hata = None
        try:
            kod_hata = self.calistir()
        except ph.HazirlamaHatasi as hata:
            kod_hata = str(hata)
        self.assertIn("Sembolik bağlantı", str(kod_hata))
        self.assertFalse((self.cikti / "KartOnar-Tam.zip").exists())
        (self.cikti / "payload" / "baglanti.txt").unlink()
        exe_baglanti = self.kok / "baglanti.exe"
        exe_baglanti.symlink_to(self.exe)
        self.exe = exe_baglanti
        with self.assertRaises(ph.HazirlamaHatasi):
            self.calistir()

    def test_gercek_manifest_plani(self):
        plan, atlanan = ph.ana_plan(json.loads((ph.ROOT / "manifest.json").read_text(encoding="utf-8")))
        yollar = {g.goreli.as_posix() for g in plan}
        self.assertIn("arduino-ide_2.3.11_Windows_64bit.msi", yollar)
        self.assertIn("arduino-cli_1.6.1_Windows_64bit.zip", yollar)
        self.assertIn("Arduino15/package_index.json", yollar)
        self.assertIn("Arduino15/package_deneyapkart_index.json", yollar)
        self.assertEqual(atlanan, [])
        kimlikler = {g.kimlik: g.goreli.as_posix() for g in plan}
        for surucu in ("CP210x", "CH340"):
            self.assertRegex(kimlikler[surucu], r"^[0-9a-f-]+_[0-9a-f]+\.cab$")
        self.assertEqual({b["name"] for b in json.loads((ph.ROOT / "manifest.json").read_text(encoding="utf-8"))["builtinTools"]},
                         {"ctags", "dfu-discovery", "mdns-discovery", "serial-discovery", "serial-monitor"})


if __name__ == "__main__":
    unittest.main()
