"""Log kutusu paketinin bütün dillerde ortak örneklerini Python araçlarıyla okur."""
import io
import json
import re
import tempfile
import unittest
from dataclasses import asdict
from pathlib import Path
from unittest.mock import patch

import baglan
import gecmis
from test_indir import indir

ORNEKLER = json.loads((Path(__file__).resolve().parents[1] / "tests/Sozlesme/log-paketi.json").read_text("utf-8"))
KODLAR, TUNELLER = ORNEKLER["kodlar"], ORNEKLER["tuneller"]


class OrtakOrneklerTest(unittest.TestCase):
    def arsivle(self, kod):
        """indir.py kod denetimini listeyi okurken yapar."""
        liste = json.dumps([{"kod": kod, "zaman": "2026-01-01", "bilgisayar": "PC"}]).encode()
        with (tempfile.TemporaryDirectory() as kok, patch.object(indir, "build_opener") as kur,
              patch("sys.stdout", new_callable=io.StringIO)):
            kur.return_value.open.side_effect = [io.BytesIO(liste), io.BytesIO(b"log")]
            indir.indir("https://ornek.test", "gizli", Path(kok))
            return [p.name for p in Path(kok).rglob("*.log")]

    def test_destek_kodlari(self):
        paket = json.dumps(next(o["paket"] for o in ORNEKLER["paketler"] if o["baglan"])).encode()
        for kod in KODLAR["gecerli"]:
            with self.subTest(kod=kod), patch("urllib.request.urlopen", return_value=io.BytesIO(paket)):
                self.assertTrue(baglan.kod_kaydi(kod).tunel)
                self.assertEqual(self.arsivle(kod), [f"PC-{kod}.log"])
        for kod in KODLAR["gecersiz"] + KODLAR["yalnizKutuDuzeltir"]:
            with self.subTest(kod=kod), patch("urllib.request.urlopen") as ac:
                with self.assertRaises(ValueError):
                    baglan.kod_kaydi(kod)
                ac.assert_not_called()
                with self.assertRaises(ValueError):
                    self.arsivle(kod)

    def test_tunel_adresleri(self):
        for tur, gecerli in (("gecerli", True), ("gecersiz", False)):
            for adres in TUNELLER[tur]:
                with self.subTest(adres=adres):
                    self.assertIs(bool(re.fullmatch("https://" + baglan.TUNEL, adres)), gecerli)

    def test_paketler(self):
        for ornek in ORNEKLER["paketler"]:
            with self.subTest(ad=ornek["ad"]):
                if ornek["baglan"] is None:
                    with self.assertRaises(ValueError):
                        baglan.tunel_coz(ornek["paket"])
                else:
                    self.assertEqual(asdict(baglan.tunel_coz(ornek["paket"])), {**ornek["baglan"], "ip": None})

    def test_otomatik_gunluk_gecmiste_oturumlarina_ayrilir(self):
        paket, = [o["paket"] for o in ORNEKLER["paketler"] if o["ad"] == "otomatik günlük"]
        self.assertTrue(gecmis.numaranin(paket, 12))
        # Numarayı listeye koymayan eski kutuda kayıt adından tanınır.
        self.assertTrue(gecmis.numaranin({"bilgisayar": paket["bilgisayar"], "surum": paket["surum"]}, 12))
        gunluk, = gecmis.ayir("K7M2QX", "?", paket["log"], paket["kimlik"])
        self.assertEqual((gunluk.ad, gunluk.metin),
                         ("20261223-100000-000-0123456789abcdef0123456789abcdef.log", "ilk"))


if __name__ == "__main__":
    unittest.main()
