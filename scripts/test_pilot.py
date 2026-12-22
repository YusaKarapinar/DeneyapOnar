"""Tek başına yayımlanan pilot betiğin uygulamayla ortak sözleşmesi."""
import json
import re
import subprocess
import sys
import tempfile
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

    def test_log_url(self):
        url = json.loads(oku("manifest.json"))["logUrl"] + "/log"
        self.assertIn(f"-Uri '{url}'", oku("scripts/tunel-kod.ps1"))
        self.assertIn(f'"{url}/{{kod}}?format=json"', oku("scripts/baglan.py"))

    def test_tunel_paketi(self):
        pilot = oku("scripts/pilot-ssh-ac.ps1")
        paket, = [p for p in json.loads(oku("manifest.json"))["packages"] if p["id"] == "cloudflared"]
        self.assertIn(f"$TunelUrl = '{paket['url']}'", pilot.splitlines())
        self.assertIn(f"$TunelSha = '{paket['sha256']}'", pilot.splitlines())

    def test_pages_paketi(self):
        metin = subprocess.check_output([sys.executable, KOK / "scripts/pilot-paketle.py"], encoding="ascii")
        self.assertNotIn("$PSScriptRoot", metin)
        for ad in ("kapat", "tunel", "yerel"):
            self.assertIn(oku(f"src/Destek/{ad}.ps1"), metin)

    def test_paket_ascii_disi_karakteri_dosya_ve_satirla_reddeder(self):
        with tempfile.TemporaryDirectory() as dizin:
            kok = Path(dizin)
            for ad in ("scripts/pilot-paketle.py", "scripts/pilot-ssh-ac.ps1", "scripts/tunel-kod.ps1",
                       "src/Destek/kapat.ps1", "src/Destek/tunel.ps1", "src/Destek/yerel.ps1"):
                yol = kok / ad
                yol.parent.mkdir(parents=True, exist_ok=True)
                yol.write_bytes((KOK / ad).read_bytes())
            for yol in kok.rglob("*.ps1"):
                with self.subTest(dosya=yol.name):
                    asil = yol.read_bytes()
                    yol.write_bytes("# yorum\n# kararı\n".encode() + asil)
                    sonuc = subprocess.run([sys.executable, kok / "scripts/pilot-paketle.py"], check=False, capture_output=True)
                    yol.write_bytes(asil)
                    self.assertNotEqual(0, sonuc.returncode)
                    self.assertEqual(b"", sonuc.stdout)
                    self.assertIn(f"{yol.name}:2: ASCII disi karakter".encode("ascii"), sonuc.stderr)

    def test_kapatma_adlari(self):
        kurallar_ve_gorevler = {"KartOnar-SSH" + ek for ek in ("", "-Sure", "-Acilis", "-Hazirlik")}
        tunel = {"KartOnar-SSH-Tunel"}
        sure = {"KartOnar-SSH-Destek"}
        for yol, beklenen in (
            ("scripts/pilot-ssh-ac.ps1", kurallar_ve_gorevler | tunel),
            ("src/Core/UzakDestek.cs", tunel | sure),
            ("src/Destek/WindowsSshOrtami.Betikler.cs", kurallar_ve_gorevler),
            ("src/Destek/kapat.ps1", kurallar_ve_gorevler | tunel | sure),
        ):
            self.assertEqual(set(re.findall(r"\bKartOnar-SSH[\w-]*", oku(yol))), beklenen, yol)

    def test_eski_adlar_temizlenir(self):
        # Ad geçişi: eski adlı kurallar ve görevler her kapatma yolunda bilinmeli.
        for yol in ("scripts/pilot-ssh-ac.ps1", "src/Destek/ad-gecisi.ps1", "src/Destek/kapat.ps1"):
            self.assertEqual(set(re.findall(r"\bDeneyapOnar-SSH[\w-]*", oku(yol))),
                             {"DeneyapOnar-SSH" + ek for ek in ("", "-Sure", "-Acilis", "-Hazirlik")}, yol)
