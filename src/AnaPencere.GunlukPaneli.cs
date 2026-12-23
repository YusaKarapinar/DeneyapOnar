using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private enum GunlukSekmesi { Ozet, Teknik, Gecmis }

        private static readonly Color AyiriciRenk = Color.FromArgb(230, 237, 246);
        private static readonly Color DetayZemin = Color.FromArgb(246, 248, 251);
        private static readonly Color EtiketRenk = Color.FromArgb(54, 80, 111);

        private GunlukSekmesi aktifSekme = GunlukSekmesi.Ozet;
        private readonly Button sekmeOzet = new Button { Text = "Özet", AutoSize = true };
        private readonly Button sekmeTeknik = new Button { Text = "Teknik detay", AutoSize = true };
        private readonly Button sekmeGecmis = new Button { Text = "Geçmiş", AutoSize = true };

        private readonly Panel teknikKapsayici = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Visible = false };
        private readonly FlowLayoutPanel teknikListe = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White
        };

        private readonly Panel gecmisKapsayici = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
        private readonly Panel gecmisListeAlani = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        private readonly FlowLayoutPanel gecmisListe = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White
        };

        private readonly Panel gecmisDetayAlani = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
        private readonly RichTextBox gecmisOzetKutusu = GunlukKutusu("Geçmiş oturum özeti");
        private readonly Panel gecmisTeknikAlani = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Visible = false };
        private readonly FlowLayoutPanel gecmisTeknikListe = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White
        };
        private readonly Label gecmisBaslik = Etiket("");
        private readonly Button gecmisGeri = new Button { Text = "‹ Geri", AutoSize = true };
        private readonly Button gecmisMod = new Button { Text = "Teknik detayını aç", AutoSize = true };
        private readonly Button gecmisKopyala = new Button { Text = "Kopyala", AutoSize = true };

        private readonly Dictionary<string, bool> acikAdimlar = new Dictionary<string, bool>();
        private readonly Dictionary<string, bool> gecmisAcikAdimlar = new Dictionary<string, bool>();
        private Font monoFont;
        private Font etiketFont;
        private int sonTeknikUzunluk = -1;
        private IReadOnlyList<TeknikAdim> gosterilenAdimlar = Array.Empty<TeknikAdim>();
        private string seciliGecmisHam;
        private bool gecmisTeknikModu;
        private Control gunlukEylemler;

        private void GunlukPaneliniKur(Control panel)
        {
            monoFont = new Font("Consolas", Math.Max(8.5f, Font.Size - 0.5f), FontStyle.Regular);
            etiketFont = Yazi(Math.Max(8f, Font.Size - 1.5f), FontStyle.Bold);
            yazilar.Add(monoFont);

            var eylemler = Serit(gonder, kopyala, iptal);
            gunlukEylemler = eylemler;
            Bicim(paylasim);
            paylasim.Dock = DockStyle.Bottom;
            paylasim.Click += (s, e) => KodGoster();
            gonder.Anchor = AnchorStyles.Left;
            eylemler.Dock = DockStyle.Bottom;
            geriBildirim.Dock = DockStyle.Bottom;
            geriBildirim.TextChanged += (s, e) => geriBildirim.Visible = geriBildirim.Text.Length != 0;
            geriBildirim.Visible = false;
            etkinAdim.Dock = DockStyle.Top;
            etkinAdim.Visible = false;
            iptal.Visible = false;
            iptal.EnabledChanged += (s, e) => iptal.Visible = iptal.Enabled;
            bilgi.UseMnemonic = false;
            bilgi.Font = Yazi(Font.Size);
            bilgi.ForeColor = Mavi;
            bilgi.BackColor = Color.FromArgb(237, 245, 255);
            bilgi.Padding = new Padding(10, 8, 10, 8);
            bilgi.Dock = DockStyle.Top;
            panel.ClientSizeChanged += (s, e) =>
            {
                otomatikBilgi.MaximumSize = bilgi.MaximumSize = new Size(Math.Max(1, panel.ClientSize.Width - panel.Padding.Horizontal), 0);
                GenislikUygula(teknikKapsayici, teknikListe);
                GenislikUygula(gecmisListeAlani, gecmisListe);
                GenislikUygula(gecmisTeknikAlani, gecmisTeknikListe);
            };
            otomatikBilgi.Text = otomatik.Bilgi;
            otomatikBilgi.Dock = DockStyle.Bottom;
            otomatikBilgi.Padding = new Padding(6, 4, 6, 8);
            ilerleme.Dock = DockStyle.Top;
            ilerleme.Height = 7;

            var sekmeler = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0)
            };
            foreach (var s in new[] { sekmeOzet, sekmeTeknik, sekmeGecmis })
            {
                Bicim(s);
                s.Margin = new Padding(2, 0, 2, 0);
                sekmeler.Controls.Add(s);
            }
            sekmeOzet.Click += (s, e) => SekmeSec(GunlukSekmesi.Ozet);
            sekmeTeknik.Click += (s, e) => SekmeSec(GunlukSekmesi.Teknik);
            sekmeGecmis.Click += (s, e) => SekmeSec(GunlukSekmesi.Gecmis);

            teknikKapsayici.Controls.Add(teknikListe);
            teknikKapsayici.ClientSizeChanged += (s, e) => GenislikUygula(teknikKapsayici, teknikListe);

            gecmisListeAlani.Controls.Add(gecmisListe);
            gecmisListeAlani.ClientSizeChanged += (s, e) => GenislikUygula(gecmisListeAlani, gecmisListe);

            var gecmisDipnot = Etiket("Bu bilgisayarın son 90 günü (en çok 50 MB).");
            gecmisDipnot.Dock = DockStyle.Bottom;
            gecmisDipnot.Padding = new Padding(6, 8, 6, 8);

            Bicim(gecmisGeri);
            Bicim(gecmisMod);
            Bicim(gecmisKopyala);
            gecmisGeri.Anchor = AnchorStyles.Left;
            gecmisGeri.Click += (s, e) =>
            {
                gecmisDetayAlani.Visible = false;
                gecmisListeAlani.Visible = true;
            };
            gecmisMod.Click += (s, e) =>
            {
                gecmisTeknikModu = !gecmisTeknikModu;
                gecmisTeknikAlani.Visible = gecmisTeknikModu;
                gecmisOzetKutusu.Visible = !gecmisTeknikModu;
                gecmisMod.Text = gecmisTeknikModu ? "Özete dön" : "Teknik detayını aç";
                if (gecmisTeknikModu) GenislikUygula(gecmisTeknikAlani, gecmisTeknikListe);
            };
            gecmisKopyala.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(seciliGecmisHam)) return;
                try { Clipboard.SetText(seciliGecmisHam); gecmisKopyala.Text = "Kopyalandı"; }
                catch (System.Runtime.InteropServices.ExternalException) { }
            };
            var gecmisUst = Serit(gecmisGeri, gecmisBaslik);
            var gecmisAlt = Serit(gecmisMod, gecmisKopyala);
            gecmisAlt.Dock = DockStyle.Bottom;
            gecmisTeknikAlani.Controls.Add(gecmisTeknikListe);
            gecmisTeknikAlani.ClientSizeChanged += (s, e) => GenislikUygula(gecmisTeknikAlani, gecmisTeknikListe);
            gecmisDetayAlani.Controls.Add(gecmisOzetKutusu);
            gecmisDetayAlani.Controls.Add(gecmisTeknikAlani);
            gecmisDetayAlani.Controls.Add(gecmisUst);
            gecmisDetayAlani.Controls.Add(gecmisAlt);

            gecmisKapsayici.Controls.Add(gecmisListeAlani);
            gecmisKapsayici.Controls.Add(gecmisDetayAlani);
            gecmisKapsayici.Controls.Add(gecmisDipnot);

            panel.Controls.Add(ozet);
            panel.Controls.Add(teknikKapsayici);
            panel.Controls.Add(gecmisKapsayici);
            panel.Controls.Add(ilerleme);
            panel.Controls.Add(bilgi);
            panel.Controls.Add(etkinAdim);
            panel.Controls.Add(geriBildirim);
            panel.Controls.Add(Serit(Baslik(Etiket("▤  İşlem günlüğü"), null), sekmeler));
            panel.Controls.Add(eylemler);
            panel.Controls.Add(paylasim);
            // Son eklenen en alta yerleşir; bilgi üç sekmede de görünür.
            panel.Controls.Add(otomatikBilgi);

            SekmeSec(GunlukSekmesi.Ozet);
        }

        private void TeknikGorunumuTemizle()
        {
            acikAdimlar.Clear();
            sonTeknikUzunluk = -1;
            gosterilenAdimlar = Array.Empty<TeknikAdim>();
            KontrolleriTemizle(teknikListe);
        }

        private void SekmeSec(GunlukSekmesi sekme)
        {
            aktifSekme = sekme;
            SekmeRengi(sekmeOzet, sekme == GunlukSekmesi.Ozet);
            SekmeRengi(sekmeTeknik, sekme == GunlukSekmesi.Teknik);
            SekmeRengi(sekmeGecmis, sekme == GunlukSekmesi.Gecmis);

            ozet.Visible = sekme == GunlukSekmesi.Ozet;
            teknikKapsayici.Visible = sekme == GunlukSekmesi.Teknik;
            gecmisKapsayici.Visible = sekme == GunlukSekmesi.Gecmis;
            if (gunlukEylemler != null) gunlukEylemler.Visible = sekme != GunlukSekmesi.Gecmis;

            if (sekme == GunlukSekmesi.Teknik) TeknikGorunumuYenile(zorla: true);
            else if (sekme == GunlukSekmesi.Gecmis) _ = GecmisiYukle();
        }

        private static void SekmeRengi(Button dugme, bool secili)
        {
            dugme.BackColor = secili ? Mavi : Color.White;
            dugme.ForeColor = secili ? Color.White : Soluk;
            dugme.FlatAppearance.MouseOverBackColor = secili ? Color.FromArgb(0, 75, 155) : Color.AliceBlue;
            dugme.Invalidate();
        }

        private void TeknikGorunumuYenile(bool zorla = false)
        {
            if (aktifSekme != GunlukSekmesi.Teknik) return;
            var ham = log.ToString();
            if (!zorla && ham.Length == sonTeknikUzunluk) return;
            sonTeknikUzunluk = ham.Length;
            var adimlar = TeknikGunluk.Ayristir(ham);
            // Değişmeyen kartlar yerinde kalır; açık kartlar ve kaydırma konumu korunur.
            int korunan = TeknikGunluk.AyniAdimSayisi(gosterilenAdimlar, adimlar);
            if (korunan > 0 && korunan == adimlar.Count) return;
            TeknikAdimlariDoldur(teknikKapsayici, teknikListe, adimlar, acikAdimlar, korunan);
            gosterilenAdimlar = adimlar;
        }

        private async Task GecmisiYukle()
        {
            gecmisDetayAlani.Visible = false;
            gecmisListeAlani.Visible = true;
            var dizin = oturum.LogYolu != null ? System.IO.Path.GetDirectoryName(oturum.LogYolu) : KorumaliDizin.LogDizini;
            var haric = oturum.LogYolu;
            var oturumlar = await Task.Run(() => OturumGecmisi.Listele(dizin, haric));
            if (IsDisposed) return;

            gecmisListe.SuspendLayout();
            try
            {
                KontrolleriTemizle(gecmisListe);
                if (oturumlar.Count == 0)
                {
                    var bos = Etiket("Kayıtlı geçmiş oturum yok.");
                    bos.Padding = new Padding(8, 12, 8, 12);
                    gecmisListe.Controls.Add(bos);
                    return;
                }
                var simdi = DateTime.Now;
                foreach (var o in oturumlar)
                    gecmisListe.Controls.Add(GecmisSatiriOlustur(o, simdi));
                GenislikUygula(gecmisListeAlani, gecmisListe);
            }
            finally { gecmisListe.ResumeLayout(true); }
        }

        private Control GecmisSatiriOlustur(GecmisOturumu o, DateTime simdi)
        {
            var satir = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                Padding = new Padding(6, 8, 6, 8),
                Margin = new Padding(0),
                BackColor = Color.White,
                Cursor = Cursors.Hand
            };
            satir.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            satir.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            satir.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            satir.Paint += (s, e) =>
            {
                using (var kalem = new Pen(AyiriciRenk))
                    e.Graphics.DrawLine(kalem, 0, 0, satir.Width, 0);
            };

            var simge = DurumSimgesi(o.Durum);
            var baslik = new Label
            {
                Text = o.TarihEtiketi(simdi),
                AutoSize = true,
                UseMnemonic = false,
                Font = satirFontu,
                ForeColor = Mavi,
                Margin = new Padding(4, 0, 4, 2)
            };
            var alt = Etiket(o.AltBaslik);
            alt.Margin = new Padding(4, 0, 4, 0);
            var orta = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0)
            };
            orta.Controls.Add(baslik);
            orta.Controls.Add(alt);
            var sure = Etiket(o.SureMetni);
            sure.Anchor = AnchorStyles.Right;

            satir.Controls.Add(simge, 0, 0);
            satir.Controls.Add(orta, 1, 0);
            satir.Controls.Add(sure, 2, 0);

            void Ac(object s, EventArgs e) => _ = GecmisOturumuAc(o, simdi);
            satir.Click += Ac;
            foreach (Control c in new Control[] { simge, orta, baslik, alt, sure }) c.Click += Ac;
            return satir;
        }

        private async Task GecmisOturumuAc(GecmisOturumu o, DateTime simdi)
        {
            string ham;
            try { ham = await Task.Run(() => OturumGecmisi.Oku(o.Yol)); }
            catch (Exception hata)
            {
                MessageBox.Show(this, "Oturum okunamadı: " + hata.Message, Text);
                return;
            }
            if (IsDisposed) return;

            seciliGecmisHam = ham;
            gecmisTeknikModu = false;
            gecmisAcikAdimlar.Clear();
            gecmisKopyala.Text = "Kopyala";
            gecmisMod.Text = "Teknik detayını aç";
            gecmisBaslik.Text = o.TarihEtiketi(simdi) + (string.IsNullOrEmpty(o.SureMetni) ? "" : " · " + o.SureMetni);

            var ozetMetni = await Task.Run(() => OturumGecmisi.OzetMetni(ham, oturum.SonTeshis?.Manifest));
            var adimlar = await Task.Run(() => TeknikGunluk.Ayristir(ham));
            if (IsDisposed) return;

            OzetiKutuyaYaz(gecmisOzetKutusu, string.IsNullOrWhiteSpace(ozetMetni) ? "Bu oturumda özet kaydı yok." : ozetMetni);
            TeknikAdimlariDoldur(gecmisTeknikAlani, gecmisTeknikListe, adimlar, gecmisAcikAdimlar);

            gecmisOzetKutusu.Visible = true;
            gecmisTeknikAlani.Visible = false;
            gecmisListeAlani.Visible = false;
            gecmisDetayAlani.Visible = true;
        }

        private void TeknikAdimlariDoldur(Panel kapsayici, FlowLayoutPanel hedef,
            IReadOnlyList<TeknikAdim> adimlar, Dictionary<string, bool> acikDurum, int korunan = 0)
        {
            hedef.SuspendLayout();
            try
            {
                KontrolleriTemizle(hedef, korunan);
                if (adimlar.Count == 0)
                {
                    var bos = Etiket("Henüz teknik kayıt yok.");
                    bos.Padding = new Padding(8, 12, 8, 12);
                    hedef.Controls.Add(bos);
                    return;
                }
                for (int i = korunan; i < adimlar.Count; i++)
                    hedef.Controls.Add(TeknikAdimKartiOlustur(adimlar[i], acikDurum, kapsayici));
            }
            finally { hedef.ResumeLayout(true); }
        }

        // Liste her yerleşimde bütün kartların boyutunu birkaç kez sorar; kart değişmedikçe yeniden hesaplanmaz.
        private sealed class AdimKarti : FlowLayoutPanel
        {
            private readonly Dictionary<Size, Size> boyutlar = new Dictionary<Size, Size>();

            public override Size GetPreferredSize(Size onerilen)
            {
                if (!boyutlar.TryGetValue(onerilen, out var boyut))
                    boyutlar[onerilen] = boyut = base.GetPreferredSize(onerilen);
                return boyut;
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                boyutlar.Clear();
                base.OnLayout(e);
            }
        }

        private Control TeknikAdimKartiOlustur(TeknikAdim adim, Dictionary<string, bool> acikDurum, Panel kapsayici)
        {
            bool acik = acikDurum.TryGetValue(adim.Kimlik, out var kayitli) ? kayitli : adim.VarsayilanAcik;

            var kart = new AdimKarti
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0),
                BackColor = Color.White
            };

            var baslikSatiri = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                Padding = new Padding(6, 7, 6, 7),
                Margin = new Padding(0),
                BackColor = Color.White,
                Cursor = Cursors.Hand
            };
            baslikSatiri.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            baslikSatiri.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            baslikSatiri.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            baslikSatiri.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            baslikSatiri.Paint += (s, e) =>
            {
                using (var kalem = new Pen(AyiriciRenk))
                    e.Graphics.DrawLine(kalem, 0, 0, baslikSatiri.Width, 0);
            };

            var ok = Etiket(acik ? "▾" : "▸");
            ok.Margin = new Padding(2, 2, 2, 2);
            var simge = DurumSimgesi(adim.Durum);
            var ad = new Label
            {
                Text = adim.Baslik,
                AutoSize = true,
                UseMnemonic = false,
                Font = adim.Durum == AdimDurumu.Hata ? satirFontu : Font,
                ForeColor = Mavi,
                Margin = new Padding(2, 2, 6, 2)
            };
            var sure = Etiket(adim.SureMetni);
            sure.Anchor = AnchorStyles.Right;
            sure.Margin = new Padding(4, 2, 2, 2);

            baslikSatiri.Controls.Add(ok, 0, 0);
            baslikSatiri.Controls.Add(simge, 1, 0);
            baslikSatiri.Controls.Add(ad, 2, 0);
            baslikSatiri.Controls.Add(sure, 3, 0);

            // Ayrıntı ilk açılışta kurulur; kapalı kartların denetimleri pencereyi bekletmesin.
            TableLayoutPanel detay = null;
            void DetayiKur()
            {
                detay = TeknikAdimDetayiOlustur(adim);
                kart.Controls.Add(detay);
                KartGenisligiUygula(kart, KartGenisligi(kapsayici));
            }

            void AcKapa(object s, EventArgs e)
            {
                if (detay == null) DetayiKur();
                else detay.Visible = !detay.Visible;
                ok.Text = detay.Visible ? "▾" : "▸";
                acikDurum[adim.Kimlik] = detay.Visible;
            }
            baslikSatiri.Click += AcKapa;
            foreach (Control c in new Control[] { ok, simge, ad, sure }) c.Click += AcKapa;

            kart.Controls.Add(baslikSatiri);
            if (acik) DetayiKur();
            else KartGenisligiUygula(kart, KartGenisligi(kapsayici));
            return kart;
        }

        private TableLayoutPanel TeknikAdimDetayiOlustur(TeknikAdim adim)
        {
            var detay = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Padding = new Padding(24, 6, 8, 8),
                Margin = new Padding(0),
                BackColor = DetayZemin
            };
            detay.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            detay.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            int sira = 0;
            foreach (var d in adim.Detaylar)
            {
                var et = new Label
                {
                    Text = d.EtiketMetni,
                    AutoSize = true,
                    UseMnemonic = false,
                    Font = etiketFont,
                    ForeColor = EtiketRengi(d.Etiket),
                    Margin = new Padding(0, 3, 8, 3)
                };
                var mt = new Label
                {
                    Text = d.Metin,
                    AutoSize = true,
                    UseMnemonic = false,
                    Font = d.Monospace ? monoFont : Font,
                    ForeColor = Mavi,
                    Margin = new Padding(0, 2, 0, 2)
                };
                detay.Controls.Add(et, 0, sira);
                detay.Controls.Add(mt, 1, sira);
                sira++;
            }

            if (!string.IsNullOrEmpty(adim.HamMetin))
            {
                const string gosterMetin = "Tam metni göster";
                var hamDugme = IslemPenceresi.Dugme(gosterMetin);
                hamDugme.Margin = new Padding(0, 6, 0, 2);
                var hamKutu = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    BackColor = Color.White,
                    Font = monoFont,
                    ScrollBars = ScrollBars.Vertical,
                    Height = Font.Height * 7,
                    Visible = false,
                    Margin = new Padding(0, 4, 0, 2)
                };
                hamDugme.Click += (s, e) =>
                {
                    if (hamKutu.TextLength == 0) hamKutu.Text = adim.HamMetin;
                    hamKutu.Visible = !hamKutu.Visible;
                    hamDugme.Text = hamKutu.Visible ? "Tam metni gizle" : gosterMetin;
                };
                detay.Controls.Add(hamDugme, 0, sira);
                detay.SetColumnSpan(hamDugme, 2);
                sira++;
                detay.Controls.Add(hamKutu, 0, sira);
                detay.SetColumnSpan(hamKutu, 2);
            }
            return detay;
        }

        private Label DurumSimgesi(AdimDurumu durum)
        {
            string metin = durum == AdimDurumu.Tamam ? "✓" : durum == AdimDurumu.Hata ? "✕" : durum == AdimDurumu.Uyari ? "!" : "–";
            var renk = durum == AdimDurumu.Tamam ? Color.SeaGreen : durum == AdimDurumu.Hata ? Color.Firebrick : durum == AdimDurumu.Uyari ? Color.DarkOrange : Soluk;
            return new Label
            {
                Text = metin,
                AutoSize = true,
                UseMnemonic = false,
                Font = satirFontu,
                ForeColor = renk,
                Margin = new Padding(2, 1, 4, 1)
            };
        }

        private static Color EtiketRengi(GunlukEtiketi etiket)
        {
            switch (etiket)
            {
                case GunlukEtiketi.Hata: return Color.Firebrick;
                case GunlukEtiketi.Uyari: return Color.DarkOrange;
                case GunlukEtiketi.Teshis: return Color.SeaGreen;
                case GunlukEtiketi.Destek: return Color.FromArgb(29, 79, 145);
                case GunlukEtiketi.Indirme: return Color.FromArgb(29, 79, 145);
                default: return EtiketRenk;
            }
        }

        private static int KartGenisligi(Panel kapsayici) =>
            Math.Max(120, kapsayici.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2);

        // Yerleşim bütün genişlikler verildikten sonra bir kez hesaplanır.
        private static void KartGenisligiUygula(FlowLayoutPanel kart, int genislik)
        {
            kart.SuspendLayout();
            try
            {
                kart.Width = genislik;
                foreach (Control alt in kart.Controls)
                {
                    alt.SuspendLayout();
                    try
                    {
                        alt.Width = genislik;
                        if (!(alt is TableLayoutPanel t)) continue;
                        foreach (Control hucre in t.Controls)
                        {
                            if (hucre is TextBox) hucre.Width = Math.Max(80, genislik - 36);
                            else if (hucre is Label l && t.GetColumn(l) >= 1)
                                l.MaximumSize = new Size(Math.Max(80, genislik - 96), 0);
                        }
                    }
                    finally { alt.ResumeLayout(true); }
                }
            }
            finally { kart.ResumeLayout(true); }
        }

        private static void GenislikUygula(Panel kapsayici, FlowLayoutPanel listePaneli)
        {
            int genislik = KartGenisligi(kapsayici);
            listePaneli.SuspendLayout();
            try
            {
                foreach (Control c in listePaneli.Controls)
                {
                    if (c is FlowLayoutPanel kart)
                    {
                        KartGenisligiUygula(kart, genislik);
                        continue;
                    }
                    c.Width = genislik;
                    if (c is TableLayoutPanel satir)
                    {
                        foreach (Control hucre in satir.Controls)
                            if (hucre is FlowLayoutPanel orta)
                                foreach (Control l in orta.Controls)
                                    l.MaximumSize = new Size(Math.Max(80, genislik - 100), 0);
                    }
                }
            }
            finally { listePaneli.ResumeLayout(true); }
        }

        private static void KontrolleriTemizle(Control kapsayici, int korunan = 0)
        {
            kapsayici.SuspendLayout();
            try
            {
                for (int i = kapsayici.Controls.Count - 1; i >= korunan; i--)
                {
                    var c = kapsayici.Controls[i];
                    kapsayici.Controls.RemoveAt(i);
                    c.Dispose();
                }
            }
            finally { kapsayici.ResumeLayout(true); }
        }

        private void OzetiKutuyaYaz(RichTextBox kutu, string metin)
        {
            kutu.Clear();
            foreach (var satir in metin.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int bas = satir.Length > 7 && satir[2] == ':' ? 7 : 0;
                kutu.SelectionColor = Soluk;
                kutu.AppendText(satir.Substring(0, bas));
                if (satir.Length <= bas) continue;
                char simge = satir[bas];
                kutu.SelectionColor = simge == '✓' ? Color.SeaGreen : simge == '✕' ? Color.Firebrick : Color.DarkOrange;
                kutu.AppendText(simge.ToString());
                kutu.SelectionColor = Mavi;
                kutu.AppendText(" " + satir.Substring(bas + 1) + "\n\n");
            }
            kutu.Select(0, 0);
        }
    }
}
