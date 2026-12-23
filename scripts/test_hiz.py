import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import hiz

GUNLUK = """2026-12-23T13:11:56 PC KartOnar 0.14.1
Süre • Tarama • profil 6 ms, CP210x 900 ms, Atölye kütüphaneleri 2800 ms (hazırlık 27 ms, komut 2773 ms), toplam 3800 ms
2026-12-23T13:12:00 Süre • Açılış, süreç 13:11:56 • pencere 0,3 sn, klasör 0,5 sn, tarama 4,4 sn
2026-12-23T13:26:51 Süre • Tünel programı • internet, 13:26:45 – 13:26:51, 5,6 sn
2026-12-23T13:26:56 Süre • Uzak destek açılışı • onay 2,0 sn, klasör 2,5 sn, yerel ağ 12,5 sn, toplam 13,5 sn
2026-12-23T13:26:56 Süre • Arayüz • 2 takılma, toplam 431 ms, 221 ms (boşta), 210 ms (boşta)
2026-12-23T13:26:57 TCP 22 erişimini yerel ağla sınırla • çıkış 0 • 1200 ms
2026-12-23T13:26:57 powershell.exe • çıkış 0 • 9000 ms
2026-12-23T13:26:57 arduino-cli çıkış 0 • 6400 ms
"""


class HizTest(unittest.TestCase):
    def test_satirlar_okunur(self):
        islemler, takilma = hiz.topla([GUNLUK, GUNLUK.replace("3800", "4200")])
        tarama = islemler["Tarama"]
        self.assertEqual([3.8, 4.2], tarama.toplam)
        # Ayraç içindeki ayrıntı ayrı parça sayılmaz.
        self.assertEqual({"profil", "CP210x", "Atölye kütüphaneleri"}, set(tarama.parca))
        self.assertEqual([5.6, 5.6], islemler["Tünel programı"].parca["internet"])
        self.assertEqual([0.431, 0.431], takilma)
        self.assertEqual({"TCP 22 erişimini yerel ağla sınırla": [1.2, 1.2]}, islemler[hiz.ADIMLAR].parca)

    def test_biriken_sureler_farka_cevrilir_onay_sayilmaz(self):
        destek = hiz.topla([GUNLUK])[0]["Uzak destek açılışı"]
        self.assertAlmostEqual(11.5, destek.toplam[0])
        self.assertEqual(["klasör", "yerel ağ", "kalan"], list(destek.parca))
        self.assertAlmostEqual(10, destek.parca["yerel ağ"][0])
        self.assertAlmostEqual(3.9, hiz.topla([GUNLUK])[0]["Açılış"].parca["tarama"][0])

    def test_rapor_en_uzunu_uste_koyar(self):
        satirlar = list(hiz.rapor(*hiz.topla([GUNLUK])))
        self.assertTrue(satirlar[0].startswith("Uzak destek açılışı · 1 kez · ortanca 11,5 sn"))
        self.assertIn("yerel ağ", satirlar[1])
        self.assertEqual("Pencere takılması · 1 kayıt, toplam 0,4 sn", satirlar[-1])

    def calistir(self, *args):
        cikti, hata = StringIO(), StringIO()
        with patch.object(sys, "argv", ["hiz.py", *args]), redirect_stdout(cikti), redirect_stderr(hata):
            return hiz.main(), cikti.getvalue(), hata.getvalue()

    def test_dosyadan_okur(self):
        with tempfile.TemporaryDirectory() as dizin:
            yol = Path(dizin, "a.log")
            yol.write_text(GUNLUK, "utf-8")
            kod, cikti, _ = self.calistir("--dosya", str(yol))
            self.assertEqual(0, kod)
            self.assertIn("Tarama · 1 kez", cikti)
            yol.write_text("başka satır\n", "utf-8")
            self.assertEqual(1, self.calistir("--dosya", str(yol))[0])

    def test_okunamayan_bilgisayar_digerlerini_durdurmaz(self):
        pc = [SimpleNamespace(numara=n, ad=f"PC-{n}", ip=f"10.0.0.{n}") for n in (1, 2)]

        def oku(b, son):
            if b.numara == 1:
                raise ValueError("Permission denied")
            return GUNLUK
        with patch.object(hiz.baglan, "yerelde_bul", return_value=pc), patch.object(hiz.baglan, "aglar"), \
                patch.object(hiz.baglan, "birlestir", side_effect=lambda yerel, _: yerel), \
                patch.object(hiz, "bilgisayardan", side_effect=oku):
            kod, cikti, hata = self.calistir()
            self.assertEqual(0, kod)
            self.assertIn("Bilgisayar: PC-2\n", cikti)
            self.assertIn("PC-1: eğitmen anahtarı kabul edilmedi", hata)
            self.assertEqual(1, self.calistir("7")[0])


if __name__ == "__main__":
    unittest.main()
