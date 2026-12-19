"""WinForms, Windows ağ katmanı ve yayın iş akışının bağlantılarını denetler."""
import re
import unittest
from pathlib import Path

KOK = Path(__file__).resolve().parents[1]


def oku(yol):
    return (KOK / yol).read_text(encoding="utf-8")


class GuncellemeTest(unittest.TestCase):
    def test_elle_yayin_etiketi(self):
        desen = re.search(r'"\$TAG" =~ (\S+) ', oku(".github/workflows/release.yml"))[1]
        for etiket in ("v0.2.0", "v0.2.0-rc.1", "v1.0.0-beta-2"):
            self.assertRegex(etiket, desen)
        for etiket in ("v0.1", "pilot-1", "v1.0.0-", "v1.0.0-a..b", "v1.0.0-rc/1"):
            self.assertNotRegex(etiket, desen)

    def test_dugme_bicimi_ve_islem_kilidi(self):
        self.assertRegex(oku("src/AnaPencere.cs"), r"foreach .*[{].*\bguncelle\b.*[}]..Bicim\(b\)")
        program = oku("src/Program.cs")
        for durum in ("false", "true"):
            self.assertEqual(program.count(f"guncelle.Enabled = {durum};"), 2)

    def test_oturum_gunlugu(self):
        kod = oku("src/AnaPencere.Guncelleme.cs")
        self.assertNotIn("log.Ekle(", kod)
        self.assertIn('oturum.Kaydet("Güncelleme denetlenemedi.', kod)
        self.assertIn("oturum.Kaydet(bilgi.Text", kod)

    def test_istek_iptali(self):
        kod = oku("src/WindowsGuncellemeOrtami.cs")
        self.assertIn("iptal.Register(istek.Abort)", kod)
        self.assertIn("when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }", kod)
