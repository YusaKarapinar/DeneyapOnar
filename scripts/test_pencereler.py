"""Core testlerini tamamlayan WinForms bağlantı denetimleri."""
import unittest
from pathlib import Path

KAYNAK = Path(__file__).resolve().parents[1] / "src"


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
        self.assertIn("uzakDestek.TuneliYenidenDene();", oku("Program"))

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
