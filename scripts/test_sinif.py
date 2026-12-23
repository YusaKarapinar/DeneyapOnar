import base64
import io
import ipaddress
import json
import re
import subprocess
import sys
import time
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest.mock import patch

import baglan
import gecmis
import sinif

GOLDEN = Path(__file__).resolve().parent.parent / "tests/Sozlesme/golden"


def pc(numara, son, ad=None):
    return baglan.Bilgisayar(numara, ad or f"PC-{son}", "ali", f"{son:032x}", 1, ip=f"192.168.1.{son}")


def satir(kimlik, durum="Tamam", mesaj=""):
    return {"id": kimlik, "durum": durum, "mesaj": mesaj}


def yanit(*satirlar, surum="0.14.1"):
    return "\r\n".join(base64.b64encode(m.encode()).decode() for m in (surum, json.dumps(satirlar))) + "\r\n"


SAGLAM = yanit(satir("CH340"), satir("sistem", "Bilgi"))


class SinifTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.object(baglan, "aglar", return_value=[]))
        self.bul = self.enterContext(patch.object(baglan, "yerelde_bul", return_value=[]))

    def calistir(self, yanitlar, *argv):
        """yanitlar: bilgisayar -> yanıt metni veya hata."""
        self.bul.return_value = list(yanitlar)

        def uzakta(b, *_):
            if isinstance(yanitlar[b], Exception):
                raise yanitlar[b]
            return yanitlar[b]
        with (patch.object(gecmis, "uzakta", uzakta), patch("sys.argv", ["sinif.py", *argv]),
              redirect_stdout(io.StringIO()) as cikti, redirect_stderr(io.StringIO()) as hata):
            kod = sinif.main()
        return kod, cikti.getvalue().splitlines(), hata.getvalue()

    def test_sinif_ozeti(self):
        kod, cikti, hata = self.calistir({
            pc(13, 8): gecmis.YanitYok("Süre doldu."),
            pc(12, 7): yanit(satir("arduino-ide", "Hata"), satir("CH340", "Uyari"), satir("disk")),
            pc(3, 3): SAGLAM,
            pc(14, 9): ValueError("ssh: connect to host 192.168.1.9 port 22: Connection timed out"),
            pc(15, 10): "YOK\r\n"})
        self.assertEqual(kod, 1)
        self.assertEqual(cikti, [
            "",
            "  ✓ 1 sağlam   ✗ 1 sorunlu   ? 2 yanıt vermedi   ! 1 bakılamadı",
            "",
            "    No   Bilgisayar   Sürüm    Durum",
            "    " + "─" * 40,
            "  ✓ 3    PC-3         0.14.1   sağlam",
            "  ✗ 12   PC-7         0.14.1   sorunlu",
            "         └ Arduino IDE, CH340 (uyarı)",
            "  ? 13   PC-8         -        yanıt vermedi",
            "  ? 14   PC-9         -        yanıt vermedi",
            "  ! 15   PC-10        -        bakılamadı",
            "         └ KartOnar bu bilgisayarda kurulu değil.",
            "",
            "  Uzak desteği kapalı bilgisayarlar görünmez."])
        self.assertNotIn("\x1b", hata)
        self.assertIn("5/5", hata)

    def test_hepsi_saglam(self):
        kod, cikti, _ = self.calistir({pc(3, 3): SAGLAM})
        self.assertEqual((kod, cikti[1]), (0, "  ✓ 1 sağlam"))

    def test_numarasiz_ve_ayni_numara(self):
        _, cikti, hata = self.calistir({pc(12, 7): SAGLAM, pc(12, 8): SAGLAM, pc(None, 9): SAGLAM, pc(3, 3): SAGLAM})
        self.assertEqual(cikti[-2], "  Numarası olmayan: PC-9 (192.168.1.9)")
        self.assertIn("12 numarası birden çok bilgisayarda var: PC-7 (00000000), PC-8 (00000000).", hata)

    def test_bilgisayar_yok(self):
        kod, cikti, hata = self.calistir({}, "--ag", "10.0.0.0/24")
        self.assertEqual((kod, cikti), (1, []))
        self.assertIn("kapalı bilgisayarlar görünmez", hata)
        self.assertEqual(self.bul.call_args.args[0], [ipaddress.ip_network("10.0.0.0/24")])

    def test_yanit_vermeyen_digerlerini_bekletmez(self):
        biten = []

        def uzakta(b, *_):
            if b.numara == 1:
                son = time.monotonic() + 5
                while len(biten) < 20 and time.monotonic() < son:
                    time.sleep(0.01)
                self.assertEqual(len(biten), 20)
                raise gecmis.YanitYok
            biten.append(b)
            return SAGLAM
        with patch.object(gecmis, "uzakta", uzakta):
            sonuc = sinif.hepsini_denetle([pc(n, n) for n in range(1, 22)], lambda _: None)
        self.assertEqual([s.bilgisayar.numara for s in sonuc], list(range(1, 22)))
        self.assertEqual(sonuc[0].durum, "yanıt vermedi")

    def test_takili_olmayan_kart_sorun_degil(self):
        # Mesajı uygulama yazar; sözleşme dosyası değişirse bu test de kırılır.
        satirlar = [satir(*s.split(" | ", 2)) for s in
                    (GOLDEN / "port-hata.txt").read_text(encoding="utf-8").splitlines() if " | " in s]
        self.assertEqual(sinif.coz(yanit(*satirlar)), ("0.14.1", []))
        self.assertEqual(sinif.coz(yanit(satir("port", "Hata", "Olası eşleşmeler: Takılı")))[1], ["COM portu"])

    def test_gecersiz_yanit_saglam_sayilmaz(self):
        for metin in ("", "x", SAGLAM + "ek", yanit(), yanit(satir("a\x1b[2J")), yanit(satir("a", "Yeni")),
                      yanit("a"), yanit(satir("a"), surum="\x1b[2J"), yanit({"id": "a"}),
                      yanit(*[satir("a", "Hata")] * 41), base64.b64encode(b"1").decode() + "\n"
                      + base64.b64encode(b"[" * 100000).decode()):
            with self.subTest(metin=metin), patch.object(gecmis, "uzakta", return_value=metin):
                self.assertEqual(sinif.denetle(pc(1, 1)).durum, "bakılamadı")

    def test_ssh_hatasi_yapilacak_isi_soyler(self):
        for metin, numara, beklenen in (
                ("Host key verification failed.", 12, "şunu yazın: baglan 12"),
                ("Host key verification failed.", None, "elle bağlanın"),
                ("REMOTE HOST IDENTIFICATION HAS CHANGED!\nHost key verification failed.", 12, "taklit olabilir"),
                ("ali@x: Permission denied (publickey).", 12, "anahtar parolanızı yazın")):
            with self.subTest(metin=metin, numara=numara):
                self.assertIn(beklenen, sinif.neden(pc(numara, 7), metin))

    def test_baglanti_soru_sormaz_ve_anahtar_denetimini_korur(self):
        asil = subprocess.Popen

        def ac(komut, **k):
            self.komut = komut
            return asil([sys.executable, "-c", f"print({SAGLAM!r})"], **k)
        with patch("subprocess.Popen", ac):
            self.assertEqual(sinif.denetle(pc(7, 7)).durum, "sağlam")
        for secenek in ("BatchMode=yes", f"HostKeyAlias=kartonar-{7:032x}", *baglan.GUVENLI):
            self.assertIn(secenek, self.komut)
        self.assertNotIn("StrictHostKeyChecking", " ".join(self.komut))
        betik = base64.b64decode(self.komut[-1].split()[-1]).decode("utf-16-le")
        self.assertIn("'--teshis --json'", betik)
        # Komut yalnız okur; uygulama başka bir işlemle çağrılmaz.
        self.assertEqual(re.findall(r"=Calistir '(.*)'", betik), ["--surum", "--teshis --json"])
        self.assertEqual(betik.count("Calistir"), 3)

    def test_uzakta_suren_teshis(self):
        with patch.object(gecmis, "uzakta", return_value="SURE\r\n"):
            self.assertEqual(sinif.denetle(pc(1, 1)).durum, "yanıt vermedi")

    def test_iptal_siradakini_baslatmaz(self):
        baslayan = []

        def denetle(b):
            baslayan.append(b)
            time.sleep(0.05)
            return sinif.Sonuc(b, "sağlam")

        def kes(_):
            raise KeyboardInterrupt
        with (patch.object(sinif, "denetle", denetle), patch.object(sinif, "AYNI_ANDA", 1),
              self.assertRaises(KeyboardInterrupt)):
            sinif.hepsini_denetle([pc(n, n) for n in range(1, 20)], kes)
        self.assertLess(len(baslayan), 4)

    def test_ayni_kimlik_uyarisi(self):
        bir = pc(3, 3)
        _, _, hata = self.calistir({bir: SAGLAM, baglan.replace(bir, ip="192.168.1.99"): SAGLAM})
        self.assertIn("taklit olabilir", hata)

    def test_sure_asimi_ayirt_edilir(self):
        asil = subprocess.Popen
        with (patch("subprocess.Popen", lambda _, **k: asil([sys.executable, "-c", "import time; time.sleep(60)"], **k)),
              patch.object(sinif, "SSH_SURESI", 0.3)):
            self.assertEqual(sinif.denetle(pc(1, 1)).durum, "yanıt vermedi")


if __name__ == "__main__":
    unittest.main()
