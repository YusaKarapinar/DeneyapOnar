"""Core testlerini tamamlayan WinForms bağlantı denetimleri."""
import re
import subprocess
import unittest
from pathlib import Path

KOK = Path(__file__).resolve().parents[1]
KAYNAK = KOK / "src"


def parlaklik(renk):
    kanallar = [k / 255 for k in renk]
    r, g, b = (k / 12.92 if k <= 0.04045 else ((k + 0.055) / 1.055) ** 2.4 for k in kanallar)
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def kontrast(a, b):
    acik, koyu = sorted((parlaklik(a), parlaklik(b)), reverse=True)
    return (acik + 0.05) / (koyu + 0.05)


def oku(ad):
    return (KAYNAK / (ad + ".cs")).read_text(encoding="utf-8")


class PencereTest(unittest.TestCase):
    def test_ortak_bicim(self):
        sablon = oku("IslemPenceresi")
        self.assertIn("BackColor = Color.White", sablon)
        self.assertIn("Baslik = Vurgu(ad, 17)", sablon)
        self.assertIn("AnaPencere.Bicim(dugme, ana)", sablon)
        self.assertIn("BildirPenceresi : IslemPenceresi", oku("Bildir"))
        self.assertIn('new IslemPenceresi("Paylaşım bilgileri"', oku("AnaPencere.Log"))
        self.assertIn('new IslemPenceresi("Uzak destek"', oku("AnaPencere.Islemler"))
        paylasim = oku("AnaPencere.Log").split("private void KodGoster()", 1)[1]
        for kod in (oku("Bildir"), paylasim, oku("AnaPencere.Islemler")):
            self.assertNotIn("new Button", kod)

    def test_riskli_onaylar(self):
        sablon = oku("IslemPenceresi")
        self.assertIn('vazgec = Dugme("Vazgeç", sonuc: DialogResult.Cancel)', sablon)
        self.assertIn("AcceptButton = CancelButton = vazgec", sablon)
        self.assertIn("vazgec.Focus()", sablon)
        self.assertIn("pencere.OnayEkle(islem)", oku("AnaPencere.Islemler"))
        self.assertIn("() => Onay(", oku("AnaPencere.Guncelleme"))
        program = oku("Program")
        self.assertNotIn("MessageBoxButtons.YesNo", program)
        self.assertIn("Onay(mesaj,", program)
        self.assertIn("profil != null && Onay(", program)
        self.assertIn("Onay(baslat ?", program)

    def test_paylasim_ayrintisi(self):
        log = oku("AnaPencere.Log")
        self.assertIn("Onay(onizleme.Ozet(", log)
        self.assertIn('onizleme.Icerik, "Gönderilecek metin", paylasim: true', log)
        kod = oku("AnaPencere.Islemler")
        self.assertIn("Visible = !paylasim", kod)
        self.assertIn("Gönderilecek metni göster", kod)
        self.assertIn("Gönderilecek metni gizle", kod)
        tiklama = kod.split("ayrinti.Click +=", 1)[1].split("};", 1)[0]
        self.assertIn("kutu.Text = icerik", tiklama)
        self.assertIn("kutu.Visible = !kutu.Visible", tiklama)

    def test_destek_baglantisi(self):
        kod = oku("AnaPencere.Islemler")
        self.assertLess(kod.index("Controls.Add(kalanSure)"), kod.index("Controls.Add(satir)"))
        self.assertIn("baglanti.Baslik.Text =", kod)
        self.assertIn("destek.KalanSure(simdi)", kod)
        self.assertIn("qr.Visible = adresKopyala.Visible = destekKodu.Visible = url != null", kod)
        self.assertIn("erisim.Text = url ??", kod)
        self.assertIn("yerel IP adresiyle bağlanabilir", kod)
        self.assertIn("destek?.TunelDenenebilir(simdi)", kod)
        self.assertIn("tekrar.Click += async (s, e) => await DestegiDegistir(true, yalnizTunel: true)", kod)
        self.assertIn("uzakDestek.TuneliYenidenDene(sure.Isaretle);", oku("Program"))

    def test_gunluk_paneli(self):
        panel = oku("AnaPencere.GunlukPaneli")
        self.assertIn('Text = "Özet"', panel)
        self.assertIn('Text = "Teknik detay"', panel)
        self.assertIn('Text = "Geçmiş"', panel)
        self.assertIn("TeknikGunluk.Ayristir(", panel)
        self.assertIn("OturumGecmisi.Listele(", panel)
        self.assertIn("Tam metni göster", panel)
        self.assertIn("Teknik detayını aç", panel)
        self.assertIn("GunlukPaneliniKur(panel)", oku("AnaPencere"))

    def test_destek_metni_tek_seferde_yazilir(self):
        # İki kez yazılırsa satır sayısı değişir ve pencere her saniye baştan yerleşir.
        kod = oku("AnaPencere.Islemler")
        goster = kod[kod.index("private void DestekGoster()"):]
        self.assertEqual(len(re.findall(r"destekBilgi\.Text \+?= ", goster)), 1)

    def test_otomatik_gonderim(self):
        panel = oku("AnaPencere.GunlukPaneli")
        self.assertIn("otomatikBilgi.Text = otomatik.Bilgi;", panel)
        self.assertIn("panel.Controls.Add(otomatikBilgi);", panel)
        # İstek pencere kapandıktan sonra başlar ve süresi sınırlıdır.
        self.assertRegex(oku("Program"), r"Application\.Run\(pencere\);\s+pencere\.KapanistaGonder\(\);")
        self.assertIn(".Wait(KapanisSiniri)", oku("AnaPencere.Otomatik"))
        self.assertNotIn("OtomatikGonderim", oku("Konsol"))

    def test_ust_cubuk_kontrasti(self):
        kod = oku("AnaPencere")
        rgb = r"Color\.FromArgb\((\d+), (\d+), (\d+)\)"
        mavi = tuple(map(int, re.search(r"Color Mavi = " + rgb, kod).groups()))
        self.assertIn("ac.ForeColor = kapat.ForeColor = Mavi;", kod)
        for ozellik in ("BackColor", "FlatAppearance.MouseOverBackColor", "FlatAppearance.MouseDownBackColor"):
            with self.subTest(ozellik):
                zemin = re.search(rf"ac\.{ozellik} = kapat\.{ozellik} = {rgb};", kod)
                self.assertIsNotNone(zemin)
                self.assertGreaterEqual(kontrast(mavi, tuple(map(int, zemin.groups()))), 4.5)

    def test_cizim_durdurma_gorunurlukle_korunur(self):
        # WM_SETREDRAW açılınca Windows gizli denetime de WS_VISIBLE ekler.
        for yol in KAYNAK.rglob("*.cs"):
            kod = yol.read_text(encoding="utf-8")
            for cagri in re.finditer(r"SendMessage\((\w+)\.Handle, WM_SETREDRAW", kod):
                with self.subTest(yol.name, konum=cagri.start()):
                    self.assertRegex(kod[:cagri.start()], r"if \(gorunur\)\s*\{?\s*$")
                    self.assertIn(f"bool gorunur = {cagri[1]}.Visible;", kod)

    def test_uygulama_simgesi(self):
        proje = (KAYNAK / "KartOnar.csproj").read_text(encoding="utf-8")
        simge = re.search("<ApplicationIcon>(.+)</ApplicationIcon>", proje)
        self.assertTrue((KAYNAK / simge[1]).is_file())
        for yol in KAYNAK.rglob("*.cs"):
            kod = yol.read_text(encoding="utf-8")
            if re.search(r"class \w+ : Form\b", kod):
                with self.subTest(yol.name):
                    self.assertRegex(kod, r"\bIcon = (AnaPencere\.)?UygulamaSimgesi;")

    def test_powershell_betiklerinde_bom_yok(self):
        # Henüz eklenmemiş betikler de denetlenir; BOM, irm | iex çalıştırmayı bozar.
        liste = subprocess.run(["git", "ls-files", "-z", "-co", "--exclude-standard", "*.ps1"],
                               cwd=KOK, capture_output=True, check=True).stdout.decode("utf-8")
        yollar = [KOK / ad for ad in liste.split("\0") if ad]
        self.assertTrue(yollar)
        for yol in filter(Path.is_file, yollar):
            with self.subTest(yol.name):
                self.assertFalse(yol.read_bytes().startswith(b"\xef\xbb\xbf"))
