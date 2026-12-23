using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace KartOnar
{
    public sealed class TeshisSatiri
    {
        public string Kimlik { get; }
        public string Ad { get; }
        public Sonuc Sonuc { get; }
        public IKontrol Kontrol { get; }
        public KontrolBolumu Bolum => Kontrol?.Bolum ?? (Kimlik == "sistem" ? KontrolBolumu.Sistem : KontrolBolumu.Kurulum);
        public bool KartBekliyor { get; }
        public bool TopluUygun => Kontrol?.Onarilabilir == true && Sonuc?.TopluOnarimIcinUygun == true;

        public TeshisSatiri(string ad, Sonuc sonuc, IKontrol kontrol = null, string kimlik = null)
        {
            Ad = ad;
            Sonuc = sonuc;
            Kontrol = kontrol;
            Kimlik = kontrol?.Kimlik ?? kimlik ?? ad;
            KartBekliyor = Kimlik == "port" && sonuc?.TopluAtlamaNedeni == PortKontrol.KartYok;
        }
    }

    public sealed class TeshisSonucu
    {
        public IReadOnlyList<TeshisSatiri> Satirlar { get; }
        public Profil Profil { get; }
        public Manifest Manifest { get; }
        public SistemBilgisi Sistem { get; }
        public Sonuc DiskDurumu(OnarimHedefi hedef, SistemBilgisi bilgi) =>
            new DiskKontrol(bilgi.Diskler, hedef.Hepsi
                ? Satirlar.Where(s => s.TopluUygun).Select(s => s.Kimlik)
                : new[] { hedef.TekKimlik }).Calistir();

        public bool TopluOnarilabilir => Satirlar.Any(s => s.TopluUygun);

        public TeshisSonucu(IReadOnlyList<TeshisSatiri> satirlar, Profil profil, Manifest manifest, SistemBilgisi bilgi)
        {
            Sistem = bilgi;
            Satirlar = satirlar;
            Profil = profil;
            Manifest = manifest;
        }
    }

    public sealed class OnarimHedefi
    {
        public bool Hepsi { get; }
        public string TekKimlik { get; }

        private OnarimHedefi(bool hepsi, string tekKimlik)
        {
            Hepsi = hepsi;
            TekKimlik = tekKimlik;
        }

        public static OnarimHedefi Tumu() => new OnarimHedefi(true, null);

        public static OnarimHedefi Tek(string kimlik)
        {
            if (string.IsNullOrWhiteSpace(kimlik)) throw new ArgumentException("Onarım hedefi boş olamaz.", nameof(kimlik));
            return new OnarimHedefi(false, kimlik);
        }
    }

    public readonly struct OnarimAdimi
    {
        public string Ad { get; }
        public int Sira { get; }
        public int Toplam { get; }
        public string Baslik => $"Adım {Sira}/{Toplam} · {Ad}";
        public string KonsolSatiri => $"[{Sira}/{Toplam}] {Ad}";

        public OnarimAdimi(string ad, int sira, int toplam)
        {
            Ad = ad;
            Sira = sira;
            Toplam = toplam;
        }
    }

    public sealed class OnarimOturumSonucu
    {
        public TeshisSonucu SonTeshis { get; }
        public bool HataVar { get; }
        public bool YenidenBaslat { get; }
        public bool Durduruldu { get; }
        public IReadOnlyList<string> Bildirimler { get; }

        public OnarimOturumSonucu(TeshisSonucu sonTeshis, bool hataVar, bool yenidenBaslat,
            bool durduruldu, IReadOnlyList<string> bildirimler)
        {
            SonTeshis = sonTeshis;
            HataVar = hataVar;
            YenidenBaslat = yenidenBaslat;
            Durduruldu = durduruldu;
            Bildirimler = bildirimler;
        }
    }

    public readonly struct OturumLogu
    {
        public string Satir { get; }
        public bool OnarimHatasi { get; }
        public bool Ozetle { get; }
        public bool YalnizOzet { get; }

        internal string Giris { get; }
        internal IReadOnlyList<TeshisSatiri> Teshis { get; }

        internal OturumLogu(string giris, IReadOnlyList<TeshisSatiri> teshis, bool ozetle = true)
            : this(giris, ozetle: ozetle)
        {
            Giris = giris;
            Teshis = teshis;
            Satir = GunlukKaydi.Tarama(giris, teshis);
        }

        internal OturumLogu OzeteAl() => new OturumLogu(this);

        private OturumLogu(OturumLogu kayit)
            : this(kayit.Satir, yalnizOzet: true)
        {
            Giris = kayit.Giris;
            Teshis = kayit.Teshis;
        }

        public OturumLogu(string satir, bool onarimHatasi = false, bool ozetle = true, bool yalnizOzet = false)
        {
            Giris = null;
            Teshis = null;
            Satir = satir;
            OnarimHatasi = onarimHatasi;
            Ozetle = ozetle;
            YalnizOzet = yalnizOzet;
        }
    }

    public interface IOturumOrtami
    {
        string MakineAdi { get; }
        string UygulamaSurumu { get; }
        string LogDizini { get; }
        DateTime Simdi();
        /// <summary>adim, uzun sürebilen hazırlık adımını ekrana bildirir; günlüğe yazılmaz.</summary>
        ZamanliGunluk CalismaDiziniHazirla(Action<string> adim);
        Profil ProfilBul(Action<string> log);
        Manifest ManifestOku();
        KutuphaneKontrol Kutuphaneler(Profil profil, Manifest manifest, ISistem sistem);
        ISistem SistemOlustur(Manifest manifest, Profil profil, bool teshis);
        (IKomut Komut, IOnarimOrtami Ortam) OnarimOlustur(Profil profil, Action<string> log, CancellationToken iptal);
        void DosyayaEkle(string yol, string satir);
    }

    public sealed class Oturum
    {
        private const string LogTarihi = "yyyyMMdd-HHmmss-fff";

        internal static string LogAdi(DateTime zaman) =>
            zaman.ToString(LogTarihi, CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".log";

        internal static bool OturumLogu(string ad)
        {
            int n = LogTarihi.Length;
            return ad.Length == n + 1 + 32 + 4 && ad[n] == '-' && ad.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
                && DateTime.TryParseExact(ad.Substring(0, n), LogTarihi, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                && Guid.TryParseExact(ad.Substring(n + 1, 32), "N", out _);
        }

        internal const string DizinHazirlaniyor = "Çalışma klasörü hazırlanıyor…";
        internal const string SshTasiniyor = "Eski uzak destek ayarları taşınıyor. Bir dakika kadar sürebilir…";
        internal const string ProfilDegisti = "Konsol kullanıcısı değişti.";
        internal const string ManifestOkunamadi = "Manifest okunamadı; onarım durduruldu.";

        private readonly IOturumOrtami ortam;
        private readonly StringBuilder bellekLog = new StringBuilder();
        private readonly Action<string> logHatasi;
        private Action<OturumLogu> logDinleyici;

        internal string UygulamaSurumu => ortam.UygulamaSurumu;
        private string logYolu;
        public string LogYolu { get { lock (bellekLog) return logYolu; } }
        public TeshisSonucu SonTeshis { get; private set; }
        public string LogMetni { get { lock (bellekLog) return bellekLog.ToString(); } }

        public Oturum(IOturumOrtami ortam, Action<OturumLogu> logDinleyici = null, Action<string> logHatasi = null)
        {
            this.ortam = ortam ?? throw new ArgumentNullException(nameof(ortam));
            this.logDinleyici = logDinleyici;
            this.logHatasi = logHatasi;
        }

        public void LogSifirla(Action<OturumLogu> dinleyici)
        {
            lock (bellekLog)
            {
                bellekLog.Clear();
                logYolu = null;
                logDinleyici = dinleyici;
            }
        }

        public string Kaydet(string mesaj, bool onarimHatasi = false, bool ozetle = true)
        {
            var kayit = new OturumLogu(GunlukKaydi.Damgala(ortam.Simdi(), mesaj, onarimHatasi), onarimHatasi, ozetle);
            Kaydet(kayit);
            return kayit.Satir;
        }

        private void Kaydet(OturumLogu kayit)
        {
            Action<OturumLogu> dinleyici;
            string uyari = null;
            lock (bellekLog)
            {
                dinleyici = logDinleyici;
                bellekLog.AppendLine(kayit.Satir);
                var yol = logYolu;
                if (yol != null)
                {
                    try { ortam.DosyayaEkle(yol, kayit.Satir + Environment.NewLine); }
                    catch (Exception hata)
                    {
                        if (logYolu == yol)
                        {
                            logYolu = null;
                            uyari = GunlukSatiri.LogHatasi(hata.Message);
                            bellekLog.AppendLine(uyari);
                        }
                    }
                }
            }
            dinleyici?.Invoke(kayit);
            if (uyari != null)
            {
                dinleyici?.Invoke(new OturumLogu(uyari));
                logHatasi?.Invoke(uyari);
            }
        }

        /// <summary>
        /// Güvenli çalışma dizini hazırlığı: yazan=true fail-closed, yazan=false uyarıyla logsuz sürer.
        /// OperationCanceledException yutulmaz.
        /// </summary>
        public bool CalismaDiziniHazirla(bool yazan, bool yeniLogDosyasi = true, Action<string> uyari = null,
            Action<string> adim = null)
        {
            try
            {
                string yol;
                lock (bellekLog)
                {
                    yol = logYolu;
                    logYolu = null;
                }
                // Hazırlık uzun sürebilir; kilit altında çalışırsa kayıt yazan arayüzü dondurur.
                adim?.Invoke(DizinHazirlaniyor);
                var hazirlik = ortam.CalismaDiziniHazirla(adim);
                if (yeniLogDosyasi) yol = Path.Combine(ortam.LogDizini, LogAdi(ortam.Simdi()));
                lock (bellekLog) logYolu = yol;
                if (hazirlik != null)
                    foreach (var x in hazirlik) Kaydet(new OturumLogu(GunlukKaydi.Damgala(x.Zaman, x.Satir)));
                return true;
            }
            catch (Exception hata) when (!(hata is OperationCanceledException))
            {
                if (yazan)
                    throw new InvalidOperationException(
                        "Güvenli çalışma dizini hazırlanamadı; işlem yapılmadı. " + hata.Message, hata);
                var mesaj = GunlukSatiri.DizinHatasi(hata.Message);
                Kaydet(mesaj);
                uyari?.Invoke(mesaj);
                return false;
            }
        }

        public TeshisSonucu Tara(Action<string> adim = null, bool ozetle = true, Action<TeshisSonucu> guncellendi = null,
            Action<TaramaAdimi> kontrolDegisti = null)
        {
            var sonuc = TaraIc(adim, kontrolDegisti);
            SonTeshis = sonuc.Teshis;
            TeshisKaydet(sonuc, ozetle);
            guncellendi?.Invoke(sonuc.Teshis);
            return sonuc.Teshis;
        }

        /// <summary>Takılı kartı dener ve sonuç cümlesini döndürür. Karttaki kod silinir.</summary>
        /// <param name="port">Null ise takılı tek kart denenir.</param>
        internal string KartDene(string port, KartDenemesi.SeriSoru sor, Action<string> adim, CancellationToken iptal)
        {
            var profil = ortam.ProfilBul(s => Kaydet(s));
            var manifest = ortam.ManifestOku();
            var araclar = ortam.OnarimOlustur(profil, s => Kaydet(s), iptal);
            return new KartDenemesi(profil, manifest, ortam.SistemOlustur(manifest, profil, teshis: false),
                araclar.Komut, araclar.Ortam, sor, adim).Calistir(port, iptal);
        }

        private OturumLogu TeshisKaydet((TeshisSonucu Teshis, string Giris) sonuc, bool ozetle)
        {
            var kayit = new OturumLogu(GunlukKaydi.Damgala(ortam.Simdi(), sonuc.Giris), sonuc.Teshis.Satirlar, ozetle);
            Kaydet(kayit);
            return kayit;
        }

        private (TeshisSonucu Teshis, string Giris) TaraIc(Action<string> adim, Action<TaramaAdimi> kontrolDegisti)
        {
            adim?.Invoke("Kurulum denetleniyor…");
            var metin = new StringBuilder();
            var satirlar = new List<TeshisSatiri>();
            Profil profil = null;
            Manifest manifest = null;
            SistemBilgisi bilgi = null;
            var saat = System.Diagnostics.Stopwatch.StartNew();
            var sureler = new List<string>();
            long onceki = 0;
            void Olc(string ad, string ayrinti = null)
            {
                long simdi = saat.ElapsedMilliseconds;
                sureler.Add($"{ad} {simdi - onceki} ms" + (ayrinti == null ? "" : " (" + ayrinti + ")"));
                onceki = simdi;
            }
            void Basladi(string kimlik, string ad) => kontrolDegisti?.Invoke(new TaramaAdimi(kimlik, ad));
            void SatirEkle(TeshisSatiri satir)
            {
                satirlar.Add(satir);
                kontrolDegisti?.Invoke(new TaramaAdimi(satir));
            }
            try
            {
                metin.AppendLine(GunlukSatiri.TaramaBasligi(ortam.MakineAdi, ortam.UygulamaSurumu));
                profil = ortam.ProfilBul(mesaj => metin.AppendLine(mesaj));
                Olc("profil");
                metin.AppendLine(GunlukSatiri.HedefKullanici(profil.Ad, profil.Kok));
                if (profil.YoneticiyeDonuldu)
                    SatirEkle(new TeshisSatiri("Profil", new Sonuc(Durum.Uyari,
                        $"Konsol kullanıcısı belirlenemedi. Yönetici profili kullanılıyor: {profil.Ad} • {profil.Kok}")));
                manifest = ortam.ManifestOku();
                var sistem = ortam.SistemOlustur(manifest, profil, teshis: true);
                var kontroller = Kontroller.Olustur(sistem, manifest, ortam.Kutuphaneler(profil, manifest, sistem));
                Olc("hazırlık");
                void Ekle(IKontrol kontrol)
                {
                    Basladi(kontrol.Kimlik, kontrol.Ad);
                    Sonuc sonuc;
                    try { sonuc = kontrol.Calistir(); }
                    catch (Exception hata) { sonuc = new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message); }
                    Olc(kontrol.Ad, (kontrol as KutuphaneKontrol)?.SureAyrintisi);
                    SatirEkle(new TeshisSatiri(kontrol.Ad, sonuc, kontrol));
                }
                foreach (var kontrol in kontroller) Ekle(kontrol);
                Basladi("sistem", "Sistem");
                bilgi = sistem.SistemBilgisiOku();
                Olc("Sistem");
                SatirEkle(new TeshisSatiri("Sistem", new Sonuc(Durum.Bilgi, bilgi.Ozet), kimlik: "sistem"));
                Ekle(new DiskKontrol(bilgi.Diskler, satirlar.Where(s => s.TopluUygun).Select(s => s.Kimlik)));
                Ekle(new CakisimKontrol(sistem));
            }
            catch (Exception hata)
            {
                satirlar.Add(new TeshisSatiri("Teşhis", new Sonuc(Durum.Hata, "Teşhis tamamlanamadı: " + hata.Message)));
            }
            sureler.Add($"toplam {saat.ElapsedMilliseconds} ms");
            metin.AppendLine(GunlukSatiri.Sure("Tarama", sureler.ToArray()));
            return (new TeshisSonucu(satirlar, profil, manifest, bilgi), metin.ToString());
        }

        public OnarimOturumSonucu Onar(
            OnarimHedefi hedef,
            Func<string, bool> sor,
            bool etkilesimli,
            CancellationToken iptal,
            Action<OnarimAdimi> baslayanKontrol = null,
            Action<string> adim = null,
            Action<string> mesaj = null,
            Action<TeshisSonucu> teshisGuncellendi = null,
            bool iptaliYay = false,
            Action<IndirmeDurumu> indirme = null, Action<TimeSpan> kalpAtisi = null,
            Action<TaramaAdimi> kontrolDegisti = null)
        {
            if (hedef == null) throw new ArgumentNullException(nameof(hedef));
            if (SonTeshis == null) Tara(adim, ozetle: false, guncellendi: teshisGuncellendi, kontrolDegisti: kontrolDegisti);
            var bildirimler = new List<string>();
            if (SonTeshis.Manifest == null || SonTeshis.Profil == null)
                return new OnarimOturumSonucu(SonTeshis, true, false, false, bildirimler);

            Kaydet(GunlukSatiri.OnarimBasligi(ortam.UygulamaSurumu, ortam.MakineAdi, SonTeshis.Profil.Ad, SonTeshis.Profil.Kok));

            void Log(string s) { Kaydet(s); mesaj?.Invoke(s); }
            var atlamaBildirilenler = new HashSet<string>();
            var denenenler = new HashSet<string>();
            TeshisSatiri Siradaki(out int sonraki)
            {
                sonraki = 0;
                if (!hedef.Hepsi)
                    return SonTeshis.Satirlar.FirstOrDefault(s => s.Kontrol?.Onarilabilir == true && s.Kimlik == hedef.TekKimlik);
                TeshisSatiri ilk = null;
                foreach (var satir in SonTeshis.Satirlar)
                {
                    if (satir.Kontrol == null || denenenler.Contains(satir.Kimlik)) continue;
                    if (satir.TopluUygun)
                    {
                        if (ilk == null) ilk = satir;
                        else sonraki++;
                        continue;
                    }
                    // Sonraki atlamaları ancak sıra onlara geldiğinde bildir.
                    if (ilk != null) continue;
                    if (satir.Sonuc?.Durum == Durum.Hata && satir.Sonuc.TopluAtlamaNedeni is string neden &&
                        atlamaBildirilenler.Add(satir.Kimlik))
                        Log(GunlukSatiri.Bilgi(neden));
                }
                return ilk;
            }

            var aday = Siradaki(out var kalan);
            if (aday == null)
                return new OnarimOturumSonucu(SonTeshis, false, false, false, bildirimler);

            void IndirmeBildir(IndirmeDurumu durum)
            {
                if (durum.Son) Kaydet(durum.Metin, ozetle: false);
                indirme?.Invoke(durum);
            }
            var profil = SonTeshis.Profil;
            var manifest = SonTeshis.Manifest;
            var sistem = ortam.SistemOlustur(manifest, profil, teshis: false);
            var disk = SonTeshis.DiskDurumu(hedef, sistem.SistemBilgisiOku());
            if (disk.Durum == Durum.Hata)
            {
                Kaydet(GunlukSatiri.OnarimHatasi("Disk alanı", disk.Mesaj), onarimHatasi: true);
                mesaj?.Invoke(disk.Mesaj);
                bildirimler.Add(disk.Mesaj);
                return new OnarimOturumSonucu(SonTeshis, true, false, false, bildirimler);
            }
            if (disk.Durum == Durum.Uyari) Log(GunlukSatiri.Uyari(disk.Mesaj));
            var araclar = ortam.OnarimOlustur(profil, Log, iptal);
            var motor = new OnarimMotoru(profil, manifest, sistem,
                araclar.Komut, araclar.Ortam, sor, Log, etkilesimli, IndirmeBildir, kalpAtisi);
            bool hataVar = false;
            bool yenidenBaslat = false;
            bool durduruldu = false;

            OturumLogu? bekleyenOzet = null;
            while (aday != null && !iptal.IsCancellationRequested)
            {
                bekleyenOzet = null;
                denenenler.Add(aday.Kimlik);
                var kontrol = aday.Kontrol;
                var sid = SonTeshis.Profil.Sid;
                bool sidUyusmadi = false;
                baslayanKontrol?.Invoke(new OnarimAdimi(kontrol.Ad, denenenler.Count, denenenler.Count + kalan));
                try
                {
                    if (ortam.ProfilBul(s => Kaydet(s)).Sid != sid)
                    {
                        sidUyusmadi = true;
                        if (iptaliYay) throw new OperationCanceledException("Hedef profil değişti.");
                        throw new InvalidOperationException(ProfilDegisti);
                    }
                    motor.Calistir(kontrol, iptal, ad =>
                    {
                        Kaydet(ad);
                        adim?.Invoke(ad);
                        mesaj?.Invoke(ad);
                    });
                }
                catch (OperationCanceledException)
                {
                    if (iptaliYay) throw;
                    durduruldu = true;
                }
                catch (Exception hata)
                {
                    hataVar = true;
                    var hataMetni = GunlukSatiri.OnarimHatasi(kontrol.Ad, hata.Message);
                    Kaydet(hataMetni, onarimHatasi: true);
                    mesaj?.Invoke("Hata: " + hata.Message);
                    bildirimler.Add(hataMetni);
                }

                var sonraki = TaraIc(adim, kontrolDegisti);
                SonTeshis = sonraki.Teshis;
                yenidenBaslat = motor.YenidenBaslat;
                bool profilDegisti = sidUyusmadi || sonraki.Teshis.Profil?.Sid != sid;
                bool hedefKayboldu = profilDegisti || sonraki.Teshis.Manifest == null;
                if (hedefKayboldu)
                {
                    hataVar = true;
                    if (!sidUyusmadi)
                    {
                        var uyari = profilDegisti ? ProfilDegisti : ManifestOkunamadi;
                        Kaydet(uyari, onarimHatasi: true);
                        mesaj?.Invoke(uyari);
                        bildirimler.Add(uyari);
                    }
                }
                aday = hedef.Hepsi && !durduruldu && !iptal.IsCancellationRequested && !yenidenBaslat && !hedefKayboldu
                    ? Siradaki(out kalan) : null;
                // Ara teşhisi ham logda bir kez tut. Sonraki adım başlamazsa yalnız özetini yayımla.
                var damgaliTeshis = TeshisKaydet(sonraki, ozetle: aday == null);
                if (aday != null) bekleyenOzet = damgaliTeshis;
                teshisGuncellendi?.Invoke(sonraki.Teshis);

                if (yenidenBaslat)
                {
                    const string uyari = GunlukSatiri.YenidenBaslat;
                    Kaydet(uyari);
                    mesaj?.Invoke("Yeniden başlatma gerekli.");
                    bildirimler.Add(uyari);
                    break;
                }
            }

            if (durduruldu || iptal.IsCancellationRequested)
            {
                durduruldu = true;
                if (bekleyenOzet != null)
                    logDinleyici?.Invoke(bekleyenOzet.Value.OzeteAl());
                const string uyari = GunlukSatiri.Durduruldu;
                Kaydet(uyari);
                mesaj?.Invoke(uyari);
                bildirimler.Add(uyari);
            }

            return new OnarimOturumSonucu(SonTeshis, hataVar, yenidenBaslat, durduruldu, bildirimler);
        }
    }
}
