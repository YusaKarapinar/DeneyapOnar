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
        pencere = oku("src/AnaPencere.cs")
        self.assertRegex(pencere, r"foreach .*[{].*\bguncelle\b.*[}]..Bicim\(b\)")
        uygulama = pencere.split("private void DurumuUygula()", 1)[1].split("\n        }", 1)[0]
        self.assertIn("guncelle.Enabled = ekran.GuncelleEtkin;", uygulama)
        dosyalar = [KOK / "src/Program.cs", *(KOK / "src").glob("AnaPencere*.cs")]
        atamalar = re.findall(r"\bguncelle\.Enabled\s*=(?!=)", "\n".join(map(oku, dosyalar)))
        self.assertEqual(len(atamalar), 1)

        # Kilit kararını Core testleri, WinForms'a yansıtılmasını bu test doğrular.
        for dosya, metot in (
            ("Program", "DestegiDegistir"),
            ("Program", "Calistir"),
            ("AnaPencere.Guncelleme", "Guncelle"),
            ("AnaPencere.Guncelleme", "SurumDenetle"),
            ("AnaPencere.Log", "LogGonder"),
        ):
            with self.subTest(metot=metot):
                kod = oku(f"src/{dosya}.cs").split(f"async Task {metot}(", 1)[1].split("\n        }", 1)[0]
                basla, bitir = ("DenetimeBasla", "DenetimiBitir") if metot == "SurumDenetle" else ("Baslat", "Bitir")
                once, sonra = kod.split("finally", 1)
                self.assertIn("DurumuUygula();", once.split(f"ekran.{basla}(", 1)[1].split("await ", 1)[0])
                self.assertIn("DurumuUygula();", sonra.split(f"ekran.{bitir}(", 1)[1])

    def test_oturum_gunlugu(self):
        kod = oku("src/AnaPencere.Guncelleme.cs")
        self.assertNotIn("log.Ekle(", kod)
        self.assertIn('oturum.Kaydet("Güncelleme denetlenemedi.', kod)
        self.assertIn("oturum.Kaydet(bilgi.Text", kod)

    def test_istek_iptali(self):
        kod = oku("src/WindowsGuncellemeOrtami.cs")
        self.assertIn("iptal.Register(istek.Abort)", kod)
        self.assertIn("when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }", kod)
