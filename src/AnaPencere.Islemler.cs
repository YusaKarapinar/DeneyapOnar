using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private DateTime? aygitDegisti;
        private int okumaSirasi;
        private string destekMesaji;
        private Form baglanti;
        private Label erisim, yerel, destekKodu;
        private Font kodFontu;
        private PictureBox qr;
        private Button adresKopyala, yenile, sonlandir;
        private string gosterilenAdres;
        // Kod, gönderildiği tünel adresine bağlıdır; adres değişince veya destek kapanınca silinir.
        private string kodAdresi, tunelKodu;
        private int kodSirasi;
        private bool kodBekleniyor;

        protected override void WndProc(ref Message m)
        {
            // WM_DEVICECHANGE / DBT_DEVNODES_CHANGED: aynı takma olayındaki bildirimleri birleştir.
            if (m.Msg == 0x219 && m.WParam.ToInt64() == 7 && oturum?.SonTeshis != null)
                aygitDegisti = DateTime.Now.AddSeconds(2);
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

        private bool onayAcik;

        private bool Onay(string metin, string islem, string icerik = null)
        {
            using (var pencere = new Form
            {
                Text = islem,
                AutoScaleMode = AutoScaleMode.Dpi,
                Font = Font,
                StartPosition = FormStartPosition.CenterParent,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MaximizeBox = false,
                MinimizeBox = false
            })
            {
                var panel = Sutun();
                var aciklama = Etiket(metin);
                aciklama.MaximumSize = new Size(Font.Height * 27, 0);
                panel.Controls.Add(aciklama);
                if (icerik != null)
                    panel.Controls.Add(new TextBox
                    {
                        Multiline = true,
                        ReadOnly = true,
                        ScrollBars = ScrollBars.Vertical,
                        Width = Font.Height * 27,
                        Height = Font.Height * 9,
                        Text = icerik,
                        AccessibleName = "Gönderilecek içerik"
                    });
                var vazgec = new Button { Text = "Vazgeç", AutoSize = true, DialogResult = DialogResult.Cancel };
                var devam = new Button { Text = islem, AutoSize = true, DialogResult = DialogResult.OK };
                panel.Controls.Add(Serit(vazgec, devam));
                pencere.Controls.Add(panel);
                pencere.AcceptButton = pencere.CancelButton = vazgec;
                pencere.Shown += (s, e) => vazgec.Focus();
                onayAcik = true;
                try { return pencere.ShowDialog(this) == DialogResult.OK; }
                finally { onayAcik = false; }
            }
        }

        private static FlowLayoutPanel Sutun() => new FlowLayoutPanel
        {
            AutoSize = true,
            Padding = new Padding(12),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };

        private static Button Kopyalama(string ad, Func<string> oku)
        {
            var dugme = new Button { Text = ad, AutoSize = true };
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
            baglanti = new Form
            {
                Text = "Uzak destek",
                AutoScaleMode = AutoScaleMode.Dpi,
                Font = Font,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false
            };
            var satir = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            qr = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, AccessibleName = "Geçici tünel adresi" };
            var panel = Sutun();
            erisim = Etiket("");
            erisim.MaximumSize = new Size(Font.Height * 21, 0);
            yerel = Etiket("");
            yerel.MaximumSize = erisim.MaximumSize;
            adresKopyala = Kopyalama("Adresi kopyala", () => gosterilenAdres);
            yenile = new Button { Text = "Süreyi yenile", AutoSize = true };
            sonlandir = new Button { Text = "Desteği kapat", AutoSize = true };
            yenile.Click += async (s, e) => await DestegiDegistir(true);
            sonlandir.Click += async (s, e) => await DestegiDegistir(false);
            var uyari = Etiket("Bu pencereyi kapatsan da uzak destek açık kalır.");
            uyari.MaximumSize = erisim.MaximumSize;
            var font = kodFontu = new Font(FontFamily.GenericMonospace, 20, FontStyle.Bold);
            destekKodu = Etiket("");
            destekKodu.MaximumSize = erisim.MaximumSize;
            panel.Controls.AddRange(new Control[] { erisim, adresKopyala, destekKodu, yerel, yenile, sonlandir, uyari });
            satir.Controls.AddRange(new Control[] { qr, panel });
            baglanti.Controls.Add(satir);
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
            baglanti?.Show(this);
        }

        private void DestekGoster()
        {
            var simdi = DateTime.Now;
            bool acik = destek?.Acik == true;
            adres.Text = destek?.Ag.Replace("bilinmiyor", "Bilinmiyor") ?? Environment.MachineName + " • Wi-Fi Bilinmiyor\nIPv4 Bilinmiyor";
            destekBilgi.Text = destekIslem ? destekMesaji : destek == null ? "Erişim doğrulanamadı" :
                !acik ? "●  Destek kapalı" : destek.Bitis == null ? "Açık · Süre bilinmiyor" :
                destek.Bitis <= simdi ? "Kapanış bekleniyor" : "●  " + (destek.Bitis.Value - simdi).ToString(@"hh\:mm\:ss") + " kaldı";
            ac.Text = acik ? "Bağlantıyı göster" : "Uzak desteği aç";
            kapat.Visible = destekIslem || destek?.Acik != false;
            if (baglanti == null) return;
            if (!onayAcik && !destekIslem && destek?.Acik == false) { baglanti.Close(); return; }
            var url = !destekIslem && destek?.Bitis > simdi ? destek.TunelAdresi : null;
            if (url != gosterilenAdres)
            {
                qr.Image?.Dispose();
                qr.Image = url == null ? null : BildirPenceresi.Ciz(QrKod.Kodla(Encoding.UTF8.GetBytes(url)), 300 * baglanti.DeviceDpi / 96);
                gosterilenAdres = url;
                adresKopyala.Text = "Adresi kopyala";
            }
            qr.Visible = adresKopyala.Visible = destekKodu.Visible = url != null;
            bool kodVar = tunelKodu != null && kodAdresi == url;
            destekKodu.Font = kodVar ? kodFontu : Font;
            destekKodu.Text = kodVar ? "Destek kodu: " + tunelKodu :
                kodBekleniyor && kodAdresi == url ? "Destek kodu alınıyor…" : "Kod alınamadı, adresi kullan.";
            erisim.Text = destekIslem || !acik ? destekBilgi.Text : url ??
                (destek.TunelAdresi == null ? "Yalnızca yerel ağdan destek açık" : "Tünel süresi doğrulanamadı");
            yerel.Text = adres.Text + Environment.NewLine + destekBilgi.Text;
            yenile.Enabled = sonlandir.Enabled = !destekIslem && dur == null && !gonderiliyor;
        }

        /// <summary>Tünel adresi değişince kaydı bir kez gönderir; her durum okumasında yeniden göndermez.</summary>
        private void TunelKoduGuncelle()
        {
            var url = destek?.Acik == true ? destek.TunelAdresi : null;
            if (url == kodAdresi) return;
            kodAdresi = url;
            tunelKodu = null;
            int sira = ++kodSirasi;
            kodBekleniyor = url != null;
            // Başarısız deneme de adresi tüketir; sınıfın ortak IP kotası boşa harcanmaz.
            if (url != null) _ = TunelKoduAl(url, sira);
        }

        private async Task TunelKoduAl(string url, int sira)
        {
            string kod = null;
            try
            {
                kod = await Task.Run(() => TunelKaydi.KodAl(new HttpLogAktarici(Manifest.Oku().logUrl),
                    TunelKaydi.Olustur(Environment.MachineName, url, WindowsIdentity.GetCurrent().Name)));
                oturum.Kaydet(GunlukSatiri.DestekKodu(kod));
            }
            catch (Exception hata) { oturum.Kaydet(GunlukSatiri.DestekKoduYok(TunelKaydi.Neden(hata))); }
            if (IsDisposed || sira != kodSirasi) return;
            tunelKodu = kod;
            kodBekleniyor = false;
            DestekGoster();
        }
    }
}
