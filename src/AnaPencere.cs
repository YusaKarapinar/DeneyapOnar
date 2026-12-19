using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeneyapOnar
{
    internal sealed partial class AnaPencere
    {
        private static readonly Color Mavi = Color.FromArgb(9, 95, 191);
        private static readonly Color Soluk = Color.FromArgb(82, 101, 123);
        private readonly Label sayac = Etiket("Taranıyor…");
        private readonly Label geriBildirim = Etiket("");
        private readonly Button konum = new Button { AutoSize = true };
        private readonly SplitContainer bolme = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 8 };
        private readonly RichTextBox gunluk = GunlukKutusu("Teknik detay");
        private readonly RichTextBox ozet = GunlukKutusu("İşlem özeti");
        private static RichTextBox GunlukKutusu(string ad) => new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            DetectUrls = false,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            AccessibleName = ad,
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        private readonly Timer akit = new Timer { Interval = 75 };
        private readonly Dictionary<string, Label> rozetler = new Dictionary<string, Label>();
        private bool altta, sarmaBekliyor;

        private void Arayuzde(Action islem)
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsHandleCreated && !IsDisposed && !Disposing) islem();
                }));
            }
            catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing) { }
        }

        private void IndirmeyiGoster(IndirmeDurumu durum) => Arayuzde(() =>
        {
            if (dur?.IsCancellationRequested != false) return;
            bilgi.Text = durum.Metin;
            ilerleme.Style = durum.Yuzde.HasValue ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
            ilerleme.Value = durum.Yuzde ?? 0;
        });

        private void AdimiGoster(string ad) => Arayuzde(() =>
        {
            ilerleme.Style = ProgressBarStyle.Marquee;
            if (dur?.IsCancellationRequested != true) bilgi.Text = ad;
        });

        private void GunluguAkit()
        {
            var yeni = log.YeniOzet();
            if (yeni != null)
            {
                ozet.Text = yeni;
                ozet.Select(ozet.TextLength, 0);
                ozet.ScrollToCaret();
            }
            var parca = log.Sonraki(8192);
            if (parca.Length == 0) return;
            gunluk.AppendText(parca);
            gunluk.Select(gunluk.TextLength, 0);
            gunluk.ScrollToCaret();
            kopyala.Enabled = true;
        }

        private static Label Etiket(string metin) => new Label
        {
            Text = metin,
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left,
            ForeColor = Soluk,
            Margin = new Padding(4)
        };

        private static void Bicim(Button dugme, bool ana = false)
        {
            dugme.FlatStyle = FlatStyle.Flat;
            dugme.BackColor = ana ? Mavi : Color.White;
            dugme.ForeColor = ana ? Color.White : Mavi;
            dugme.FlatAppearance.BorderColor = ana ? Mavi : Color.FromArgb(200, 210, 222);
            dugme.FlatAppearance.MouseOverBackColor = ana ? Color.FromArgb(0, 75, 155) : Color.AliceBlue;
            dugme.Padding = new Padding(6, 3, 6, 3);
            dugme.Anchor = AnchorStyles.Right;
        }

        private static TableLayoutPanel Serit(params Control[] ogeler)
        {
            var tablo = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = ogeler.Length,
                RowCount = 1,
                Padding = new Padding(6)
            };
            tablo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < ogeler.Length; i++)
            {
                if (i > 0) tablo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                tablo.Controls.Add(ogeler[i], i, 0);
            }
            return tablo;
        }

        private Control Baslik(string ad, Label alt)
        {
            var baslik = Etiket(ad);
            baslik.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
            baslik.ForeColor = ForeColor;
            if (alt == null) return baslik;
            var kutu = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            kutu.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            kutu.Controls.Add(baslik);
            kutu.Controls.Add(alt);
            kutu.ClientSizeChanged += (s, e) =>
                alt.MaximumSize = new Size(Math.Max(1, kutu.ClientSize.Width - alt.Margin.Horizontal), 0);
            return kutu;
        }

        private void ArayuzuKur()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(240, 245, 251);
            ForeColor = Color.FromArgb(24, 40, 62);
            MinimumSize = new Size(640, 580);
            ClientSize = new Size(1120, 700);
            Padding = new Padding(12, 0, 12, 0);
            foreach (var b in new[] { ac, kapat, guncelle, gonder, kopyala, iptal, bildir, konum }) Bicim(b);
            Bicim(hepsi, true);
            iptal.ForeColor = Color.Firebrick;
            var ust = Serit(Baslik("DeneyapOnar", adres), guncelle, ac, kapat);
            var alt = Serit(Etiket("DeneyapOnar  " + Application.ProductVersion), bildir);
            alt.Dock = DockStyle.Bottom;
            Controls.Add(bolme);
            Controls.Add(ust);
            Controls.Add(alt);

            bolme.Panel1.BackColor = bolme.Panel2.BackColor = Color.White;
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            liste.Padding = new Padding(8, 0, 8, 0);
            // Kaydırma çubuğu yerleştikten sonra yeni sütun genişliğini kullan.
            liste.ClientSizeChanged += (s, e) =>
            {
                if (sarmaBekliyor || !IsHandleCreated) return;
                sarmaBekliyor = true;
                Arayuzde(() =>
                {
                    sarmaBekliyor = false;
                    MetinleriSar();
                });
            };
            bolme.Panel1.Controls.Add(liste);
            bolme.Panel1.Controls.Add(Serit(Baslik("Kurulum teşhisi", sayac), hepsi));

            var panel = bolme.Panel2;
            panel.Padding = new Padding(10, 0, 10, 0);
            var eylemler = Serit(geriBildirim, gonder, kopyala, iptal);
            eylemler.Dock = DockStyle.Bottom;
            bilgi.UseMnemonic = false;
            bilgi.Font = new Font(Font, FontStyle.Bold);
            bilgi.ForeColor = Mavi;
            bilgi.BackColor = Color.FromArgb(237, 245, 255);
            bilgi.Dock = DockStyle.Top;
            panel.ClientSizeChanged += (s, e) =>
                bilgi.MaximumSize = new Size(Math.Max(1, panel.ClientSize.Width - panel.Padding.Horizontal), 0);
            ilerleme.Dock = DockStyle.Top;
            ilerleme.Height = 7;
            var detay = new Button { Text = "Teknik detay", AutoSize = true };
            Bicim(detay);
            gunluk.Visible = false;
            detay.Click += (s, e) =>
            {
                gunluk.Visible = !gunluk.Visible;
                ozet.Visible = !gunluk.Visible;
                detay.Text = gunluk.Visible ? "Özet" : "Teknik detay";
            };
            panel.Controls.Add(ozet);
            panel.Controls.Add(gunluk);
            panel.Controls.Add(ilerleme);
            panel.Controls.Add(bilgi);
            panel.Controls.Add(Serit(Baslik("İşlem günlüğü", null), detay, konum));
            panel.Controls.Add(eylemler);
            akit.Tick += (s, e) => GunluguAkit();
            konum.Click += (s, e) => { altta = !altta; Yerlesim(true); };
            ClientSizeChanged += (s, e) => Yerlesim(false);
            bolme.SizeChanged += (s, e) => Yerlesim(false);
            DpiChanged += (s, e) => Arayuzde(() => Yerlesim(true));
            Shown += (s, e) => Yerlesim(true);
            ResumeLayout(true);
        }

        private void Yerlesim(bool sifirla)
        {
            int birim = Font.Height;
            bool dar = ClientSize.Width - Padding.Horizontal < 44 * birim;
            bool yatay = dar || altta;
            konum.Enabled = !dar;
            konum.Text = yatay ? "Yana al" : "Alta al";
            var yon = yatay ? Orientation.Horizontal : Orientation.Vertical;
            int alan = (yatay ? bolme.Height : bolme.Width) - bolme.SplitterWidth;
            if (alan < 4 * birim || (!sifirla && bolme.Orientation == yon)) return;
            bolme.Panel1MinSize = bolme.Panel2MinSize = 0;
            bolme.Orientation = yon;
            bolme.SplitterDistance = alan * (yatay ? 48 : 56) / 100;
            bolme.Panel1MinSize = Math.Min(alan * 4 / 10, birim * (yatay ? 7 : 22));
            bolme.Panel2MinSize = Math.Min(alan * 5 / 10, birim * (yatay ? 10 : 18));
        }

        private void MetinleriSar()
        {
            if (liste.RowCount == 0) return;
            var sutunlar = liste.GetColumnWidths();
            if (sutunlar.Length == 0) return;
            var genislik = sutunlar[0];
            if (genislik <= 0) return;
            liste.SuspendLayout();
            try
            {
                foreach (Control c in liste.Controls)
                    if (liste.GetColumn(c) == 0)
                        c.MaximumSize = new Size(Math.Max(1, genislik - c.Margin.Horizontal), 0);
            }
            finally { liste.ResumeLayout(true); }
        }

        private void OnarDugmeleriniAyarla(bool etkin)
        {
            foreach (var dugme in liste.Controls.OfType<Button>()) dugme.Enabled = etkin;
        }

        private void Onariliyor(string ad)
        {
            if (!rozetler.TryGetValue(ad, out var rozet)) return;
            rozet.Text = "↻ Onarılıyor";
            rozet.ForeColor = Mavi;
            rozet.BackColor = Color.FromArgb(228, 240, 255);
            MetinleriSar();
            liste.ScrollControlIntoView(rozet);
        }

        private void Listele(IReadOnlyList<TeshisSatiri> sonuc)
        {
            int Say(Durum d) => sonuc.Count(x => x.Sonuc.Durum == d);
            sayac.Text = $"{Say(Durum.Tamam)} tamam · {Say(Durum.Hata)} hata · {Say(Durum.Uyari)} uyarı";
            liste.SuspendLayout();
            try
            {
                rozetler.Clear();
                while (liste.Controls.Count > 0) liste.Controls[0].Dispose();
                liste.RowStyles.Clear();
                liste.RowCount = 0;
                foreach (var x in sonuc)
                {
                    int i = liste.RowCount++;
                    liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    var ad = Etiket(x.Ad);
                    ad.ForeColor = x.Bolum == KontrolBolumu.Sistem ? Mavi : ForeColor;
                    ad.Font = bilgi.Font;
                    ad.Margin = new Padding(6, 10, 6, 0);
                    liste.Controls.Add(ad, 0, i);
                    var mesaj = Etiket(x.Sonuc.Mesaj);
                    mesaj.Margin = new Padding(6, 2, 6, 10);
                    liste.RowCount++;
                    liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    liste.Controls.Add(mesaj, 0, i + 1);
                    var d = x.Sonuc.Durum;
                    var rozet = Etiket(d == Durum.Bilgi ? "Bilgi" : d == Durum.Tamam ? "✓ Tamam" : d == Durum.Hata ? "× Hata" : "! Uyarı");
                    rozet.Padding = new Padding(6, 3, 6, 3);
                    rozet.ForeColor = d == Durum.Bilgi ? Mavi : d == Durum.Tamam ? Color.DarkGreen : d == Durum.Hata ? Color.Firebrick : Color.SaddleBrown;
                    rozet.BackColor = d == Durum.Bilgi ? Color.AliceBlue : d == Durum.Tamam ? Color.Honeydew : d == Durum.Hata ? Color.MistyRose : Color.Cornsilk;
                    rozetler[x.Ad] = rozet;
                    liste.Controls.Add(rozet, 1, i);
                    liste.SetRowSpan(rozet, 2);
                    if (x.Kontrol?.Onarilabilir != true) continue;
                    var onar = new Button { AutoSize = true, Text = "Onar", AccessibleName = x.Ad + " için Onar" };
                    Bicim(onar);
                    onar.Enabled = dur == null && !destekIslem;
                    onar.Click += async (s, e) => await Calistir(OnarimHedefi.Tek(x.Kimlik), new[] { x.Ad });
                    liste.Controls.Add(onar, 2, i);
                    liste.SetRowSpan(onar, 2);
                }
            }
            finally { liste.ResumeLayout(true); }
            MetinleriSar();
        }
    }
}
