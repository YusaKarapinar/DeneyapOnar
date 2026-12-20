"""Tek başına yayımlanan pilot betiğin uygulamayla ortak sözleşmesi."""
import json
import re
import unittest
from pathlib import Path

KOK = Path(__file__).resolve().parents[1]


def oku(yol):
    return (KOK / yol).read_text(encoding="utf-8")


class PilotTest(unittest.TestCase):
    def test_paket_ve_anahtar(self):
        pilot = oku("scripts/pilot-ssh-ac.ps1")
        paket, = [p for p in json.loads(oku("manifest.json"))["packages"] if p["id"] == "Win32-OpenSSH"]
        anahtar = re.search(r'const string Anahtar = "([^"]+)"', oku("src/Core/UzakDestek.cs"))[1]
        for ad, deger in (("MsiUrl", paket["url"]), ("MsiSha", paket["sha256"]), ("AnahtarSatiri", anahtar)):
            self.assertIn(f"${ad} = '{deger}'", pilot.splitlines())

    def test_tunel_paketi(self):
        pilot = oku("scripts/pilot-ssh-ac.ps1")
        paket, = [p for p in json.loads(oku("manifest.json"))["packages"] if p["id"] == "cloudflared"]
        self.assertIn(f"$TunelUrl = '{paket['url']}'", pilot.splitlines())
        self.assertIn(f"$TunelSha = '{paket['sha256']}'", pilot.splitlines())

    def test_pages_paketi(self):
        import subprocess
        import sys

        metin = subprocess.check_output([sys.executable, KOK / "scripts/pilot-paketle.py"], text=True)
        self.assertNotIn("$PSScriptRoot", metin)
        for ad in ("kapat", "tunel"):
            self.assertIn(oku(f"src/Destek/{ad}.ps1"), metin)

    def test_kapatma_adlari(self):
        for yol in ("scripts/pilot-ssh-ac.ps1", "src/Core/UzakDestek.cs", "src/Destek/kapat.ps1"):
            self.assertEqual(set(re.findall(r"\bKartOnar-SSH[\w-]*", oku(yol))),
                             {"KartOnar-SSH" + ek for ek in ("", "-Sure", "-Acilis", "-Hazirlik", "-Tunel")}, yol)

    def test_eski_adlar_temizlenir(self):
        # Ad geçişi: eski adlı kurallar ve görevler her kapatma yolunda bilinmeli.
        for yol in ("scripts/pilot-ssh-ac.ps1", "src/Destek/ad-gecisi.ps1", "src/Destek/kapat.ps1"):
            self.assertEqual(set(re.findall(r"\bDeneyapOnar-SSH[\w-]*", oku(yol))),
                             {"DeneyapOnar-SSH" + ek for ek in ("", "-Sure", "-Acilis", "-Hazirlik")}, yol)
