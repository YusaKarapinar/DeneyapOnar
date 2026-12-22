import subprocess
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))

import dagit

ug = dagit.betik("uzak-goruntu")


class UzakGoruntuTest(unittest.TestCase):
    def test_hata_olsa_da_uzak_klasor_silinir(self):
        komutlar = []

        def kos(komut, check):
            komutlar.append(komut)
            if "-File" in komut[-1]:
                raise subprocess.CalledProcessError(1, "ssh")

        with self.assertRaises(subprocess.CalledProcessError):
            ug.al("test-pc", "x.png", kos)
        klasor = komutlar[0][-1].split("Directory ")[1].split()[0]
        self.assertTrue(klasor.startswith("KartOnar-goruntu-"))
        self.assertIn(f"Remove-Item -Recurse -Force {klasor}", komutlar[-1][-1])

    def test_secenek_gibi_hedef_reddedilir(self):
        for hedef in ("", "-oProxyCommand=x", "a b"):
            with self.assertRaises(ValueError):
                ug.al(hedef, "x.png", self.fail)


if __name__ == "__main__":
    unittest.main()
