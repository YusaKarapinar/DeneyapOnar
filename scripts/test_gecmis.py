import base64
import io
import json
import subprocess
import sys
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest.mock import patch

import baglan
import gecmis

KIMLIK = "0123456789abcdef" * 2
A = "20261222-101500-123-" + "a" * 32 + ".log"
B = "20261221-091500-123-" + "b" * 32 + ".log"
PC = baglan.Bilgisayar(12, "PC-07", "ali", KIMLIK, 1, ip="192.168.1.7")


class KutuTest(unittest.TestCase):
    def test_yalniz_numaranin_gunlukleri(self):
        otomatik = {"numara": 12, "kimlik": KIMLIK, "log": f"--- Oturum {A} ---\nbir\n--- Oturum {B} ---\niki\n"}
        yanit = {"/liste?tumu=1": [
                     {"kod": "ABC234", "zaman": "2026-12-22T10:20:00.000Z", "bilgisayar": "PC-12-otomatik"},
                     {"kod": "ABC235", "zaman": "2026-12-22T10:10:00.000Z", "numara": 12, "surum": "1"},
                     {"kod": "ABC236", "numara": 13}, {"kod": "ABC237", "numara": 12, "surum": "tunel-kod"},
                     {"kod": "../../x", "numara": 12}, {"kod": "ABC238", "numara": 12}, {"kod": "ABC239", "numara": 12}],
                 "/log/ABC234?format=json": otomatik,
                 "/log/ABC235?format=json": {"numara": 12, "log": "elle", "kimlik": "\x1b[2J"},
                 "/log/ABC238?format=json": {"numara": 13, "log": "baska"},
                 "/log/ABC239?format=json": ["bozuk"]}
        uyarilar = []
        with patch("urllib.request.build_opener") as kur:
            kur.return_value.open.side_effect = lambda istek, timeout: io.BytesIO(
                json.dumps(yanit[istek.selector]).encode())
            liste = gecmis.kutudan(12, "gizli", uyarilar.append)
        self.assertIsInstance(kur.call_args.args[0], baglan.YonlendirmeYok)
        self.assertEqual([(g.ad, g.metin) for g in liste], [(A, "bir"), (B, "iki"), (None, "elle")])
        self.assertEqual([g.kimlik for g in liste], [KIMLIK, KIMLIK, None])
        self.assertEqual(liste[0].zaman, "2026-12-22 10:15")
        self.assertEqual(uyarilar, ["2 kayıt okunamadı."])

    def test_birlestirme(self):
        def kutu(ad, metin, kod="ABC234", kimlik=KIMLIK):
            return gecmis.Gunluk("2026-12-22 10:15", "kutu " + kod, 1, ad, metin, kimlik=kimlik)
        uzak = gecmis.Gunluk("2026-12-22 10:15", "bilgisayar", 1, A, bilgisayar=PC, kimlik=KIMLIK)
        self.assertEqual(gecmis.birlestir([kutu(A, "x")], [uzak]), [uzak])
        baska = kutu(A, "x", kimlik="f" * 32)
        self.assertEqual(gecmis.birlestir([baska], [uzak]), [uzak, baska])
        ayni, farkli = kutu(B, "x", "ABC235"), kutu(B, "sahte")
        self.assertEqual(gecmis.birlestir([kutu(B, "x"), ayni, farkli], []), [kutu(B, "x"), farkli])
        self.assertEqual(len(gecmis.birlestir([kutu(None, "x"), kutu(None, "x", "ABC235")], [])), 2)


class SshTest(unittest.TestCase):
    def sahte(self, kod):
        """ssh yerine verilen Python kodunu çalıştırır, istenen komutu saklar."""
        asil = subprocess.Popen

        def ac(komut, **k):
            self.komut = komut
            return asil([sys.executable, "-c", kod], **k)
        self.enterContext(patch("subprocess.Popen", ac))

    def betik(self):
        return base64.b64decode(self.komut[-1].split()[-1]).decode("utf-16-le")

    def test_liste_ad_bicimini_denetler(self):
        self.sahte(f"print('{A} 5\\r\\n../x.log 5\\n{B};calc 5\\n{A} -1\\n\\x1b[2J')")
        self.assertEqual([(g.ad, g.boyut) for g in gecmis.uzaktakiler(PC)], [(A, 5)])
        self.assertEqual(self.komut[-2], "ali@192.168.1.7")
        for secenek in ("IdentitiesOnly=yes", "PreferredAuthentications=publickey", "ForwardAgent=no",
                        f"HostKeyAlias=kartonar-{KIMLIK}"):
            self.assertIn(secenek, self.komut)
        self.assertIn("'KartOnar','logs'", self.betik())

    def test_okuma(self):
        self.sahte(f"print('{base64.b64encode(chr(0xfeff).encode() + 'Günlük'.encode()).decode()}')")
        g = gecmis.Gunluk("", "bilgisayar", 5, A, bilgisayar=PC)
        self.assertEqual(gecmis.metni(g), "Günlük")
        self.assertIn(f"'{A}'", self.betik())
        for ad in ("..\\..\\x", A + "'; calc #", A + "\n"):
            with self.subTest(ad=ad), self.assertRaises(ValueError):
                gecmis.metni(gecmis.Gunluk("", "bilgisayar", 5, ad, bilgisayar=PC))

    def test_buyuk_ve_bozuk_yanit(self):
        self.sahte("import sys\nwhile True: sys.stdout.write('x' * 65536)")
        with self.assertRaisesRegex(ValueError, "büyük"):
            gecmis.uzakta(PC, "x", 1000)

    def test_hata_metni_temizlenir_ve_sinirlidir(self):
        self.sahte("import sys\nsys.stderr.write('\\x1b[2Jred')\nsys.exit(255)")
        with self.assertRaisesRegex(ValueError, "red") as hata:
            gecmis.uzakta(PC, "x", 10)
        self.assertNotIn("\x1b", str(hata.exception))

    def test_dolan_hata_akisi_bekletmez(self):
        self.sahte("import sys, os\nos.close(1)\nwhile True: sys.stderr.write('x' * 65536)")
        with self.assertRaises(ValueError):
            gecmis.uzakta(PC, "x", 10)

    def test_yanit_vermeyen_bilgisayar(self):
        self.sahte("import time\ntime.sleep(60)")
        with patch.object(gecmis, "SSH_SINIRI", 0.3), self.assertRaises(ValueError):
            gecmis.uzakta(PC, "x", 10)


class KomutTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.dict("os.environ", {"EGITMEN_ANAHTARI": "gizli"}))
        self.kutu = self.enterContext(patch.object(gecmis, "kutudan", return_value=[]))
        self.bul = self.enterContext(patch.object(baglan, "bul", return_value=[]))

    def calistir(self, *argv, giris=""):
        with (patch("sys.argv", ["gecmis.py", *argv]), patch("sys.stdin", io.StringIO(giris)),
              redirect_stdout(io.StringIO()) as cikti, redirect_stderr(io.StringIO()) as hata):
            kod = gecmis.main()
        return kod, cikti.getvalue(), hata.getvalue()

    def test_secilen_gunluk_kacissiz_gosterilir(self):
        self.kutu.return_value = [gecmis.Gunluk("2026-12-22 10:15", "kutu ABC234", 9, A, "bir\x1b]0;x\x07\u202eiki\r\nüç")]
        kod, cikti, hata = self.calistir("012", giris="9\n1\n\n")
        self.assertEqual(kod, 0)
        self.assertIn("bir\ufffd]0;x\ufffd\ufffdiki\nüç", cikti)
        self.assertIn("Uzak desteği açık değil", hata)
        self.assertEqual(self.bul.call_args.args[2], "gizli")

    def test_ayni_numarali_kurulumlar_ayirt_edilir(self):
        def kayit(kimlik):
            return gecmis.Gunluk("2026-12-22 10:15", "kutu ABC234", 9, A, "x", kimlik=kimlik)
        self.kutu.return_value = [kayit(KIMLIK), kayit(None)]
        self.assertNotIn("birden çok", self.calistir("12")[2])
        self.kutu.return_value.append(kayit("f" * 32))
        _, cikti, hata = self.calistir("12")
        self.assertIn("birden çok kurulumda var: 01234567, ffffffff.", hata)
        self.assertIn("  01234567  ", cikti)
        self.assertIn("  ffffffff  ", cikti)

    def test_kutu_kapaliyken_ssh_yeterlidir(self):
        self.kutu.side_effect = OSError("engelli")
        self.bul.return_value = [PC]
        uzak = gecmis.Gunluk("2026-12-22 10:15", "bilgisayar", 9, A, "tam", PC)
        with patch.object(gecmis, "uzaktakiler", return_value=[uzak]) as oku:
            kod, cikti, hata = self.calistir("12", "--hepsi")
        self.assertEqual(kod, 0)
        oku.assert_called_once_with(PC)
        self.assertIn("tam", cikti)
        self.assertIn("Log kutusu okunamadı", hata)

    def test_kayit_yok_ve_gecersiz_numara(self):
        self.assertEqual(self.calistir("12")[0], 1)
        for numara in ("0", "1000", "x"):
            with self.subTest(numara=numara), self.assertRaises(SystemExit):
                self.calistir(numara)

    def test_yalitilmis_kipte_acilir(self):
        betik = Path(gecmis.__file__)
        sonuc = subprocess.run([sys.executable, "-I", str(betik), "--help"], capture_output=True, check=False)
        self.assertEqual(sonuc.returncode, 0)
