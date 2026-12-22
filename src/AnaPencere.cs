using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        internal static readonly Color Mavi = Color.FromArgb(20, 40, 68);
        private static readonly Color Soluk = Color.FromArgb(82, 101, 123);
        private readonly Label sayac = Etiket("");
        private readonly Label geriBildirim = Etiket("");
        private readonly Label durumBasligi = Etiket("Kontrol ediliyor…");
        private readonly Label destekBilgi = Etiket("Destek denetleniyor…");
        private readonly Label etkinAdim = Etiket("");
        private AnaIslem anaIslem;
        private readonly Font satirFontu = new Font("Segoe UI", 10.5f, FontStyle.Bold);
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
        private readonly Dictionary<string, SatirGorunumu> satirlar = new Dictionary<string, SatirGorunumu>();
        private CanliTeshis canli = new CanliTeshis();
        private bool sarmaBekliyor;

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

        private void IlerlemeGoster(Action goster) =>
            Arayuzde(ekran.Ilerleme(goster));

        private void IndirmeyiGoster(IndirmeDurumu durum) => IlerlemeGoster(() =>
        {
            bilgi.Text = durum.Metin;
            ilerleme.Style = durum.Yuzde.HasValue ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
            ilerleme.Value = durum.Yuzde ?? 0;
        });

        private void OnarimIndirmesi(IndirmeDurumu durum)
        {
            log.Indirme(durum, DateTime.Now);
            IndirmeyiGoster(durum);
        }

        private void DestekIndirmesi(IndirmeDurumu durum)
        {
            OnarimIndirmesi(durum);
            if (durum.Son) AdimiGoster("Tünel programı doğrulanıyor…");
        }

        private void DestekAdimi(string ad)
        {
            AdimiGoster(ad);
            IlerlemeGoster(() => DestekMesaji(ad));
        }

        private void DestekMesaji(string mesaj)
        {
            destekMesaji = mesaj;
            DestekGoster();
        }

        private void AdimiGoster(string ad) => IlerlemeGoster(() =>
        {
            ilerleme.Style = ProgressBarStyle.Marquee;
            bilgi.Text = ad;
        });

        private void GunluguAkit()
        {
            var yeni = log.YeniOzet();
            if (yeni != null) OzetiYaz(yeni);
            var parca = log.Sonraki(8192);
            if (parca.Length == 0) return;
            gunluk.AppendText(parca);
            gunluk.Select(gunluk.TextLength, 0);
            gunluk.ScrollToCaret();
            kopyala.Enabled = true;
        }

        private const int WM_SETREDRAW = 0x000B, EM_GETSCROLLPOS = 0x04DD, EM_SETSCROLLPOS = 0x04DE;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr pencere, int ileti, IntPtr w, IntPtr l);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr pencere, int ileti, IntPtr w, ref Point l);

        // İndirme satırı saniyede iki kez değişir; okuyanın seçimi ve konumu korunur.
        private void OzetiYaz(string yeni)
        {
            int secim = ozet.SelectionStart, uzunluk = ozet.SelectionLength;
            bool altta = uzunluk == 0 &&
                ozet.GetPositionFromCharIndex(ozet.TextLength).Y <= ozet.ClientSize.Height;
            var konum = Point.Empty;
            SendMessage(ozet.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref konum);
            SendMessage(ozet.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try
            {
                ozet.Clear();
                foreach (var satir in yeni.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int bas = satir.Length > 7 && satir[2] == ':' ? 7 : 0;
                    ozet.SelectionColor = Soluk;
                    ozet.AppendText(satir.Substring(0, bas));
                    if (satir.Length <= bas) continue;
                    char simge = satir[bas];
                    ozet.SelectionColor = simge == '✓' ? Color.SeaGreen : simge == '✕' ? Color.Firebrick : Color.DarkOrange;
                    ozet.AppendText(simge.ToString());
                    ozet.SelectionColor = Mavi;
                    ozet.AppendText(" " + satir.Substring(bas + 1) + "\n\n");
                }
                if (altta)
                {
                    ozet.Select(ozet.TextLength, 0);
                    ozet.ScrollToCaret();
                }
                else
                {
                    secim = Math.Min(secim, ozet.TextLength);
                    ozet.Select(secim, Math.Min(uzunluk, ozet.TextLength - secim));
                    SendMessage(ozet.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref konum);
                }
            }
            finally
            {
                SendMessage(ozet.Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                ozet.Invalidate();
            }
        }

        internal static Label Etiket(string metin) => new Label
        {
            Text = metin,
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left,
            ForeColor = Soluk,
            Margin = new Padding(4)
        };

        internal static void Bicim(Button dugme, bool ana = false)
        {
            dugme.FlatStyle = FlatStyle.Flat;
            dugme.BackColor = ana ? Mavi : Color.White;
            dugme.ForeColor = ana ? Color.White : Mavi;
            dugme.FlatAppearance.BorderColor = ana ? Mavi : Color.FromArgb(200, 210, 222);
            dugme.FlatAppearance.MouseOverBackColor = ana ? Color.FromArgb(0, 75, 155) : Color.AliceBlue;
            dugme.Padding = new Padding(6, 3, 6, 3);
            dugme.Anchor = AnchorStyles.Right;
            dugme.FlatAppearance.BorderSize = 0;
            dugme.Paint += (s, e) =>
            {
                int d = Math.Min(dugme.Height - 2, 20 * dugme.DeviceDpi / 96);
                if (d < 2 || dugme.Width <= d) return;
                using (var yol = new System.Drawing.Drawing2D.GraphicsPath())
                using (var kalem = new Pen(ana ? Mavi : Color.FromArgb(211, 222, 236)))
                {
                    int x = dugme.Width - d - 1, y = dugme.Height - d - 1;
                    yol.AddArc(0, 0, d, d, 180, 90);
                    yol.AddArc(x, 0, d, d, 270, 90);
                    yol.AddArc(x, y, d, d, 0, 90);
                    yol.AddArc(0, y, d, d, 90, 90);
                    yol.CloseFigure();
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (var dis = new Region(dugme.ClientRectangle))
                    using (var firca = new SolidBrush(dugme.Parent.BackColor))
                    {
                        dis.Exclude(yol);
                        e.Graphics.FillRegion(firca, dis);
                    }
                    e.Graphics.DrawPath(kalem, yol);
                }
            };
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

        private readonly List<Font> yazilar = new List<Font>();

        private Font Yazi(float boyut, FontStyle stil = FontStyle.Bold)
        {
            var yazi = new Font("Segoe UI", boyut, stil);
            yazilar.Add(yazi);
            return yazi;
        }

        private Control Baslik(Label baslik, Label alt)
        {
            baslik.Font = Yazi(alt == null ? 13 : 17);
            baslik.ForeColor = Mavi;
            if (alt == null) return baslik;
            var kutu = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            kutu.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            kutu.Controls.Add(baslik);
            kutu.Controls.Add(alt);
            return kutu;
        }

        private void ArayuzuKur()
        {
            SuspendLayout();
            DurumuUygula();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Yazi(9.75f, FontStyle.Regular);
            BackColor = Color.FromArgb(241, 245, 250);
            ForeColor = Color.FromArgb(24, 40, 62);
            MinimumSize = new Size(640, 580);
            ClientSize = new Size(1120, 700);

            foreach (var b in new[] { ac, kapat, guncelle, gonder, kopyala, iptal, bildir }) Bicim(b);
            Bicim(hepsi, true);
            iptal.ForeColor = Color.Firebrick;
            var marka = Etiket("KartOnar");
            marka.Font = Yazi(17);
            void MarkaOlcekle()
            {
                float u = marka.Height / 32f;
                marka.Padding = new Padding((int)Math.Ceiling(40 * u), 0, (int)Math.Ceiling(14 * u), 0);
            }
            marka.Paint += (s, e) =>
            {
                float u = marka.Height / 32f;
                e.Graphics.ScaleTransform(u, u);
                using (var kalem = new Pen(Color.SkyBlue, 2))
                {
                    e.Graphics.DrawRectangle(kalem, 2, 3, 26, 26);
                    e.Graphics.DrawLines(kalem, new[] { new Point(2, 12), new Point(10, 12), new Point(10, 19), new Point(20, 19) });
                    e.Graphics.DrawLines(kalem, new[] { new Point(17, 3), new Point(17, 11), new Point(28, 11) });
                    e.Graphics.DrawEllipse(kalem, 19, 17, 4, 4);
                }
            };
            adres.Anchor = AnchorStyles.Left;
            marka.ForeColor = adres.ForeColor = destekBilgi.ForeColor = Color.White;
            var ust = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Mavi, Padding = new Padding(16, 10, 16, 10) };
            ust.Controls.AddRange(new Control[] { marka, adres, destekBilgi, ac, kapat });
            ust.ClientSizeChanged += (s, e) => adres.MaximumSize = new Size(Math.Max(1, ust.ClientSize.Width / 3), 0);
            ust.Layout += (s, e) =>
            {
                if (!ust.Visible) return;
                int kalan = ust.ClientSize.Width - ust.Padding.Horizontal;
                foreach (Control c in ust.Controls)
                    if (c.Visible) kalan -= c.PreferredSize.Width + c.Margin.Horizontal;
                var m = destekBilgi.Margin;
                int sol = Math.Max(m.Right, kalan + m.Left);
                if (sol != m.Left) destekBilgi.Margin = new Padding(sol, m.Top, m.Right, m.Bottom);
            };
            ac.BackColor = kapat.BackColor = Color.FromArgb(41, 67, 102);
            ac.ForeColor = kapat.ForeColor = Color.White;
            ac.FlatAppearance.MouseOverBackColor = kapat.FlatAppearance.MouseOverBackColor = Color.SteelBlue;
            var surum = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Left };
            surum.Controls.AddRange(new Control[] { Etiket("KartOnar v" + Application.ProductVersion.Split('+')[0]), guncelle });
            var alt = Serit(surum, bildir);
            alt.Dock = DockStyle.Bottom;
            var govde = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 16, 16, 0) };
            bolme.IsSplitterFixed = true;
            bolme.SplitterWidth = 16;
            govde.Controls.Add(bolme);
            Controls.Add(govde);
            Controls.Add(ust);
            Controls.Add(alt);

            bolme.Panel1.BackColor = bolme.Panel2.BackColor = Color.White;
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            liste.Padding = new Padding(12, 0, 12, 0);
            liste.CellPaint += (s, e) =>
            {
                if (e.Row % 2 == 0) e.Graphics.DrawLine(Pens.AliceBlue, e.CellBounds.Left, e.CellBounds.Top, e.CellBounds.Right, e.CellBounds.Top);
            };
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
            bolme.Panel1.Controls.Add(Serit(Baslik(durumBasligi, sayac), hepsi));

            var panel = bolme.Panel2;
            panel.Padding = new Padding(10, 0, 10, 0);
            var eylemler = Serit(gonder, kopyala, iptal);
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
            panel.Controls.Add(etkinAdim);
            panel.Controls.Add(geriBildirim);
            panel.Controls.Add(Serit(Baslik(Etiket("▤  İşlem günlüğü"), null), detay));
            panel.Controls.Add(eylemler);
            panel.Controls.Add(paylasim);
            akit.Tick += (s, e) => GunluguAkit();
            bolme.SizeChanged += (s, e) => Yerlesim();
            DpiChanged += (s, e) => Arayuzde(() => { MarkaOlcekle(); Yerlesim(); });
            Load += (s, e) =>
            {
                MarkaOlcekle();
                var alan = Screen.FromControl(this).WorkingArea;
                MinimumSize = new Size(Math.Min(MinimumSize.Width, alan.Width), Math.Min(MinimumSize.Height, alan.Height));
                Size = new Size(Math.Min(Width, alan.Width), Math.Min(Height, alan.Height));
                CenterToScreen();
                Yerlesim();
            };
            ResumeLayout(true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_COMPOSITED = 0x02000000;
                var ayarlar = base.CreateParams;
                ayarlar.ExStyle |= WS_EX_COMPOSITED;
                return ayarlar;
            }
        }

        private void Yerlesim()
        {
            int sol = TextRenderer.MeasureText("Arduino IDE    Kart bekleniyor    Yeniden tara", satirFontu).Width + Font.Height * 7;
            int sag = TextRenderer.MeasureText("Paylaşım bilgileri     Kopyala     İptal", Font).Width + Font.Height * 6;
            int en = bolme.Width - bolme.SplitterWidth;
            bool dar = en * 0.6 < sol || en * 0.4 < sag;
            int alan = dar ? bolme.Height - bolme.SplitterWidth : en;
            if (alan < 4 * Font.Height) return;
            var yon = dar ? Orientation.Horizontal : Orientation.Vertical;
            int mesafe = alan * (dar ? 50 : 60) / 100;
            if (bolme.Orientation == yon && bolme.SplitterDistance == mesafe) return;

            bolme.SuspendLayout();
            try
            {
                if (bolme.Orientation != yon) bolme.Orientation = yon;
                if (bolme.SplitterDistance != mesafe) bolme.SplitterDistance = mesafe;
            }
            finally
            {
                bolme.ResumeLayout();
            }
        }

        private void MetinleriSar()
        {
            if (liste.RowCount == 0) return;
            var sutunlar = liste.GetColumnWidths();
            if (sutunlar.Length < 2) return;
            var genislik = sutunlar[1];
            if (genislik <= 0) return;
            liste.SuspendLayout();
            try
            {
                foreach (Control c in liste.Controls)
                    if (liste.GetColumn(c) == 1)
                        c.MaximumSize = new Size(Math.Max(1, genislik - c.Margin.Horizontal), 0);
            }
            finally { liste.ResumeLayout(true); }
        }

        private void DurumuUygula()
        {
            bool etkin = ekran.AnaDugmelerEtkin;
            ac.Enabled = kapat.Enabled = bildir.Enabled = etkin;
            hepsi.Enabled = ekran.HepsiEtkin;
            guncelle.Enabled = ekran.GuncelleEtkin;
            guncelle.Text = ekran.GuncelleMetni;
            gonder.Enabled = ekran.GonderEtkin;
            ilerleme.Visible = ekran.IlerlemeGorunur;
            iptal.Enabled = ekran.IptalEtkin;
            if (baglanti != null) tekrar.Enabled = yenile.Enabled = sonlandir.Enabled = ekran.Bosta;
            foreach (var dugme in liste.Controls.OfType<Button>()) dugme.Enabled = etkin;
        }

        private void Onariliyor(string ad)
        {
            var rozet = satirlar.Values.FirstOrDefault(s => s.Ad.Text == ad)?.Rozet;
            if (rozet == null) return;
            rozet.Text = "↻ Onarılıyor";
            CalisiyorRengi(rozet);
            MetinleriSar();
            liste.ScrollControlIntoView(rozet);
        }

        private static void CalisiyorRengi(Label rozet)
        {
            rozet.ForeColor = Mavi;
            rozet.BackColor = Color.FromArgb(228, 240, 255);
        }

        private void TaramaSatirlariniGoster()
        {
            canli = new CanliTeshis(oturum.SonTeshis?.Satirlar);
            SatirlariYerlestir(canli.Satirlar);
            sayac.Text = canli.Sayac;
        }

        private void KontroluGoster(TaramaAdimi adim) => IlerlemeGoster(() =>
        {
            var satir = canli.Uygula(adim);
            sayac.Text = canli.Sayac;
            if (adim.Basladi) bilgi.Text = adim.Ad + " kontrol ediliyor…";
            if (satir == null) return;
            if (!satirlar.TryGetValue(satir.Kimlik, out var gorunum))
            {
                SatirlariYerlestir(canli.Satirlar);
                return;
            }
            liste.SuspendLayout();
            try { SatiriGuncelle(gorunum, satir); }
            finally { liste.ResumeLayout(true); }
            MetinleriSar();
        });

        private void Listele(IReadOnlyList<TeshisSatiri> sonuc)
        {
            var gorunum = new TeshisGorunumu(sonuc);
            // Onarımdaki sonraki tarama bu sonuçların üzerinden ilerler.
            canli = new CanliTeshis(sonuc);
            SatirlariYerlestir(gorunum.Satirlar.Select(x => new CanliSatir(x)).ToArray());
            sayac.Text = gorunum.Ozet;
        }

        // Denetimler yeniden kullanılır; silip baştan kurmak listeyi titretir, odağı ve kaydırmayı bozar.
        private void SatirlariYerlestir(IReadOnlyList<CanliSatir> yeni)
        {
            liste.SuspendLayout();
            try
            {
                foreach (var kimlik in satirlar.Keys.Except(yeni.Select(x => x.Kimlik)).ToArray())
                {
                    foreach (var c in satirlar[kimlik].Denetimler) c.Dispose();
                    satirlar.Remove(kimlik);
                }
                liste.RowCount = yeni.Count * 2;
                while (liste.RowStyles.Count > liste.RowCount) liste.RowStyles.RemoveAt(liste.RowStyles.Count - 1);
                while (liste.RowStyles.Count < liste.RowCount) liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (int i = 0; i < yeni.Count; i++)
                {
                    if (!satirlar.TryGetValue(yeni[i].Kimlik, out var g))
                        satirlar[yeni[i].Kimlik] = g = SatirOlustur(yeni[i]);
                    SatiriGuncelle(g, yeni[i]);
                    liste.SetCellPosition(g.Simge, new TableLayoutPanelCellPosition(0, i * 2));
                    liste.SetCellPosition(g.Ad, new TableLayoutPanelCellPosition(1, i * 2));
                    liste.SetCellPosition(g.Mesaj, new TableLayoutPanelCellPosition(1, i * 2 + 1));
                    liste.SetCellPosition(g.Rozet, new TableLayoutPanelCellPosition(2, i * 2));
                    liste.SetCellPosition(g.Onar, new TableLayoutPanelCellPosition(3, i * 2));
                    g.Onar.TabIndex = i;
                }
            }
            finally { liste.ResumeLayout(true); }
            MetinleriSar();
        }

        private sealed class SatirGorunumu
        {
            public Label Simge, Ad, Mesaj, Rozet;
            public Button Onar;
            public TeshisSatiri Satir;
            public Control[] Denetimler => new Control[] { Simge, Ad, Mesaj, Rozet, Onar };
        }

        private SatirGorunumu SatirOlustur(CanliSatir x)
        {
            var g = new SatirGorunumu
            {
                Simge = Etiket(x.Kimlik == "port" ? "⚿" : x.Kimlik == "arduino-ide" ? "</>" :
                    x.Kimlik == "CP210x" || x.Kimlik == "CH340" ? "▣" : x.Kimlik.Contains(":") ? "◫" : "▤"),
                Ad = Etiket(x.Ad),
                Mesaj = Etiket(""),
                Rozet = Etiket(""),
                Onar = new Button { AutoSize = true, Visible = false }
            };
            g.Simge.Padding = new Padding(7);
            g.Ad.ForeColor = x.Bolum == KontrolBolumu.Sistem ? Mavi : ForeColor;
            g.Ad.Font = satirFontu;
            g.Ad.Margin = new Padding(6, 10, 6, 0);
            g.Mesaj.Margin = new Padding(6, 2, 6, 10);
            g.Rozet.Padding = new Padding(6, 3, 6, 3);
            Bicim(g.Onar);
            async void TekOnar(object sender, EventArgs args)
            {
                var satir = g.Satir;
                if (satir != null) await Calistir(OnarimHedefi.Tek(satir.Kimlik), new[] { satir.Ad });
            }
            var menu = new ContextMenuStrip();
            menu.Items.Add("Onar", null, TekOnar);
            g.Onar.Click += (s, e) =>
            {
                if (g.Satir?.Sonuc.Durum == Durum.Tamam) menu.Show(g.Onar, 0, g.Onar.Height);
                else TekOnar(s, e);
            };
            g.Onar.Disposed += (s, e) => menu.Dispose();
            liste.Controls.AddRange(g.Denetimler);
            foreach (var c in new Control[] { g.Simge, g.Rozet, g.Onar }) liste.SetRowSpan(c, 2);
            return g;
        }

        private void SatiriGuncelle(SatirGorunumu g, CanliSatir x)
        {
            g.Satir = x.Satir;
            g.Simge.ForeColor = x.KartBekliyor ? Color.DarkOrange : Soluk;
            g.Simge.BackColor = x.KartBekliyor ? Color.OldLace : BackColor;
            g.Mesaj.Text = x.Mesaj;
            g.Rozet.Text = x.Rozet;
            if (x.Hal == SatirHali.KontrolEdiliyor) CalisiyorRengi(g.Rozet);
            else if (x.Hal == SatirHali.Bekliyor)
            {
                g.Rozet.ForeColor = Soluk;
                g.Rozet.BackColor = BackColor;
            }
            else
            {
                var d = x.KartBekliyor ? Durum.Uyari : x.Satir.Sonuc.Durum;
                g.Rozet.ForeColor = d == Durum.Bilgi ? Mavi : d == Durum.Tamam ? Color.DarkGreen : d == Durum.Hata ? Color.Firebrick : Color.SaddleBrown;
                g.Rozet.BackColor = d == Durum.Bilgi ? Color.AliceBlue : d == Durum.Tamam ? Color.Honeydew : d == Durum.Hata ? Color.MistyRose : Color.Cornsilk;
            }
            bool tamam = x.Satir?.Sonuc.Durum == Durum.Tamam;
            g.Onar.Text = tamam ? "•••" : "Onar";
            g.Onar.AccessibleName = x.Ad + (tamam ? " işlemleri" : " için Onar");
            g.Onar.Enabled = ekran.AnaDugmelerEtkin;
            g.Onar.Visible = x.OnarGorunur;
        }
    }
}
