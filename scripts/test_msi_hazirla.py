"""OpenSSH önbelleği için ağsız testler."""
import hashlib
import importlib.util
import io
import os
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

spec = importlib.util.spec_from_file_location("msi", Path(__file__).with_name("msi-hazirla.py"))
msi = importlib.util.module_from_spec(spec)
spec.loader.exec_module(msi)


class MsiTest(unittest.TestCase):
    def setUp(self):
        kok = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.hedef = kok / "OpenSSH.msi"
        self.ortak = kok / "ortak" / self.hedef.name
        self.enterContext(patch.object(msi, "HEDEF", self.hedef))
        self.enterContext(patch.dict(os.environ, DENEYAP_ONBELLEK=str(self.ortak.parent)))
        self.ag = self.enterContext(patch("urllib.request.urlopen", return_value=io.BytesIO(b"msi")))
        self.paket = {"url": "https://example.org/msi", "sha256": hashlib.sha256(b"msi").hexdigest()}

    def test_indir_ve_iki_modda_agsiz_kullan(self):
        msi.hazirla(self.paket, False)
        self.assertEqual(self.ortak.read_bytes(), b"msi")
        for kontrol in (True, False):
            self.hedef.unlink()
            msi.hazirla(self.paket, kontrol)
            self.assertEqual(self.hedef.read_bytes(), b"msi")
        self.ag.assert_called_once()

    def test_eksik_ve_bozuk_onbellek(self):
        self.ortak.parent.mkdir()
        for veri in (None, b"bozuk"):
            if veri:
                self.ortak.write_bytes(veri)
            with self.assertRaises(ValueError):
                msi.hazirla(self.paket, True)
            self.assertFalse(self.hedef.exists())
        self.ag.assert_not_called()
        msi.hazirla(self.paket, False)
        self.assertEqual(self.ortak.read_bytes(), b"msi")

    def test_kontrol_sirasinda_hedef_olusursa_ag_kullanilmaz(self):
        def eszamanli_hazirlik(kaynak, hedef):
            self.hedef.write_bytes(b"msi")
            raise FileNotFoundError(kaynak)

        with patch.object(msi.shutil, "copyfile", side_effect=eszamanli_hazirlik):
            msi.hazirla(self.paket, True)
        self.ag.assert_not_called()
        self.assertEqual(self.hedef.read_bytes(), b"msi")

    def test_bozuk_indirme_yayimlanmaz(self):
        self.ag.return_value = io.BytesIO(b"bozuk")
        with self.assertRaisesRegex(ValueError, "SHA256"):
            msi.hazirla(self.paket, False)
        self.assertFalse(self.hedef.exists())
        self.assertFalse(self.ortak.exists())

    def test_bozuk_hedef_ezilmez(self):
        self.hedef.write_bytes(b"bozuk")
        with self.assertRaisesRegex(ValueError, "SHA256"):
            msi.hazirla(self.paket, False)
        self.ag.assert_not_called()
