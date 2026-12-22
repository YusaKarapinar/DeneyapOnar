"""Log kutusu deneme betiği için ağsız testler."""
import importlib
import io
import json
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from urllib.error import HTTPError

KLASOR = str(Path(__file__).resolve().parents[1] / "tools/log-kutusu")
with patch.object(sys, "path", [KLASOR, *sys.path]):
    duman = importlib.import_module("duman")


class DumanTest(unittest.TestCase):
    def calistir(self, eksik=(), anahtarsiz=401):
        kayit = {"kod": "ABC234", "zaman": "2026-01-01", "bilgisayar": "DUMAN", "numara": 999, "kimlik": "0" * 32}
        liste = [{**kayit, "kod": "ABC235", "bilgisayar": "OGRENCI"},
                 {k: v for k, v in kayit.items() if k not in eksik}]
        istenen = []

        def ac(istek, timeout):
            istenen.append(istek.selector)
            if istek.selector == "/liste" and anahtarsiz:
                raise HTTPError(istek.full_url, anahtarsiz, "", {}, io.BytesIO())
            veri = {"/log": {"kod": "ABC234"}, "/log/ABC234?format=json": duman.PAKET}.get(istek.selector, liste)
            if istek.selector.endswith("?indir=1"):
                return io.BytesIO(duman.PAKET["log"].encode())
            return io.BytesIO(json.dumps(veri).encode())
        with (patch.object(duman, "build_opener") as a, patch.object(duman.indir, "build_opener") as b,
              patch("sys.stdout", new_callable=io.StringIO) as cikti):
            a.return_value.open = b.return_value.open = ac
            duman.dene("https://ornek.test/", "gizli", self.fail)
        self.assertNotIn("gizli", cikti.getvalue())
        return istenen

    def test_yalniz_kendi_kaydini_indirir(self):
        istenen = self.calistir()
        self.assertIn("/log/ABC234?indir=1", istenen)
        self.assertFalse([y for y in istenen if "ABC235" in y])

    def test_bozuk_yayin_yakalanir(self):
        for ayar in ({"eksik": ("numara",)}, {"anahtarsiz": None}):
            with self.subTest(ayar=ayar), self.assertRaises(ValueError):
                self.calistir(**ayar)
        with self.assertRaises(HTTPError):
            self.calistir(anahtarsiz=403)


if __name__ == "__main__":
    unittest.main()
