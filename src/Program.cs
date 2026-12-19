using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeneyapOnar
{
    internal sealed partial class AnaPencere : Form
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
            ColumnCount = 3,
            RowCount = 0
        };
        private readonly Button kopyala = new Button { Text = "Logu kopyala", AutoSize = true, Enabled = false };
        private readonly Button bildir = new Button { Text = "Sorun bildir", AutoSize = true };
        private readonly Label bilgi = new Label { Text = "Teşhis çalışıyor…", AutoSize = true, Padding = new Padding(6) };
        private readonly Button hepsi = new Button { Text = "Hepsini onar", Enabled = false, AutoSize = true };
        private readonly Button iptal = new Button { Text = "İptal", Enabled = false, AutoSize = true };
        private readonly ProgressBar ilerleme = new ProgressBar { Style = ProgressBarStyle.Marquee };
        private CanliGunluk log = new CanliGunluk();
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
            ArayuzuKur();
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
            ac.Click += async (s, e) => await DestegiDegistir(true);
            kapat.Click += async (s, e) => await DestegiDegistir(false);
            saat.Tick += async (s, e) =>
            {
                if (destek != null) adres.Text = destek.Metin;
                if (DateTime.Now.Second % 15 == 0 && !destekIslem) await DurumOku();
            };
            FormClosed += (s, e) => { saat.Dispose(); akit.Dispose(); };
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(log.ToString()); geriBildirim.Text = "Kopyalandı."; }
                catch (System.Runtime.InteropServices.ExternalException) { geriBildirim.Text = "Pano meşgul."; }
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
            Shown += async (s, e) =>
            {
                akit.Start();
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
            OnarDugmeleriniAyarla(false);
            hepsi.Enabled = ac.Enabled = kapat.Enabled = bildir.Enabled = false;
            ilerleme.Visible = true;
            geriBildirim.Text = "";
            bilgi.Text = baslat ? "Uzak destek açılıyor…" : "Uzak destek kapatılıyor…";
            log.Ekle($"{DateTime.Now:s} {bilgi.Text}");
            try
            {
                var islem = new UzakDestek(mesaj =>
                {
                    Kaydet(mesaj);
                    if (mesaj.Length <= 80 && !mesaj.Contains("•") && !mesaj.Contains("\n"))
                        AdimiGoster(mesaj);
                });
                await Task.Run(() =>
                {
                    var oncekiYol = logYolu;
                    logYolu = null;
                    // Açma fail-closed; kapatma acil yoldur, hazırlık hatasında uyarıyla sürer.
                    var hazirlik = new List<string>();
                    if (Hazirlik.Calistir(() => hazirlik = KorumaliDizin.Hazirla(), baslat, Kaydet))
                        logYolu = oncekiYol;
                    hazirlik.ForEach(Kaydet);
                    if (baslat) islem.Ac(); else islem.Kapat();
                    Kaydet(baslat ? "Uzak destek açıldı." : "Uzak destek kapatıldı.");
                });
                bilgi.Text = baslat ? "Uzak destek açıldı." : "Uzak destek kapatıldı.";
                if (islem.YenidenBaslat) MessageBox.Show(this, "Windows yeniden başlatılmalı.", Text);
            }
            catch (Exception hata)
            {
                bilgi.Text = "Uzak destek işlemi başarısız.";
                log.Ekle($"{DateTime.Now:s} {bilgi.Text} {hata.Message}");
                MessageBox.Show(this, hata.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                await DurumOku();
                destekIslem = false;
                OnarDugmeleriniAyarla(true);
                ac.Enabled = kapat.Enabled = bildir.Enabled = true;
                hepsi.Enabled = toplu;
                ilerleme.Visible = false;
            }
        }

        private static bool Onarilabilir(IKontrol k) => k is IdeKontrol || k is PaketKontrol || k is PortKontrol || k is SurucuKontrol;

        private bool Sor(string mesaj) => (bool)Invoke(new Func<bool>(() =>
            MessageBox.Show(this, mesaj, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes));

        private void Kaydet(string mesaj) => Kaydet(mesaj, false);

        private void Kaydet(string mesaj, bool onarimHatasi)
        {
            var satir = $"{DateTime.Now:s} {mesaj}";
            log.Ekle(satir, onarimHatasi);
            if (logYolu == null) return;
            try { File.AppendAllText(logYolu, satir + Environment.NewLine, Encoding.UTF8); }
            catch (Exception hata)
            {
                log.Ekle("Log yazılamadı: " + hata.Message);
                logYolu = null;
            }
        }

        private async Task Calistir(IKontrol[] secim)
        {
            if (dur != null || destekIslem) return;
            if (secim.Length > 0 && !Sor($"{profil.Ad} • {profil.Kok}\n" +
                string.Join(", ", secim.Select(k => k.Ad)) + " onarılsın mı?\n" +
                "IDE onarımında ayarlar ve önbellek yedeklenip sıfırlanır.")) return;
            dur = new CancellationTokenSource();
            OnarDugmeleriniAyarla(false);
            ac.Enabled = kapat.Enabled = hepsi.Enabled = bildir.Enabled = false;
            ilerleme.Visible = true;
            iptal.Enabled = secim.Length > 0;
            var bildirim = new List<string>();
            log = new CanliGunluk(manifest);
            gunluk.Clear();
            ozet.Clear();
            kopyala.Enabled = false;
            geriBildirim.Text = "";
            bilgi.Text = secim.Length == 0 ? "Teşhis çalışıyor…" : "Onarım hazırlanıyor…";
            try
            {
                await Task.Run(() =>
                {
                    var hazirlik = new List<string>();
                    var dizin = Path.Combine(KorumaliDizin.Kok, "logs");
                    logYolu = null;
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
                            Arayuzde(() => Onariliyor(kontrol.Ad));
                            var sid = profil.Sid;
                            try
                            {
                                if (WindowsProfil.Bul(Kaydet).Sid != sid)
                                    throw new InvalidOperationException("Konsol kullanıcısı değişti.");
                                Onarim.Calistir(kontrol, onarim, dur.Token, ad =>
                                {
                                    Kaydet(ad);
                                    AdimiGoster(ad);
                                });
                            }
                            catch (OperationCanceledException) { dur.Cancel(); }
                            catch (Exception hata)
                            {
                                Kaydet(kontrol.Ad + " • " + hata.Message, true);
                                bildirim.Add(kontrol.Ad + " • " + hata.Message);
                            }
                            Yenile();
                            if (onarim.YenidenBaslat)
                            {
                                bildirim.Add("Bilgisayarı yeniden başlatın.");
                                break;
                            }
                            if (profil?.Sid != sid || manifest == null) break;
                        }
                        if (dur.IsCancellationRequested) bildirim.Add("Onarım durduruldu.");
                        foreach (var mesaj in bildirim) Kaydet(mesaj);
                    }
                });
                if (IsDisposed) return;
                hepsi.Enabled = satirlar.Any(x => Onarilabilir(x.Kontrol) && x.Sonuc.Durum == Durum.Hata);
                bilgi.Text = dur.IsCancellationRequested ? "Onarım durduruldu." :
                    secim.Length == 0 ? "Teşhis tamamlandı." : "Onarım sonrası teşhis tamamlandı.";
                bilgi.Text += logYolu == null ? " Log yazılamadı. Logu kopyalayın." : " Log kaydedildi.";
                if (bildirim.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, bildirim), Text);
            }
            catch (Exception hata)
            {
                bilgi.Text = "İşlem tamamlanamadı.";
                log.Ekle($"{DateTime.Now:s} {bilgi.Text} {hata.Message}");
                MessageBox.Show(this, hata.Message, Text);
            }
            finally
            {
                OnarDugmeleriniAyarla(true);
                ac.Enabled = kapat.Enabled = bildir.Enabled = true;
                GunluguAkit();
                ilerleme.Visible = iptal.Enabled = false;
                dur.Dispose();
                dur = null;
            }
        }

        private void Yenile()
        {
            AdimiGoster("Kurulum denetleniyor…");
            var metin = new StringBuilder();
            satirlar = Teshis.Tara(metin, out profil, out manifest);
            foreach (var satir in satirlar)
                metin.AppendLine($"{satir.Ad} | {satir.Sonuc.Durum} | {satir.Sonuc.Mesaj}");
            Kaydet(metin.ToString());
            var sonuc = satirlar;
            Arayuzde(() => Listele(sonuc));
        }
    }
}
