import base64
import io
import ipaddress
import json
import shlex
import socket
import tempfile
import threading
import unittest
import urllib.error
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import baglan

KIMLIK = "0123456789abcdef0123456789abcdef"
BITIS = 1798000000
# tests/AtolyeKimligiTests.cs aynı duyuruyu üretir; biçim değişirse iki taraf birlikte güncellenir.
DUYURU = f"KartOnar/1 12 {KIMLIK} {BITIS} UEMtMDc w5bEn3JlbmNp"
# Gömülü MSI'ın gerçek bilgisayarda okunan sürüm satırı.
SATIR = "SSH-2.0-OpenSSH_for_Windows_10.4 Win32-OpenSSH-GitHub " + DUYURU


def pc(numara=12, ad="PC-07", hesap="ali", kimlik=KIMLIK, bitis=BITIS, ip="192.168.1.7", tunel=None):
    return baglan.Bilgisayar(numara, ad, hesap, kimlik, bitis, ip, tunel)


def b64(metin):
    return base64.urlsafe_b64encode(metin.encode()).decode().rstrip("=")


class BaglanTest(unittest.TestCase):
    def setUp(self):
        self.get = self.enterContext(patch("urllib.request.urlopen"))
        self.run_ssh = self.enterContext(patch("subprocess.run"))
        self.yanit()

    def yanit(self, adres="https://abc-1.trycloudflare.com", hesap="pc\\ali"):
        paket = {"surum": "tunel-kod", "log": f"TUNEL {adres}\nSSH yok\nKULLANICI {hesap}"}
        self.get.return_value = io.BytesIO(json.dumps(paket).encode())

    @patch("sys.argv", ["baglan.py", "k7m2qx"])
    def test_baglan(self):
        self.run_ssh.return_value.returncode = 23
        self.assertEqual(baglan.main(), 23)
        self.get.assert_called_once()
        istek = self.get.call_args.args[0]
        self.assertEqual(istek.full_url,
                         "https://kartonar-log.nisa5403.workers.dev/log/K7M2QX?format=json")
        self.assertEqual(istek.get_header("User-agent"), "KartOnar-baglan")
        self.assertEqual(self.get.call_args.kwargs, {"timeout": 15})
        self.run_ssh.assert_called_once_with([
            "ssh", "-i", str(Path.home() / ".ssh/deneyap_ed25519"),
            "-o", "IdentitiesOnly=yes", "-o", "PreferredAuthentications=publickey", "-o", "ForwardAgent=no", "-o",
            "ProxyCommand=cloudflared access ssh --hostname abc-1.trycloudflare.com",
            "ali@abc-1.trycloudflare.com"], check=False)

    @patch("sys.argv", ["baglan.py", "K7M2QX", "--yalniz-yazdir"])
    def test_yazdir(self):
        self.yanit(hesap="pc\\Ali Can")
        with redirect_stdout(io.StringIO()) as cikti:
            self.assertEqual(baglan.main(), 0)
        self.assertEqual(shlex.split(cikti.getvalue())[-1], "Ali Can@abc-1.trycloudflare.com")
        self.run_ssh.assert_not_called()

    def test_gecersiz_kod(self):
        with self.assertRaises(ValueError):
            baglan.komut("../log")
        self.get.assert_not_called()

    def test_gecersiz_kayit(self):
        for adres in ("https://api.trycloudflare.com", "https://-a.trycloudflare.com",
                      "https://a-.trycloudflare.com", "https://" + "a" * 64 + ".trycloudflare.com",
                      "http://a.trycloudflare.com", "https://a.trycloudflare.com.evil",
                      "https://a;id.trycloudflare.com", "https://a.trycloudflare.com\nTUNEL b"):
            with self.subTest(adres=adres), self.assertRaises(ValueError):
                self.yanit(adres)
                baglan.komut("K7M2QX")
        with self.assertRaises(ValueError):
            self.yanit(hesap="-oProxyCommand=id")
            baglan.komut("K7M2QX")
        self.run_ssh.assert_not_called()

    def test_numarali_kayit_kimlige_bagli_anahtar_kullanir(self):
        paket = {"surum": "tunel-kod", "log": "TUNEL https://a.trycloudflare.com\nKULLANICI pc\\ali",
                 "numara": 12, "kimlik": KIMLIK, "bitis": BITIS, "bilgisayar": "PC-07"}
        self.assertIn(f"HostKeyAlias=kartonar-{KIMLIK}", baglan.ssh_komutu(baglan.tunel_coz(paket)))
        bozuk = baglan.tunel_coz({**paket, "numara": True, "kimlik": "-oX", "bitis": "1",
                                  "bilgisayar": "\x1b[2J"})
        self.assertEqual((bozuk.numara, bozuk.kimlik, bozuk.bitis, bozuk.ad), (None, None, None, "?"))
        for bitis in (-1, 0, 10**400):
            with self.subTest(bitis=bitis):
                self.assertIsNone(baglan.tunel_coz({**paket, "bitis": bitis}).bitis)


class YerelTest(unittest.TestCase):
    def test_duyuru(self):
        self.assertEqual(baglan.duyuru_coz(SATIR, "10.0.0.5"),
                         pc(hesap="Öğrenci", ip="10.0.0.5"))
        self.assertIsNone(baglan.duyuru_coz(SATIR.replace(" 12 ", " - "), "10.0.0.5").numara)

    def test_yazilim_adi_olmayan_satir(self):
        satir = SATIR.replace(" Win32-OpenSSH-GitHub", "")
        self.assertEqual(baglan.duyuru_coz(satir, "10.0.0.5"), baglan.duyuru_coz(SATIR, "10.0.0.5"))
        self.assertIsNone(baglan.duyuru_coz(SATIR.replace("Win32-OpenSSH-GitHub", "x y"), "10.0.0.5"))

    def test_guvenilmez_duyuru_reddedilir(self):
        on = f"SSH-2.0-OpenSSH_for_Windows_10.4 KartOnar/1 12 {KIMLIK} {BITIS} "
        for satir in ("SSH-2.0-OpenSSH_10.2", SATIR.replace(" 12 ", " 0 "), SATIR.replace(" 12 ", " 1000 "),
                      SATIR.replace(KIMLIK, "-oProxyCommand=id"), SATIR + " ek",
                      on + b64("-pc") + " " + b64("ali"), on + b64("PC\x1b[2J") + " " + b64("ali"),
                      on + b64("PC") + " " + b64("-oProxyCommand=id"), on + b64("PC") + " " + b64("a;id"),
                      on + b64("PC") + " " + b64("ali\n"), on + "A " + b64("ali"), on + "_w " + b64("ali")):
            with self.subTest(satir=satir):
                self.assertIsNone(baglan.duyuru_coz(satir, "10.0.0.5"))

    def test_ssh_yerel_agda_arguman_listesidir(self):
        self.assertEqual(baglan.ssh_komutu(pc(tunel="a.trycloudflare.com")), [
            "ssh", "-i", str(Path.home() / ".ssh/deneyap_ed25519"),
            "-o", "IdentitiesOnly=yes", "-o", "PreferredAuthentications=publickey", "-o", "ForwardAgent=no",
            "-o", f"HostKeyAlias=kartonar-{KIMLIK}", "ali@192.168.1.7"])

    def test_surum_satiri_gercek_soketten_okunur(self):
        for gonderilen, beklenen in ((SATIR.encode() + b"\r\nikili\xff", SATIR), (b"yarim", None),
                                     (b"a" * 5000, None), (b"\xff\n", None)):
            with self.subTest(gonderilen=gonderilen[:20]), socket.create_server(("127.0.0.1", 0)) as sunucu:
                def yanitla(sunucu=sunucu, veri=gonderilen):
                    with sunucu.accept()[0] as istemci:
                        istemci.sendall(veri)
                is_parcacigi = threading.Thread(target=yanitla)
                is_parcacigi.start()
                asil = socket.create_connection
                with patch("socket.create_connection",
                           lambda adres, a=asil, s=sunucu, **k: a(s.getsockname(), **k)):
                    self.assertEqual(baglan.surum_satiri("10.0.0.5"), beklenen)
                is_parcacigi.join(5)

    def test_tarama_eski_surumu_ayri_bildirir(self):
        satirlar = {"192.168.1.1": SATIR, "192.168.1.2": "SSH-2.0-OpenSSH_for_Windows_9.5",
                    "192.168.1.3": "SSH-2.0-OpenSSH_10.2"}
        uyarilar = []
        with patch.object(baglan, "surum_satiri", satirlar.get):
            liste = baglan.yerelde_bul([ipaddress.ip_network("192.168.1.0/29")], uyarilar.append)
        self.assertEqual([b.ip for b in liste], ["192.168.1.1"])
        self.assertEqual(len(uyarilar), 1)
        self.assertTrue(uyarilar[0].endswith(": 192.168.1.2"))

    def test_ag_secimi(self):
        tablo = ("Iface Destination Gateway Flags RefCnt Use Metric Mask MTU Window IRTT\n"
                 "wlan0 00000000 016EA8C0 0003 0 0 600 00000000 0 0 0\n"
                 "wlan0 006EA8C0 00000000 0001 0 0 600 00FEFFFF 0 0 0\n"
                 "docker0 000011AC 00000000 0001 0 0 0 0000FFFF 0 0 0\n")
        self.assertEqual(list(baglan.linux_aglari(tablo, lambda ad: ad == "wlan0")),
                         [ipaddress.ip_network("192.168.110.0/23")])
        self.assertEqual(str(baglan.ag_secenegi("192.168.1.7/24")), "192.168.1.0/24")
        for metin in ("8.8.8.0/24", "10.0.0.0/8", "-x", "::1/128"):
            with self.subTest(metin=metin), self.assertRaises(ValueError):
                baglan.ag_secenegi(metin)

    def test_genis_agda_yakin_adresler_taranir(self):
        uyarilar = []
        with (patch.object(baglan, "linux_aglari", return_value=[ipaddress.ip_network("10.0.0.0/8")]),
              patch.object(baglan, "kendi_adresleri", return_value={"10.1.2.3", "127.0.0.1", "8.8.8.8"})):
            self.assertEqual(baglan.aglar(uyarilar.append), {ipaddress.ip_network("10.1.2.0/24")})
        self.assertEqual(len(uyarilar), 1)


class TunelListesiTest(unittest.TestCase):
    def test_eski_worker_listesi_numarayi_kayittan_alir(self):
        def kayit(numara, host, kimlik=KIMLIK):
            return {"surum": "tunel-kod", "bilgisayar": "PC", "numara": numara, "kimlik": kimlik, "bitis": BITIS,
                    "log": f"TUNEL https://{host}.trycloudflare.com\nKULLANICI PC\\ali"}
        yanitlar = {"/liste?tumu=1": [{"kod": k, "surum": s} for k, s in (
                        ("ABC234", "tunel-kod"), ("ABC235", "tunel-kod"), ("ABC236", "1"),
                        ("../x", "tunel-kod"), ("ABC237", "tunel-kod"), ("ABC238", "tunel-kod"),
                        ("ABC239", "tunel-kod"))],
                    "/log/ABC234?format=json": kayit(12, "yeni"),
                    "/log/ABC235?format=json": kayit(11, "eski"),
                    "/log/ABC237?format=json": kayit(None, "numarasiz", None),
                    "/log/ABC238?format=json": {"surum": "tunel-kod", "log": "bozuk"},
                    "/log/ABC239?format=json": None}
        ham = {"/log/ABC239?format=json": "[" * 200000}
        with (patch("urllib.request.build_opener") as kur,
              patch.object(baglan, "tunel_acik", lambda host: not host.startswith("eski"))):
            kur.return_value.open.side_effect = lambda istek, timeout: io.BytesIO(
                (ham.get(istek.selector) or json.dumps(yanitlar[istek.selector])).encode())
            liste = baglan.tunelleri_bul("gizli", self.fail)
        self.assertIsInstance(kur.call_args.args[0], baglan.YonlendirmeYok)
        self.assertEqual([(b.numara, b.tunel) for b in liste],
                         [(12, "yeni.trycloudflare.com"), (None, "numarasiz.trycloudflare.com")])

    def test_taklit_kayit_gercegini_gizlemez(self):
        def kayit(kod):
            sira = "23456789".index(kod[-1])
            host, ad = ("sahte", "X") if sira == 0 else ("gercek", "PC")
            return {"surum": "tunel-kod", "bilgisayar": ad, "numara": 12, "kimlik": KIMLIK, "bitis": BITIS + sira,
                    "log": f"TUNEL https://{host}.trycloudflare.com\nKULLANICI PC\\ali"}
        kodlar = ["ABCDE" + s for s in "234"]
        uyarilar = []

        def yanitla(istek, timeout):
            yol = istek.selector
            veri = ([{"kod": k, "surum": "tunel-kod"} for k in kodlar] if yol.startswith("/liste")
                    else kayit(yol[5:11]))
            return io.BytesIO(json.dumps(veri).encode())
        with (patch("urllib.request.build_opener") as kur, patch.object(baglan, "tunel_acik", return_value=True),
              patch.object(baglan, "KAYIT_SINIRI", 3)):
            kur.return_value.open.side_effect = yanitla
            liste = baglan.tunelleri_bul("gizli", uyarilar.append)
            self.assertEqual([(b.ad, b.bitis - BITIS) for b in liste], [("X", 0), ("PC", 1)])
            self.assertEqual(uyarilar, [])
            kodlar.append("ABCDE5")
            baglan.tunelleri_bul("gizli", uyarilar.append)
        self.assertEqual(len(uyarilar), 1)

    def test_bozuk_anahtar_hataya_yazilmaz(self):
        for anahtar in ("gizli\nX: 1", "gizliş", ""):
            with self.subTest(anahtar=anahtar), self.assertRaises(ValueError) as hata:
                baglan.tunelleri_bul(anahtar, self.fail)
            self.assertNotIn("gizli", str(hata.exception))

    def test_kapali_tunel(self):
        for sonuc, acik in ((urllib.error.HTTPError("", 530, "", {}, io.BytesIO()), False),
                            (urllib.error.HTTPError("", 502, "", {}, io.BytesIO()), True),
                            (urllib.error.URLError(socket.gaierror()), False), (TimeoutError(), True)):
            with self.subTest(sonuc=sonuc), patch("urllib.request.build_opener") as kur:
                kur.return_value.open.side_effect = sonuc
                self.assertIs(baglan.tunel_acik("a.trycloudflare.com"), acik)


class AnahtarTest(unittest.TestCase):
    def ac(self, kodlar, terminal=True):
        """kodlar: ssh-add seçeneği -> sırayla dönecek çıkış kodları."""
        cagrilar = []

        def run(komut, **_):
            cagrilar.append(komut)
            sira = kodlar.get(komut[1], [0])
            return SimpleNamespace(returncode=sira.pop(0) if len(sira) > 1 else sira[0])
        with (tempfile.TemporaryDirectory() as dizin, redirect_stderr(io.StringIO()) as hata,
              patch.object(baglan, "ANAHTAR", Path(dizin, "anahtar")), patch("subprocess.run", run),
              patch("sys.stdin", SimpleNamespace(isatty=lambda: terminal)),
              patch.dict("os.environ", {"XDG_RUNTIME_DIR": dizin})):
            Path(dizin, "anahtar.pub").touch()
            baglan.anahtari_ac()
        return [k[0] if k[0] == "ssh-agent" else k[1] for k in cagrilar], hata.getvalue()

    def test_parola_yalniz_gerekince_sorulur(self):
        self.assertEqual(self.ac({"-T": [0]}), (["-T"], ""))
        self.assertEqual(self.ac({"-T": [1, 0]}), (["-T", "-l", "-T"], ""))
        cagrilar, hata = self.ac({"-T": [1], "-l": [2]})
        self.assertEqual(cagrilar, ["-T", "-l", "ssh-agent", "-T", "-q"])
        self.assertIn("anahtar parolanızı yazıp", hata)
        self.assertEqual(self.ac({"-T": [1]}, terminal=False), ([], ""))

    def test_yardim_parola_sormaz(self):
        for argv, beklenen in ((["x", "--help"], 0), (["x", "12"], 1)):
            with (self.subTest(argv=argv), patch("sys.argv", argv), patch.object(baglan, "anahtari_ac") as ac,
                  self.assertRaises(SystemExit) as cikis):
                baglan.calistir(lambda: 3)
            self.assertEqual((ac.call_count, cikis.exception.code), (beklenen, 3))


class KomutTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.dict("os.environ"))
        baglan.os.environ.pop("EGITMEN_ANAHTARI", None)
        self.enterContext(patch.object(baglan, "aglar", return_value=[]))
        self.yerel = self.enterContext(patch.object(baglan, "yerelde_bul", return_value=[]))
        self.tunel = self.enterContext(patch.object(baglan, "tunelleri_bul", return_value=[]))
        self.run_ssh = self.enterContext(patch("subprocess.run"))
        self.run_ssh.return_value.returncode = 0
        self.enterContext(patch("time.time", return_value=BITIS - 3900))

    def calistir(self, *argv, giris=""):
        with (patch("sys.argv", ["baglan.py", *argv]), patch("sys.stdin", io.StringIO(giris)),
              redirect_stdout(io.StringIO()) as cikti, redirect_stderr(io.StringIO()) as hata):
            kod = baglan.main()
        return kod, cikti.getvalue(), hata.getvalue()

    def test_yerel_ag_tek_basina_yeterlidir(self):
        self.yerel.return_value = [pc(), pc(3, "PC-03", kimlik="a" * 32, ip="192.168.1.3", bitis=1)]
        kod, cikti, _ = self.calistir()
        self.assertEqual(kod, 0)
        self.assertEqual([s.split() for s in cikti.splitlines()[1:]], [
            ["3", "PC-03", "aaaaaaaa", "192.168.1.3", "bilinmiyor"],
            ["12", "PC-07", "01234567", "192.168.1.7", "en", "az", "1:05"]])
        self.tunel.assert_not_called()
        self.run_ssh.assert_not_called()

    def test_log_kutusu_engelliyken_yerele_baglanir(self):
        baglan.os.environ["EGITMEN_ANAHTARI"] = "gizli"
        self.tunel.side_effect = urllib.error.URLError("engelli")
        self.yerel.return_value = [pc()]
        kod, _, hata = self.calistir("012")
        self.assertEqual(kod, 0)
        self.assertEqual(self.run_ssh.call_args.args[0][-1], "ali@192.168.1.7")
        self.assertIn("Tünel kayıtları okunamadı", hata)
        self.assertNotIn("gizli", hata + str(self.run_ssh.call_args))

    def test_ayni_kurulum_birlesir_farkli_kurulum_ayri_kalir(self):
        yerel = pc()
        ayni = pc(ip=None, tunel="a.trycloudflare.com")
        baska = pc(kimlik="b" * 32, ip=None, tunel="b.trycloudflare.com")
        liste = baglan.birlestir([yerel], [ayni, baska])
        self.assertEqual([(b.ip, b.tunel) for b in liste],
                         [(None, "b.trycloudflare.com"), ("192.168.1.7", "a.trycloudflare.com")])

    def test_kimligi_kopyalayan_yerel_cihaz_tuneli_gizlemez(self):
        baglan.os.environ["EGITMEN_ANAHTARI"] = "gizli"
        self.yerel.return_value = [pc(99, "SAHTE")]
        self.tunel.return_value = [pc(ip=None, tunel="a.trycloudflare.com")]
        kod, _, hata = self.calistir("12", giris="e\n")
        self.assertEqual(kod, 0)
        self.assertIn("taklit olabilir: 01234567", hata)
        self.assertEqual(self.run_ssh.call_args.args[0][-1], "ali@a.trycloudflare.com")

    def test_yalniz_tuneldeki_bilgisayar_onay_ister(self):
        baglan.os.environ["EGITMEN_ANAHTARI"] = "gizli"
        self.tunel.return_value = [pc(ip=None, tunel="a.trycloudflare.com")]
        for giris in ("", "\n", "h\n"):
            with self.subTest(giris=giris):
                self.assertEqual(self.calistir("12", giris=giris)[0], 1)
        self.run_ssh.assert_not_called()

    def test_ayni_numarada_secim(self):
        self.yerel.return_value = [pc(ip="192.168.1.7"), pc(kimlik="b" * 32, ip="192.168.1.8")]
        _, _, hata = self.calistir("12", giris="2\n")
        self.assertIn("192.168.1.7", hata)
        self.assertEqual(self.run_ssh.call_args.args[0][-1], "ali@192.168.1.8")
        self.run_ssh.reset_mock()
        for giris in ("", "0\n", "3\n", "-1\n", "x\n"):
            with self.subTest(giris=giris):
                self.assertEqual(self.calistir("12", giris=giris)[0], 1)
        self.run_ssh.assert_not_called()

    def test_farkli_kurulumda_ayni_numara_uyarir(self):
        self.yerel.return_value = [pc(), pc(ad="PC-08", kimlik="b" * 32, ip="192.168.1.8"), pc(3, kimlik="c" * 32)]
        for hedef in ((), ("12",)):
            with self.subTest(hedef=hedef):
                _, _, hata = self.calistir(*hedef, giris="1\n")
                self.assertIn("12 numarası birden çok bilgisayarda var: PC-07 (01234567), PC-08 (bbbbbbbb).", hata)
                self.assertIn("atolye.txt içindeki NUMARA satırını silin", hata)
                self.assertNotIn("3 numarası", hata)

    def test_tek_kurulum_iki_yoldan_uyarmaz(self):
        baglan.os.environ["EGITMEN_ANAHTARI"] = "gizli"
        self.yerel.return_value = [pc(), pc(ip="192.168.1.9")]
        self.tunel.return_value = [pc(ip=None, tunel="a.trycloudflare.com"), pc(ad="?", kimlik=None, ip=None, tunel="b.trycloudflare.com")]
        self.assertNotIn("birden çok bilgisayarda", self.calistir()[2])

    def test_bulunamayan_ve_gecersiz_numara(self):
        for hedef in ("12", "0", "1000"):
            with self.subTest(hedef=hedef):
                self.assertEqual(self.calistir(hedef)[0], 1)
        self.assertEqual(self.calistir()[0], 1)
        self.run_ssh.assert_not_called()

    def test_anahtar_gizli_sorulur(self):
        with patch("getpass.getpass", return_value="gizli"):
            self.calistir("--tunel")
        self.tunel.assert_called_once()
        self.assertEqual(self.tunel.call_args.args[0], "gizli")

    def test_ag_secenegi_taramaya_gecer(self):
        self.calistir("--ag", "10.0.0.0/24")
        self.assertEqual(self.yerel.call_args.args[0], [ipaddress.ip_network("10.0.0.0/24")])
        with self.assertRaises(SystemExit), redirect_stderr(io.StringIO()):
            self.calistir("--ag", "8.8.8.0/24")
