using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeneyapOnar
{
    internal sealed class AnaPencere : Form
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length != 0) return Konsol.Calistir(args);
            Application.EnableVisualStyles();
            Application.Run(new AnaPencere());
            return 0;
        }

        private readonly TableLayoutPanel liste = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            ColumnCount = 4,
            RowCount = 0,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single
        };
        private readonly Button kopyala = new Button { Text = "Logu kopyala", AutoSize = true, Enabled = false };
        private readonly Button bildir = new Button { Text = "Sorun bildir", AutoSize = true };
        private readonly Label bilgi = new Label { Text = "Teşhis çalışıyor…", AutoSize = true, Padding = new Padding(6) };
        private readonly Button hepsi = new Button { Text = "Hepsini onar", Enabled = false, AutoSize = true };
        private readonly Button iptal = new Button { Text = "İptal", Enabled = false, AutoSize = true };
        private readonly ProgressBar ilerleme = new ProgressBar { Style = ProgressBarStyle.Marquee };
        private readonly StringBuilder log = new StringBuilder();
        private CancellationTokenSource dur;
        private Profil profil;
        private Manifest manifest;
        private List<(string Ad, Sonuc Sonuc, IKontrol Kontrol)> satirlar;
        private string logYolu;
        private readonly Label adres = new Label { AutoSize = true, Text = "Ağ bilgileri okunuyor…", UseMnemonic = false };
        private readonly Button ac = new Button { Text = "Uzak destek aç", AutoSize = true };
        private readonly Button kapat = new Button { Text = "Desteği kapat", AutoSize = true };
        private readonly System.Windows.Forms.Timer saat = new System.Windows.Forms.Timer { Interval = 1000 };
        private DestekDurumu destek;
        private bool destekIslem, okunuyor;



        private AnaPencere()
        {
            Text = "DeneyapOnar • Kurulum teşhisi";
            Font = SystemFonts.MessageBoxFont;
            MinimumSize = new Size(760, 490);
            Size = new Size(980, 590);
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            SatirEkle("Kontrol", "Durum", "Açıklama", SystemColors.Control, true);
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            alt.Controls.Add(hepsi);
            alt.Controls.Add(iptal);
            alt.Controls.Add(ilerleme);
            hepsi.Click += async (s, e) => await Calistir(satirlar
                .Where(x => x.Sonuc.Durum == Durum.Hata && Onarilabilir(x.Kontrol))
                .Select(x => x.Kontrol).ToArray());
            iptal.Click += (s, e) =>
            {
                dur?.Cancel();
                iptal.Enabled = false;
                bilgi.Text = "Güvenli durak bekleniyor…";
            };
            FormClosing += (s, e) =>
            {
                if (destekIslem) { e.Cancel = true; return; }
                if (dur == null) return;
                e.Cancel = true;
                dur.Cancel();
                bilgi.Text = "İşlem durduktan sonra kapatabilirsiniz.";
            };
            alt.Controls.Add(kopyala);
            alt.Controls.Add(bildir);
            alt.Controls.Add(bilgi);
            Controls.Add(liste);
            Controls.Add(alt);
            var ust = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(8) };
            ust.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ust.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            adres.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
            var dugmeler = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            dugmeler.Controls.Add(ac);
            dugmeler.Controls.Add(kapat);
            ust.Controls.Add(adres, 0, 0);
            ust.Controls.Add(dugmeler, 1, 0);
            ust.SizeChanged += (s, e) => adres.MaximumSize = new Size(Math.Max(320, ust.ClientSize.Width - dugmeler.Width - 40), 0);
            Controls.Add(ust);
            ac.Click += async (s, e) => await DestegiDegistir(true);
            kapat.Click += async (s, e) => await DestegiDegistir(false);
            saat.Tick += async (s, e) =>
            {
                if (destek != null) adres.Text = destek.Metin;
                if (DateTime.Now.Second % 15 == 0 && !destekIslem) await DurumOku();
            };
            FormClosed += (s, e) => saat.Dispose();
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(log.ToString()); bilgi.Text = "Log kopyalandı."; }
                catch (System.Runtime.InteropServices.ExternalException) { bilgi.Text = "Pano meşgul. Tekrar deneyin."; }
            };
            bildir.Click += (s, e) =>
            {
                if (dur != null || destekIslem) return;
                try
                {
                    using (var pencere = new BildirPenceresi(Bildir.Topla(satirlar, profil, log.ToString(), logYolu, logYolu != null)))
                        pencere.ShowDialog(this);
                }
                catch (Exception hata) { MessageBox.Show(this, "Bildirim hazırlanamadı: " + hata.Message, Text); }
            };
            // Kaydırma çubuğu değişince sütunlar yerleşim sonrasında güncellenir.
            liste.ClientSizeChanged += (s, e) =>
            {
                if (!liste.IsHandleCreated || ayarBekliyor) return;
                ayarBekliyor = true;
                liste.BeginInvoke(new Action(() =>
                {
                    ayarBekliyor = false;
                    if (!liste.IsDisposed) GenislikleriAyarla();
                }));
            };
            Shown += async (s, e) =>
            {
                saat.Start();
                await Task.WhenAll(DurumOku(), Calistir(Array.Empty<IKontrol>()));
            };
        }

        private async Task DurumOku()
        {
            if (okunuyor) return;
            okunuyor = true;
            try
            {
                destek = await Task.Run(DestekDurumu.Oku);
                if (!IsDisposed)
                {
                    adres.Text = destek.Metin;
                    ac.Text = destek.Acik ? "Süreyi yenile" : "Uzak destek aç";
                }
            }
            catch (Exception hata)
            {
                destek = null;
                if (!IsDisposed) adres.Text = Environment.MachineName + " • SSH durumu okunamadı. " + hata.Message;
            }
            finally { okunuyor = false; }
        }

        private async Task DestegiDegistir(bool baslat)
        {
            if (dur != null || destekIslem) return;
            if (baslat && !Sor("Eğitmenin anahtarıyla yerel ağdan iki saat yönetici erişimi açılsın mı? " +
                "SSH ayarları ve yönetici anahtarları yedeklenip değiştirilecek. Mevcut SSH bağlantıları kesilebilir.")) return;
            destekIslem = true;
            var toplu = hepsi.Enabled;
            liste.Enabled = hepsi.Enabled = ac.Enabled = kapat.Enabled = kopyala.Enabled = bildir.Enabled = false;
            ilerleme.Visible = true;
            bilgi.Text = baslat ? "Uzak destek açılıyor…" : "Uzak destek kapatılıyor…";
            try
            {
                var islem = new UzakDestek(Kaydet);
                await Task.Run(() =>
                {
                    // Açma fail-closed; kapatma acil yoldur, hazırlık hatasında uyarıyla sürer.
                    Hazirlik.Calistir(() => KorumaliDizin.Hazirla().ForEach(Kaydet), baslat, Kaydet);
                    if (baslat) islem.Ac(); else islem.Kapat();
                });
                bilgi.Text = baslat ? "Uzak destek açıldı." : "Uzak destek kapatıldı.";
                if (islem.YenidenBaslat) MessageBox.Show(this, "Windows yeniden başlatılmalı.", Text);
            }
            catch (Exception hata)
            {
                bilgi.Text = "Uzak destek işlemi başarısız.";
                MessageBox.Show(this, hata.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                await DurumOku();
                destekIslem = false;
                liste.Enabled = ac.Enabled = kapat.Enabled = kopyala.Enabled = bildir.Enabled = true;
                hepsi.Enabled = toplu;
                ilerleme.Visible = false;
            }
        }

        private static bool Onarilabilir(IKontrol k) => k is IdeKontrol || k is PaketKontrol || k is PortKontrol || k is SurucuKontrol;

        private bool Sor(string mesaj) => (bool)Invoke(new Func<bool>(() =>
            MessageBox.Show(this, mesaj, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes));

        private void Kaydet(string mesaj)
        {
            var satir = $"{DateTime.Now:s} {mesaj}";
            log.AppendLine(satir);
            if (logYolu == null) return;
            try { File.AppendAllText(logYolu, satir + Environment.NewLine, Encoding.UTF8); }
            catch (Exception hata)
            {
                log.AppendLine("Log yazılamadı: " + hata.Message);
                logYolu = null;
            }
        }

        private async Task Calistir(IKontrol[] secim)
        {
            if (dur != null) return;
            if (secim.Length > 0 && !Sor($"{profil.Ad} • {profil.Kok}\n" +
                string.Join(", ", secim.Select(k => k.Ad)) + " onarılsın mı?\n" +
                "IDE onarımında ayarlar ve önbellek yedeklenip sıfırlanır.")) return;
            dur = new CancellationTokenSource();
            ac.Enabled = kapat.Enabled = liste.Enabled = hepsi.Enabled = kopyala.Enabled = bildir.Enabled = false;
            ilerleme.Visible = true;
            iptal.Enabled = secim.Length > 0;
            var bildirim = new List<string>();
            var ilerlet = new Progress<string>(ad => bilgi.Text = dur?.IsCancellationRequested == true
                ? "Güvenli durak bekleniyor…" : ad);
            try
            {
                await Task.Run(() =>
                {
                    var hazirlik = new List<string>();
                    var dizin = Path.Combine(KorumaliDizin.Kok, "logs");
                    logYolu = null;
                    log.Clear();
                    // İlk/salt okur tarama hazırlık hatasında logsuz sürer; onarım fail-closed.
                    if (Hazirlik.Calistir(() =>
                    {
                        hazirlik = KorumaliDizin.Hazirla();
                        Yollar.BaglantiEngelle(dizin);
                        Directory.CreateDirectory(dizin);
                    }, secim.Length > 0, uyari => { Kaydet(uyari); lock (bildirim) bildirim.Add(uyari); }))
                        logYolu = Path.Combine(dizin, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
                    foreach (var satir in hazirlik) Kaydet(satir);
                    if (secim.Length == 0) Yenile();
                    else
                    {
                        Kaydet($"DeneyapOnar {Application.ProductVersion} {Environment.MachineName} {profil.Ad} {profil.Kok}");
                        var onarim = new WindowsOnarim(profil, manifest, Sor, Kaydet, dur.Token);
                        foreach (var kontrol in secim)
                        {
                            if (dur.IsCancellationRequested) break;
                            if (secim.Length > 1 && !satirlar.Any(x => x.Ad == kontrol.Ad && x.Sonuc.Durum == Durum.Hata))
                                continue;
                            var sid = profil.Sid;
                            try
                            {
                                if (WindowsProfil.Bul(Kaydet).Sid != sid)
                                    throw new InvalidOperationException("Konsol kullanıcısı değişti.");
                                Onarim.Calistir(kontrol, onarim, dur.Token, ad =>
                                {
                                    Kaydet(ad);
                                    ((IProgress<string>)ilerlet).Report(ad);
                                });
                            }
                            catch (OperationCanceledException) { dur.Cancel(); }
                            catch (Exception hata)
                            {
                                Kaydet(kontrol.Ad + " • " + hata.Message);
                                bildirim.Add(kontrol.Ad + " • " + hata.Message);
                            }
                            Yenile();
                            if (onarim.YenidenBaslat)
                            {
                                bildirim.Add("Bilgisayarı yeniden başlatın.");
                                break;
                            }
                            if (profil.Sid != sid || manifest == null) break;
                        }
                        if (dur.IsCancellationRequested) bildirim.Add("Onarım durduruldu.");
                        foreach (var mesaj in bildirim) Kaydet(mesaj);
                    }
                });
                if (IsDisposed) return;
                while (liste.Controls.Count > 4) liste.Controls[liste.Controls.Count - 1].Dispose();
                liste.RowCount = 1;
                while (liste.RowStyles.Count > 1) liste.RowStyles.RemoveAt(liste.RowStyles.Count - 1);
                foreach (var satir in satirlar)
                {
                    var durum = satir.Sonuc.Durum;
                    SatirEkle(satir.Ad, durum == Durum.Uyari ? "Uyarı" : durum.ToString(), satir.Sonuc.Mesaj,
                        durum == Durum.Tamam ? Color.LightGreen : durum == Durum.Hata ? Color.Salmon : Color.Gold,
                        false, satir.Kontrol);
                }
                GenislikleriAyarla();
                hepsi.Enabled = satirlar.Any(x => Onarilabilir(x.Kontrol) && x.Sonuc.Durum == Durum.Hata);
                bilgi.Text = logYolu == null ? "Log yazılamadı. Logu kopyalayın." : "Teşhis tamamlandı. Log kaydedildi.";
                if (bildirim.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, bildirim), Text);
            }
            catch (Exception hata) { bilgi.Text = "İşlem tamamlanamadı."; MessageBox.Show(this, hata.Message, Text); }
            finally
            {
                ac.Enabled = kapat.Enabled = liste.Enabled = bildir.Enabled = true;
                kopyala.Enabled = log.Length > 0;
                ilerleme.Visible = iptal.Enabled = false;
                dur.Dispose();
                dur = null;
            }
        }

        private void Yenile()
        {
            var metin = new StringBuilder();
            satirlar = Teshis.Tara(metin, out profil, out manifest);
            foreach (var satir in satirlar)
                metin.AppendLine($"{satir.Ad} | {satir.Sonuc.Durum} | {satir.Sonuc.Mesaj}");
            Kaydet(metin.ToString());
        }

        private void SatirEkle(string ad, string durum, string mesaj, Color renk, bool baslik = false, IKontrol kontrol = null)
        {
            int satir = liste.RowCount++;
            liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var metinler = new[] { ad, durum, mesaj, "İşlem" };
            for (int i = 0; i < (baslik ? 4 : 3); i++)
            {
                liste.Controls.Add(new Label
                {
                    ForeColor = baslik ? SystemColors.ControlText : Color.Black,
                    Text = metinler[i],
                    AutoSize = true,
                    Dock = DockStyle.Fill,
                    MinimumSize = new Size(0, 38),
                    Margin = Padding.Empty,
                    Padding = new Padding(6),
                    BackColor = renk,
                    UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleLeft
                }, i, satir);
            }
            if (!baslik)
            {
                var buton = new Button { Text = "Onar", Dock = DockStyle.Fill, Enabled = Onarilabilir(kontrol) };
                buton.Click += async (s, e) => await Calistir(new[] { kontrol });
                liste.Controls.Add(buton, 3, satir);
            }
        }

        private bool ayarBekliyor;

        private void GenislikleriAyarla()
        {
            if (liste.ClientSize.Width <= 0) return;
            var genislikler = liste.GetColumnWidths();
            liste.SuspendLayout();
            try
            {
                foreach (Control kontrol in liste.Controls)
                {
                    if (!(kontrol is Label)) continue;
                    var sutun = liste.GetColumn(kontrol);
                    if (sutun >= 0 && sutun < genislikler.Length)
                        kontrol.MaximumSize = new Size(Math.Max(1, genislikler[sutun] - 2), 0);
                }
            }
            finally { liste.ResumeLayout(true); }
        }

    }
}
