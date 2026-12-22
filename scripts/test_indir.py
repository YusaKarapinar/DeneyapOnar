"""Eğitmen arşivi için ağsız testler."""

import importlib.util
import io
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

yol = Path(__file__).resolve().parents[1] / "tools/log-kutusu/indir.py"
spec = importlib.util.spec_from_file_location("indir", yol)
indir = importlib.util.module_from_spec(spec)
spec.loader.exec_module(indir)


class IndirTest(unittest.TestCase):
    def test_numara_ve_kimlik_dosya_adinda_yer_alir(self):
        kok = Path(self.enterContext(tempfile.TemporaryDirectory()))
        liste = [{"kod": kod, "zaman": "2026-01-01", "bilgisayar": "PC", "numara": 12, "kimlik": k}
                 for kod, k in (("ABC234", "a" * 32), ("ABC235", "b" * 32), ("ABC236", "../x"))]
        with patch.object(indir, "build_opener") as kur, patch("sys.stdout", new_callable=io.StringIO):
            kur.return_value.open.side_effect = [io.BytesIO(json.dumps(liste).encode()),
                                                 *(io.BytesIO(b"log") for _ in liste)]
            indir.indir("https://ornek.test", "gizli", kok)
        self.assertEqual(sorted(p.name for p in (kok / "2026-01-01").iterdir()),
                         ["PC12-PC-ABC236.log", "PC12-PC-aaaaaaaa-ABC234.log", "PC12-PC-bbbbbbbb-ABC235.log"])

    def test_liste_ve_log_ayni_anahtari_kullanir(self):
        kok = Path(self.enterContext(tempfile.TemporaryDirectory()))
        with (
            patch.object(indir, "build_opener") as kur,
            patch("sys.stdout", new_callable=io.StringIO) as cikti,
        ):
            ac = kur.return_value.open
            ac.side_effect = [
                io.BytesIO(
                    b'[{"kod":"ABC234","zaman":"2026-01-01","bilgisayar":"PC"}]'
                ),
                io.BytesIO(b"log"),
            ]
            indir.indir("https://ornek.test", "gizli", kok)
        self.assertIsInstance(kur.call_args.args[0], indir.YonlendirmeYok)
        istekler = [c.args[0] for c in ac.call_args_list]
        self.assertEqual(
            [i.selector for i in istekler], ["/liste?tumu=1", "/log/ABC234?indir=1"]
        )
        for istek in istekler:
            self.assertEqual(istek.get_header("Authorization"), "Bearer gizli")
        self.assertNotIn("gizli", cikti.getvalue())
