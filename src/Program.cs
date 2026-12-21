using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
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
            ColumnCount = 4,
            RowCount = 0
        };
        private readonly Button kopyala = new Button { Text = "Kopyala", AutoSize = true, Enabled = false };
        private readonly Button bildir = new Button { Text = "Sorun bildir", AutoSize = true };
        private readonly Label bilgi = new Label { Text = "Teşhis çalışıyor…", AutoSize = true, Padding = new Padding(6) };
        private readonly Button hepsi = new Button { Text = "Hepsini onar", Enabled = false, AutoSize = true };
        private readonly Button iptal = new Button { Text = "İptal", Enabled = false, AutoSize = true };
        private readonly ProgressBar ilerleme = new ProgressBar { Style = ProgressBarStyle.Marquee };
        private readonly Oturum oturum;
        private CanliGunluk log = new CanliGunluk();
        private readonly EkranKoordinatoru ekran = new EkranKoordinatoru();
        private readonly Label adres = new Label { AutoSize = true, Text = "Ağ bilgileri okunuyor…", UseMnemonic = false };
        private readonly Button ac = new Button { Text = "Uzak desteği aç", AutoSize = true };
        private readonly Button kapat = new Button { Text = "Desteği kapat", AutoSize = true };
        private readonly System.Windows.Forms.Timer saat = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly UzakDestekOturumu uzakDestek;
        private int baglantiSayaci;

        private AnaPencere()
        {
            oturum = new Oturum(new WindowsOturumOrtami(), GunlugeYaz);
            void Kaydet(string mesaj) => oturum.Kaydet(mesaj);
            uzakDestek = new UzakDestekOturumu(logla => new WindowsSshOrtami(logla), Kaydet,
                WindowsSshOrtami.BaglantilariOku, () => new HttpLogAktarici(Manifest.Oku().logUrl),
                () => WindowsIdentity.GetCurrent().Name, Path.Combine(KorumaliDizin.Kok, "tunel-kod.txt"));
            uzakDestek.KodDegisti += DestekGoster;
            Disposed += (s, e) => uzakDestek.Dispose();
            Text = "KartOnar";
            ArayuzuKur();
            guncelle.Click += async (s, e) => await (ekran.HedefSurum == null ? SurumDenetle(true) : Guncelle());
            hepsi.Click += async (s, e) =>
            {
                if (!ekran.Bosta) return;
                if (anaIslem == AnaIslem.Tara) { await Calistir(null, Array.Empty<string>()); return; }
                if (anaIslem == AnaIslem.IdeAc)
                {
                    try { IdeAc(oturum.SonTeshis); }
                    catch (Exception hata) { MessageBox.Show(this, "IDE açılamadı. " + hata.Message, Text); }
                    return;
                }
                var adaylar = oturum.SonTeshis?.Satirlar.Where(x => x.TopluUygun).Select(x => x.Ad).ToArray();
                if (adaylar != null && adaylar.Length > 0) await Calistir(OnarimHedefi.Tumu(), adaylar);
            };
            iptal.Click += (s, e) =>
            {
                ekran.IptalEt();
                DurumuUygula();
                bilgi.Text = "İptal ediliyor…";
            };
            FormClosing += (s, e) =>
            {
                if (ekran.KapatmayiDene()) return;
                e.Cancel = true;
                if (!ekran.Token.CanBeCanceled) return;
                bilgi.Text = "İşlem durduktan sonra kapatabilirsiniz.";
            };
            ac.Click += async (s, e) =>
            {
                if (uzakDestek.Durum?.Acik == true) BaglantiyiGoster();
                else await DestegiDegistir(true);
            };
            kapat.Click += async (s, e) => await DestegiDegistir(false);
            saat.Tick += async (s, e) =>
            {
                if (uzakDestek.Durum?.Acik == true && ++baglantiSayaci >= 3)
                {
                    baglantiSayaci = 0;
                    uzakDestek.BaglantiyiYokla();
                }
                DestekGoster();
                if (ekran.TaramaGerekiyor(DateTime.Now, Enabled))
                {
                    await Calistir(null, Array.Empty<string>());
                }
                if (!ekran.DestekDegisiyor && (DateTime.Now >= sonrakiOkuma || uzakDestek.Durum?.Bitis <= DateTime.Now && uzakDestek.Durum.Bitis > sonOkuma))
                    await DurumOku();
            };
            FormClosed += (s, e) => { saat.Dispose(); akit.Dispose(); satirFontu.Dispose(); foreach (var yazi in yazilar) yazi.Dispose(); };
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(log.ToString()); geriBildirim.Text = "Kopyalandı."; }
                catch (System.Runtime.InteropServices.ExternalException) { geriBildirim.Text = "Pano meşgul."; }
            };
            gonder.Click += async (s, e) => await LogGonder();
            bildir.Click += (s, e) =>
            {
                if (!ekran.Bosta) return;
                try
                {
                    using (var pencere = new BildirPenceresi(BildirimHazirla()))
                        pencere.ShowDialog(this);
                }
                catch (Exception hata) { MessageBox.Show(this, "Bildirim hazırlanamadı: " + hata.Message, Text); }
            };
            Shown += async (s, e) =>
            {
                akit.Start();
                saat.Start();
                await Task.WhenAll(DurumOku(), Calistir(null, Array.Empty<string>()), SurumDenetle());
            };
        }

        private void GunlugeYaz(OturumLogu kayit) => log.Ekle(kayit);

        private DateTime sonOkuma, sonrakiOkuma;

        private async Task DurumOku()
        {
            if (uzakDestek.Okunuyor && !ekran.DestekDegisiyor) return;
            sonOkuma = DateTime.Now;
            sonrakiOkuma = sonOkuma.AddSeconds(15);
            await uzakDestek.Yenile();
            if (!IsDisposed) DestekGoster();
        }

        private async Task DestegiDegistir(bool baslat)
        {
            if (!ekran.Baslat(EkranIslemi.Destek, () => Onay(baslat ? "Eğitmenin bu bilgisayara yönetici olarak bağlanabilir. Yerel ağ ve internet üzerinden bağlantı açılacak. " +
                "Bağlantı için eğitmenin anahtarı gerekir. Destek iki saat sonra veya bilgisayar yeniden başladığında kapanır. " +
                "SSH ayarları ve yönetici anahtarları yedeklenip değiştirilecek. Mevcut SSH bağlantıları kesilebilir. " +
                "Bilgisayar adı, Windows hesap adı ve tünel adresi paylaşım sunucusuna gönderilir. Destek kodunu bilen herkes bu bilgileri 7 gün okuyabilir. " +
                "Kodu yalnızca eğitmeninle paylaş." :
                "Uzak destek kapatılırsa etkin bağlantılar kesilebilir.", baslat ? "Desteği aç" : "Desteği kapat"))) return;
            DurumuUygula();
            destekMesaji = baslat ? "Tünel hazırlanıyor…" : "Kapatılıyor…";
            if (baslat) BaglantiyiGoster();
            DestekGoster();
            geriBildirim.Text = "";
            bilgi.Text = GunlukSatiri.DestekBasladi(baslat);
            log.Ekle($"{DateTime.Now:s} {bilgi.Text}");
            try
            {
                var yenidenBaslat = await Task.Run(() =>
                {
                    // Açma fail-closed; kapatma acil yoldur, hazırlık hatasında uyarıyla sürer.
                    oturum.CalismaDiziniHazirla(yazan: baslat, yeniLogDosyasi: false);
                    return uzakDestek.Degistir(baslat);
                });
                if (IsDisposed) return;
                bilgi.Text = GunlukSatiri.DestekBitti(baslat);
                if (yenidenBaslat) MessageBox.Show(this, GunlukSatiri.WindowsBaslat, Text);
            }
            catch (Exception hata)
            {
                if (IsDisposed) return;
                bilgi.Text = "Uzak destek işlemi başarısız.";
                log.Ekle($"{DateTime.Now:s} {bilgi.Text} {hata.Message}");
                MessageBox.Show(this, hata.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed) await DurumOku();
                ekran.Bitir();
                if (!IsDisposed)
                {
                    DestekGoster();
                    if (!baslat && uzakDestek.Durum?.Acik != false) bilgi.Text = "Kapatma doğrulanamadı. Erişim açık olabilir.";
                    DurumuUygula();
                }
            }
        }

        private bool Sor(string mesaj) => (bool)Invoke(new Func<bool>(() =>
            MessageBox.Show(this, mesaj, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes));

        private async Task Calistir(OnarimHedefi hedef, string[] onayAdlari)
        {
            bool OnarimiOnayla()
            {
                var profil = oturum.SonTeshis?.Profil;
                var disk = oturum.SonTeshis?.Sistem == null ? null : oturum.SonTeshis.DiskDurumu(hedef, oturum.SonTeshis.Sistem);
                return profil != null && Onay($"{profil.Ad} • {profil.Kok}\n" +
                    $"{onayAdlari.Length} bileşen · " + string.Join(", ", onayAdlari) + " onarılsın mı?\n" +
                    (hedef.Hepsi ? "Onarım sırasında hataya düşen kontroller de onarılabilir.\n" : "") +
                    (disk?.Durum == Durum.Uyari ? "Uyarı: " + disk.Mesaj + "\n" : "") +
                    (hedef.Hepsi || hedef.TekKimlik == "arduino-ide" ?
                    "Çalışmanı kaydet. IDE onarılırsa özel kart adresleri, IDE ayarları ve önbellek yedeklenip sıfırlanır. Sketch dosyaların korunur." : ""), "Onar");
            }
            if (!ekran.Baslat(hedef == null ? EkranIslemi.Tara : EkranIslemi.Onar, () => hedef == null || OnarimiOnayla())) return;
            DurumuUygula();
            var bildirim = new List<string>();
            durumBasligi.Text = hedef == null ? "Kontrol ediliyor…" : "Onarılıyor…";
            hepsi.Text = "Bekle…";
            paylasim.Visible = sonLog != null;
            gonder.Text = "Günlüğü paylaş";
            gonder.Visible = false;
            log = new CanliGunluk(oturum.SonTeshis?.Manifest, ogrenci: true);
            oturum.LogSifirla(GunlugeYaz);
            gunluk.Clear();
            ozet.Clear();
            kopyala.Enabled = false;
            geriBildirim.Text = "";

            bilgi.Text = hedef == null ? "Teşhis çalışıyor…" : "Onarım hazırlanıyor…";
            try
            {
                await Task.Run(() =>
                {
                    oturum.CalismaDiziniHazirla(yazan: hedef != null, yeniLogDosyasi: true,
                        uyari: u => { lock (bildirim) bildirim.Add(u); });
                    if (hedef == null)
                        oturum.Tara(adim: AdimiGoster, guncellendi: s => Arayuzde(() => Listele(s.Satirlar)));
                    else
                    {
                        var sonuc = oturum.Onar(hedef, Sor, etkilesimli: true, ekran.Token,
                            baslayanKontrol: adim => IlerlemeGoster(() =>
                            {
                                durumBasligi.Text = $"Onarılıyor · Adım {adim.Sira}/{adim.Toplam}";
                                etkinAdim.Text = adim.Baslik;
                                etkinAdim.Visible = true;
                                Onariliyor(adim.Ad);
                            }),
                            adim: AdimiGoster,
                            indirme: IndirmeyiGoster,
                            kalpAtisi: sure => AdimiGoster(IlerlemeHesabi.GecenMetni(sure)),
                            teshisGuncellendi: s => Arayuzde(() => Listele(s.Satirlar)));
                        lock (bildirim) bildirim.AddRange(sonuc.Bildirimler);
                        if (sonuc.Durduruldu) ekran.IptalEt();
                    }
                });
                if (IsDisposed) return;

                // Sonuç ileti kutusunun iç içe ileti döngüsünde de eski ilerlemeyi engelle.
                ekran.TeshisSonucunuGoster();
                var sonucEkrani = new TeshisGorunumu(oturum.SonTeshis.Satirlar);
                anaIslem = sonucEkrani.Islem;
                hepsi.Text = sonucEkrani.Dugme;
                durumBasligi.Text = sonucEkrani.Baslik;
                DurumuUygula();
                bilgi.Text = ekran.Token.IsCancellationRequested ? GunlukSatiri.Durduruldu :
                    hedef == null ? "Teşhis tamamlandı." : "Onarım sonrası teşhis tamamlandı.";
                bilgi.Text += oturum.LogYolu == null ? " Log yazılamadı. Kopyalayın." : " Log kaydedildi.";
                if (hedef != null && !ekran.Token.IsCancellationRequested && sonucEkrani.Islem != AnaIslem.IdeAc)
                    bilgi.Text = (sonucEkrani.Satirlar.Any(TeshisGorunumu.Bekliyor) ?
                        "Veri aktarabilen başka bir USB kablosu dene." : "Uyarı ve hata satırlarını kontrol et.") + " Sorun sürerse eğitmeninden yardım iste.";
                if (bildirim.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, bildirim), Text);
            }
            catch (Exception hata)
            {

                if (IsDisposed) return;
                ekran.TeshisSonucunuGoster();
                durumBasligi.Text = "Kontrol gerekiyor";
                anaIslem = AnaIslem.Tara;
                hepsi.Text = "↻  Yeniden tara";
                DurumuUygula();
                bilgi.Text = "İşlem tamamlanamadı.";
                log.Ekle($"{DateTime.Now:s} {bilgi.Text} {hata.Message}");
                MessageBox.Show(this, hata.Message, Text);
            }
            finally
            {
                ekran.Bitir();
                if (!IsDisposed)
                {
                    ilerleme.Style = ProgressBarStyle.Marquee;
                    DurumuUygula();
                    etkinAdim.Visible = false;
                    GunluguAkit();
                    KuyrukGoster();
                }
            }
        }
    }
}
