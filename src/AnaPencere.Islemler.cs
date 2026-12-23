using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private string destekMesaji;
        private IslemPenceresi baglanti;
        private Label erisim, yerel, destekKodu, kalanSure, uyari;
        private Font kodFontu;
        private PictureBox qr;
        private Button adresKopyala, yenile, sonlandir, tekrar;
        private string gosterilenAdres;

        protected override void WndProc(ref Message m)
        {
            // WM_DEVICECHANGE / DBT_DEVNODES_CHANGED: aynı takma olayındaki bildirimleri birleştir.
            if (m.Msg == 0x219 && m.WParam.ToInt64() == 7 && oturum?.SonTeshis != null)
                ekran.AygitDegisti(DateTime.Now);
            base.WndProc(ref m);
        }

        private static void IdeAc(TeshisSonucu t)
        {
            var profil = WindowsProfil.Bul(_ => { });
            if (profil.Sid != t.Profil.Sid || profil.YoneticiyeDonuldu)
                throw new InvalidOperationException("Öğrenci oturumu doğrulanamadı.");
            var hedef = t.Manifest.Bul("arduino-ide").version;
            var kurulum = new WindowsSistem(t.Manifest, profil).IdeKurulumlari().FirstOrDefault(k => IdeKontrol.Uyumlu(k.Surum, hedef));
            if (kurulum == null) throw new InvalidOperationException("Hedef Arduino IDE sürümü bulunamadı. Yeniden tara.");
            // Yükseltilmiş uygulamanın yetkilerini IDE'ye aktarma.
            dynamic servis = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            servis.Connect();
            dynamic kok = servis.GetFolder(@"\");
            dynamic tanim = servis.NewTask(0);
            tanim.Principal.UserId = profil.Sid;
            tanim.Principal.LogonType = 3;
            tanim.Principal.RunLevel = 0;
            tanim.Settings.DisallowStartIfOnBatteries = false;
            tanim.Settings.StopIfGoingOnBatteries = false;
            tanim.Settings.ExecutionTimeLimit = "PT0S";
            dynamic eylem = tanim.Actions.Create(0);
            eylem.Path = Path.Combine(kurulum.Dizin, "Arduino IDE.exe");
            eylem.WorkingDirectory = kurulum.Dizin;
            string ad = "KartOnar-IDE-" + Guid.NewGuid().ToString("N");
            dynamic gorev = kok.RegisterTaskDefinition(ad, tanim, 2, profil.Sid, null, 3);
            try { gorev.Run(null); }
            finally { kok.DeleteTask(ad, 0); }
        }

        private bool Onay(string metin, string islem, string icerik = null, string icerikAdi = "Sürüm notları",
            bool paylasim = false)
        {
            using (var pencere = new IslemPenceresi(paylasim ? "Günlüğü paylaş" : islem, Font))
            {
                var panel = pencere.Icerik;
                var aciklama = Etiket(metin);
                aciklama.MaximumSize = new Size(Font.Height * 27, 0);
                panel.Controls.Add(aciklama);
                if (icerik != null)
                {
                    var kutu = new TextBox
                    {
                        Multiline = true,
                        ReadOnly = true,
                        BackColor = Color.White,
                        ScrollBars = ScrollBars.Vertical,
                        Width = aciklama.MaximumSize.Width,
                        Height = Font.Height * 8,
                        AccessibleName = icerikAdi,
                        Visible = !paylasim
                    };
                    if (paylasim)
                    {
                        const string goster = "Gönderilecek metni göster";
                        var ayrinti = IslemPenceresi.Dugme(goster);
                        ayrinti.Click += (s, e) =>
                        {
                            if (kutu.TextLength == 0) kutu.Text = icerik;
                            kutu.Visible = !kutu.Visible;
                            ayrinti.Text = kutu.Visible ? "Gönderilecek metni gizle" : goster;
                        };
                        panel.Controls.Add(ayrinti);
                    }
                    else kutu.Text = icerik;
                    panel.Controls.Add(kutu);
                }
                pencere.OnayEkle(islem);
                return pencere.ShowDialog(this) == DialogResult.OK;
            }
        }

        private static Button Kopyalama(string ad, Func<string> oku)
        {
            var dugme = IslemPenceresi.Dugme(ad, true);
            dugme.Click += (s, e) =>
            {
                try { Clipboard.SetText(oku()); dugme.Text = "Kopyalandı"; }
                catch (System.Runtime.InteropServices.ExternalException) { dugme.Text = "Pano meşgul"; }
            };
            return dugme;
        }

        private void BaglantiyiGoster()
        {
            if (baglanti != null) { baglanti.WindowState = FormWindowState.Normal; baglanti.Activate(); return; }
            baglanti = new IslemPenceresi("Uzak destek", Font);
            kalanSure = baglanti.Vurgu("", 13);
            baglanti.Icerik.Controls.Add(kalanSure);
            var satir = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            qr = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, AccessibleName = "Geçici tünel adresi" };
            var panel = IslemPenceresi.Sutun();
            erisim = baglanti.Vurgu("", 13);
            erisim.MaximumSize = new Size(Font.Height * 21, 0);
            yerel = Etiket("");
            yerel.MaximumSize = erisim.MaximumSize;
            adresKopyala = Kopyalama("Adresi kopyala", () => gosterilenAdres);
            tekrar = IslemPenceresi.Dugme("Yeniden dene", true);
            tekrar.Click += async (s, e) => await DestegiDegistir(true, yalnizTunel: true);
            yenile = IslemPenceresi.Dugme("Süreyi yenile");
            sonlandir = IslemPenceresi.Dugme("Desteği kapat");
            yenile.Click += async (s, e) => await DestegiDegistir(true);
            sonlandir.Click += async (s, e) => await DestegiDegistir(false);
            uyari = Etiket("Bu pencereyi kapatsan da uzak destek açık kalır.");
            uyari.MaximumSize = erisim.MaximumSize;
            var font = kodFontu = new Font(FontFamily.GenericMonospace, 20, FontStyle.Bold);
            destekKodu = Etiket("");
            panel.Controls.AddRange(new Control[] { erisim, adresKopyala, destekKodu, yerel, tekrar, yenile, sonlandir, uyari });
            satir.Controls.AddRange(new Control[] { qr, panel });
            baglanti.Icerik.Controls.Add(satir);
            baglanti.DpiChanged += (s, e) =>
            {
                if (gosterilenAdres == null) return;
                gosterilenAdres = null;
                qr.Image?.Dispose();
                qr.Image = null;
                DestekGoster();
            };
            baglanti.FormClosed += (s, e) => { qr.Image?.Dispose(); gosterilenAdres = null; baglanti = null; };
            baglanti.Disposed += (s, e) => font.Dispose();
            DestekGoster();
            DurumuUygula();
            baglanti?.Show(this);
        }

        private void DestekGoster()
        {
            var simdi = DateTime.Now;
            var destek = uzakDestek.Durum;
            bool acik = destek?.Acik == true;
            adres.Text = destek?.Ag.Replace("bilinmiyor", "Bilinmiyor") ?? Environment.MachineName + " • Wi-Fi Bilinmiyor\nIPv4 Bilinmiyor";
            // Metin tek seferde yazılır; satır sayısı arada değişirse bütün pencere her saniye yeniden yerleşir.
            var destekMetni = ekran.DestekDegisiyor ? destekMesaji : destek == null ? "Erişim doğrulanamadı" :
                !acik ? "●  Destek kapalı" : destek.Bitis == null ? "Açık · Süre bilinmiyor" :
                destek.Bitis <= simdi ? "Kapanış bekleniyor" : "●  " + (destek.Bitis.Value - simdi).ToString(@"hh\:mm\:ss") + " kaldı";
            ac.Text = acik ? "Bağlantıyı göster" : "Uzak desteği aç";
            if (acik && uzakDestek.EgitmenBagli) destekMetni += Environment.NewLine + "Eğitmen bağlandı";
            destekBilgi.Text = destekMetni;
            var gorunum = uzakDestek.Gorunum(simdi, ekran.DestekDegisiyor);
            kapat.Visible = gorunum.KapatGorunur;
            if (baglanti == null) return;
            if (ekran.BaglantiKapanabilir && destek?.Acik == false) { baglanti.Close(); return; }
            var url = gorunum.Adres;
            if (url != gosterilenAdres)
            {
                qr.Image?.Dispose();
                qr.Image = url == null ? null : BildirPenceresi.Ciz(QrKod.Kodla(Encoding.UTF8.GetBytes(url)), 300 * baglanti.DeviceDpi / 96);
                gosterilenAdres = url;
                adresKopyala.Text = "Adresi kopyala";
            }
            qr.Visible = adresKopyala.Visible = destekKodu.Visible = url != null;
            destekKodu.Font = gorunum.KodVar ? kodFontu : Font;
            destekKodu.Text = gorunum.KodMetni;
            baglanti.Baslik.Text = ekran.DestekDegisiyor || !acik ? destekBilgi.Text :
                url != null ? "Uzak destek açık" : destek.TunelAdresi == null ?
                "Yalnızca yerel ağdan destek açık" : "Tünel süresi doğrulanamadı";
            kalanSure.Visible = uyari.Visible = acik;
            kalanSure.Text = !acik ? "" : destek.KalanSure(simdi) +
                (uzakDestek.EgitmenBagli ? " · Eğitmen bağlandı" : "");
            tekrar.Visible = !ekran.DestekDegisiyor && destek?.TunelDenenebilir(simdi) == true;
            erisim.Visible = acik && !ekran.DestekDegisiyor;
            erisim.Text = url ?? "Eğitmenin yerel IP adresiyle bağlanabilir.";
            yerel.Text = (atolye.Metin == "" ? "" : atolye.Metin + Environment.NewLine) + adres.Text;
        }
    }
}
