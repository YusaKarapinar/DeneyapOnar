using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            var pencere = new AnaPencere();
            Application.Run(pencere);
            pencere.KapanistaGonder();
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

        private AnaPencere()
        {
            var ortam = new WindowsOturumOrtami();
            oturum = new Oturum(ortam, GunlugeYaz);
            otomatik = WindowsOturumOrtami.OtomatikGonderimOlustur(ortam.UygulamaSurumu);
            void Kaydet(string mesaj) => oturum.Kaydet(mesaj);
            uzakDestek = new UzakDestekOturumu(logla => new WindowsSshOrtami(logla), Kaydet,
                WindowsSshOrtami.BaglantilariOku, () => new HttpLogAktarici(Manifest.Oku().logUrl),
                WindowsAtolye.Hesap, Path.Combine(KorumaliDizin.Kok, "tunel-kod.txt"),
                DestekAdimi, DestekIndirmesi, WindowsAtolye.Dosya.Oku, WindowsAtolye.Duyuru);
            uzakDestek.GorunumDegisti += DestekGoster;
            Disposed += (s, e) => uzakDestek.Dispose();
            Text = "KartOnar";
            Icon = UygulamaSimgesi;
            AtolyeyiGoster(WindowsAtolye.Dosya.Oku());
            ArayuzuKur();
            TaramaSatirlariniGoster();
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
            numaraDugmesi.Click += (s, e) => NumarayiGir();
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
                var yoklama = uzakDestek.Yokla(DateTime.Now, ekran.DestekDegisiyor);
                DestekGoster();
                if (ekran.TaramaGerekiyor(DateTime.Now, Enabled))
                    await Calistir(null, Array.Empty<string>(), aygitTaramasi: true);
                await yoklama;
            };
            FormClosed += (s, e) => windowsKapaniyor = e.CloseReason == CloseReason.WindowsShutDown;
            FormClosed += (s, e) => TakilmalariYaz();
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
                    using (var pencere = new BildirPenceresi(BildirimHazirla(), Font))
                        pencere.ShowDialog(this);
                }
                catch (Exception hata) { MessageBox.Show(this, "Bildirim hazırlanamadı: " + hata.Message, Text); }
            };
            Shown += async (s, e) =>
            {
                acilis?.Isaretle("pencere");
                akit.Start();
                saat.Start();
                await Task.WhenAll(uzakDestek.Yenile(DateTime.Now), Calistir(null, Array.Empty<string>()), SurumDenetle());
                if (!IsDisposed) AcilistaGonder();
            };
        }

        private void GunlugeYaz(OturumLogu kayit) => log.EkranaEkle(kayit);

        private async Task DestegiDegistir(bool baslat, bool yalnizTunel = false)
        {
            var sure = new SureKaydi(yalnizTunel ? "Tünel denemesi" : baslat ? "Uzak destek açılışı" : "Uzak destek kapanışı");
            BilesenSorgusu bilesen = null;
            if (!ekran.Baslat(EkranIslemi.Destek, () =>
            {
                if (baslat && !yalnizTunel) bilesen = uzakDestek.BilesenSorgula();
                return yalnizTunel
                    ? Onay("Eğitmenin internet üzerinden yönetici olarak bağlanabilecek. Bilgisayar adı, Windows hesap adı, tünel adresi, atölye numarası, kurulum kimliği ve kapanış zamanı paylaşım sunucusuna gönderilir. " +
                        "Destek kodunu bilen herkes bu bilgileri 7 gün okuyabilir. Yerel bağlantı ve kalan süre değişmez.", "Yeniden dene")
                    : Onay(baslat ? "Eğitmenin bu bilgisayara yönetici olarak bağlanabilir. Yerel ağ ve internet üzerinden bağlantı açılacak. " +
                    "Bağlantı için eğitmenin anahtarı gerekir. Destek iki saat sonra veya bilgisayar yeniden başladığında kapanır. " +
                    "SSH ayarları ve yönetici anahtarları yedeklenip değiştirilecek. Mevcut SSH bağlantıları kesilebilir. " +
                    "Bilgisayar adı, Windows hesap adı, tünel adresi, atölye numarası, kurulum kimliği ve kapanış zamanı paylaşım sunucusuna gönderilir. Destek kodunu bilen herkes bu bilgileri 7 gün okuyabilir. " +
                    "Destek açıkken aynı yerel ağdaki cihazlar da tünel adresi dışındaki bu bilgileri görebilir. " +
                    "Kodu yalnızca eğitmeninle paylaş." :
                    "Uzak destek kapatılırsa etkin bağlantılar kesilebilir.", baslat ? "Desteği aç" : "Desteği kapat");
            })) return;
            sure.Isaretle("onay");
            DurumuUygula();
            log.Adlandir(oturum.SonTeshis?.Manifest);
            destekMesaji = baslat ? "Çalışma dizini hazırlanıyor…" : "Kapatılıyor…";
            if (baslat) BaglantiyiGoster();
            DestekGoster();
            geriBildirim.Text = "";
            bilgi.Text = yalnizTunel ? "Tünel yeniden deneniyor…" : GunlukSatiri.DestekBasladi(baslat);
            log.Ekle($"{DateTime.Now:s} {bilgi.Text}");
            // İleti kutusu, gerçek destek durumu ekrana yazıldıktan sonra açılır.
            Action ileti = null;
            try
            {
                var yenidenBaslat = await Task.Run(() =>
                {
                    if (!yalnizTunel)
                    {
                        // Sorgu bitmeden klasör hazırlığı dahil hiçbir şey değişmez.
                        if (bilesen != null)
                        {
                            bilesen.Bekle();
                            sure.Isaretle("bileşen sorgusu");
                        }
                        // Kapatma acil yoldur, hazırlık hatasında uyarıyla sürer.
                        oturum.CalismaDiziniHazirla(yazan: baslat, yeniLogDosyasi: false);
                        sure.Isaretle("klasör");
                        return uzakDestek.Degistir(baslat, sure.Isaretle, bilesen);
                    }
                    // Tam hazırlık eski SSH görevlerini taşıyabilir. Mevcut dizinleri yalnız doğrula.
                    KorumaliDizin.Dogrula(KorumaliDizin.Kok);
                    KorumaliDizin.Dogrula(KorumaliDizin.LogDizini);
                    KorumaliDizin.Dogrula(Path.Combine(KorumaliDizin.Kok, "cache"));
                    KorumaliDizin.Dogrula(Path.Combine(KorumaliDizin.Kok, "kapat.ps1"));
                    uzakDestek.TuneliYenidenDene(sure.Isaretle);
                    return false;
                });
                if (IsDisposed) return;
                bilgi.Text = yalnizTunel ? "Tünel denemesi tamamlandı." : GunlukSatiri.DestekBitti(baslat);
                if (yenidenBaslat) ileti = () => MessageBox.Show(this, GunlukSatiri.WindowsBaslat, Text);
            }
            catch (Exception hata)
            {
                if (IsDisposed) return;
                bilgi.Text = "Uzak destek işlemi başarısız.";
                log.Ekle($"{DateTime.Now:s} {bilgi.Text} {hata.Message}");
                ileti = () => MessageBox.Show(this, hata.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    DestekMesaji("Destek durumu okunuyor…");
                    await uzakDestek.Yenile(DateTime.Now);
                    _ = DestekSuresiniYaz(sure, kodBekle: baslat);
                    TakilmalariYaz();
                }
                ekran.Bitir();
                if (!IsDisposed)
                {
                    ilerleme.Style = ProgressBarStyle.Marquee;
                    DestekGoster();
                    if (!baslat && uzakDestek.Durum?.Acik != false) bilgi.Text = "Kapatma doğrulanamadı. Erişim açık olabilir.";
                    DurumuUygula();
                }
            }
            if (!IsDisposed) ileti?.Invoke();
        }

        private bool Sor(string mesaj) => (bool)Invoke(new Func<bool>(() =>
            Onay(mesaj, "Devam et")));

        private async Task Calistir(OnarimHedefi hedef, string[] onayAdlari, bool aygitTaramasi = false)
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
            if (!ekran.Baslat(hedef == null ? EkranIslemi.Tara : EkranIslemi.Onar, () => hedef == null || OnarimiOnayla(),
                aygitTaramasi, oturum.LogYolu, paylasilanYol, sonLog)) return;
            DurumuUygula();
            var bildirim = new List<string>();
            durumBasligi.Text = hedef == null ? "Kontrol ediliyor…" : "Onarılıyor…";
            hepsi.Text = "Bekle…";
            paylasim.Visible = sonLog != null;
            gonder.Text = "Günlüğü paylaş";
            gonder.Visible = false;
            if (!ekran.GunluguSurdur)
            {
                log = new CanliGunluk(oturum.SonTeshis?.Manifest, ogrenci: true);
                oturum.LogSifirla(GunlugeYaz);
                TeknikGorunumuTemizle();
                ozet.Clear();
            }
            if (hedef == null) TaramaSatirlariniGoster();
            kopyala.Enabled = false;
            geriBildirim.Text = "";

            bilgi.Text = hedef == null ? "Teşhis çalışıyor…" : "Onarım hazırlanıyor…";
            try
            {
                await Task.Run(() =>
                {
                    oturum.CalismaDiziniHazirla(yazan: hedef != null, yeniLogDosyasi: !ekran.GunluguSurdur || oturum.LogYolu == null,
                        uyari: u => { lock (bildirim) bildirim.Add(u); }, adim: AdimiGoster);
                    acilis?.Isaretle("klasör");
                    OtomatikGonderimeEkle();
                    if (ekran.GunluguSurdur) oturum.Kaydet("Aygıt değişikliği algılandı, yeniden taranıyor.");
                    if (hedef == null)
                        oturum.Tara(adim: AdimiGoster, guncellendi: s => Arayuzde(() => Listele(s.Satirlar)),
                            kontrolDegisti: KontroluGoster);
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
                            indirme: OnarimIndirmesi,
                            kalpAtisi: sure => AdimiGoster(IlerlemeHesabi.GecenMetni(sure)),
                            teshisGuncellendi: s => Arayuzde(() => Listele(s.Satirlar)),
                            kontrolDegisti: KontroluGoster);
                        lock (bildirim) bildirim.AddRange(sonuc.Bildirimler);
                        if (sonuc.Durduruldu) ekran.IptalEt();
                    }
                    // İleti kutusunda geçen süre taramaya sayılmaz.
                    acilis?.Isaretle("tarama");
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
                if (ekran.OnarimGunlugu && !ekran.Token.IsCancellationRequested && sonucEkrani.Islem != AnaIslem.IdeAc)
                    bilgi.Text = "Uyarı ve hata satırlarını kontrol et. Sorun sürerse eğitmeninden yardım iste.";
                if (bildirim.Count > 0) MessageBox.Show(this, string.Join(Environment.NewLine, bildirim), Text);
            }
            catch (Exception hata)
            {

                if (IsDisposed) return;
                ekran.TeshisSonucunuGoster();
                // Bekleyen veya çalışan görünen satır kalmasın.
                Listele(oturum.SonTeshis?.Satirlar ?? Array.Empty<TeshisSatiri>());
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
                    AcilisSuresiniYaz();
                    TakilmalariYaz();
                    GunluguAkit();
                    KuyrukGoster();
                    AtolyeyiGoster(WindowsAtolye.Dosya.Oku());
                }
            }
        }
    }
}
