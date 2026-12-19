using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DeneyapOnar
{
    public sealed class TeshisSatiri
    {
        public string Kimlik { get; }
        public string Ad { get; }
        public Sonuc Sonuc { get; }
        public IKontrol Kontrol { get; }
        public bool Onarilabilir => TopluOnarim.Onarilabilir(Kontrol);
        public bool TopluUygun => TopluOnarim.Uygun(Kontrol, Sonuc);

        public TeshisSatiri(string ad, Sonuc sonuc, IKontrol kontrol = null)
        {
            Ad = ad;
            Sonuc = sonuc;
            Kontrol = kontrol;
            Kimlik = Secenekler.Kimlik(kontrol, ad);
        }
    }

    public sealed class TeshisSonucu
    {
        public IReadOnlyList<TeshisSatiri> Satirlar { get; }
        public Profil Profil { get; }
        public Manifest Manifest { get; }
        public bool TopluOnarilabilir => Satirlar.Any(s => s.TopluUygun);

        public TeshisSonucu(IReadOnlyList<TeshisSatiri> satirlar, Profil profil, Manifest manifest)
        {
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

        public OturumLogu(string satir, bool onarimHatasi = false, bool ozetle = true)
        {
            Satir = satir;
            OnarimHatasi = onarimHatasi;
            Ozetle = ozetle;
        }
    }

    public interface IOturumOrtami
    {
        string MakineAdi { get; }
        string UygulamaSurumu { get; }
        string LogDizini { get; }
        DateTime Simdi();
        List<string> CalismaDiziniHazirla();
        Profil ProfilBul(Action<string> log);
        Manifest ManifestOku();
        ISistem SistemOlustur(Manifest manifest, Profil profil);
        (IOnarim Islem, Func<bool> YenidenBaslat) OnarimOlustur(
            Profil profil, Manifest manifest, Func<string, bool> sor,
            Action<string> log, CancellationToken iptal, bool etkilesimli);
        void DosyayaEkle(string yol, string satir);
    }

    public sealed class Oturum
    {
        private readonly IOturumOrtami ortam;
        private readonly StringBuilder bellekLog = new StringBuilder();
        private readonly Action<string> logHatasi;
        private Action<OturumLogu> logDinleyici;

        public string LogYolu { get; private set; }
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
            lock (bellekLog) bellekLog.Clear();
            LogYolu = null;
            logDinleyici = dinleyici;
        }

        public void Kaydet(string mesaj, bool onarimHatasi = false, bool ozetle = true)
        {
            var satir = $"{ortam.Simdi():s} {mesaj}";
            lock (bellekLog) bellekLog.AppendLine(satir);
            logDinleyici?.Invoke(new OturumLogu(satir, onarimHatasi, ozetle));
            if (LogYolu == null) return;
            try { ortam.DosyayaEkle(LogYolu, satir + Environment.NewLine); }
            catch (Exception hata)
            {
                LogYolu = null;
                var uyari = "Log yazılamadı: " + hata.Message;
                lock (bellekLog) bellekLog.AppendLine(uyari);
                logDinleyici?.Invoke(new OturumLogu(uyari));
                logHatasi?.Invoke(uyari);
            }
        }

        /// <summary>
        /// Güvenli çalışma dizini hazırlığı: yazan=true fail-closed, yazan=false uyarıyla logsuz sürer.
        /// OperationCanceledException yutulmaz.
        /// </summary>
        public bool CalismaDiziniHazirla(bool yazan, bool yeniLogDosyasi = true, Action<string> uyari = null)
        {
            var oncekiYol = LogYolu;
            LogYolu = null;
            try
            {
                var hazirlik = ortam.CalismaDiziniHazirla();
                LogYolu = yeniLogDosyasi || oncekiYol == null
                    ? Path.Combine(ortam.LogDizini, $"{ortam.Simdi():yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log")
                    : oncekiYol;
                if (hazirlik != null)
                    foreach (var satir in hazirlik) Kaydet(satir);
                return true;
            }
            catch (Exception hata) when (!(hata is OperationCanceledException))
            {
                if (yazan)
                    throw new InvalidOperationException(
                        "Güvenli çalışma dizini hazırlanamadı; işlem yapılmadı. " + hata.Message, hata);
                var mesaj = "Uyarı: Güvenli çalışma dizini hazırlanamadı. Log dosyasına yazılmayacak. " + hata.Message;
                Kaydet(mesaj);
                uyari?.Invoke(mesaj);
                return false;
            }
        }

        public TeshisSonucu Tara(Action<string> adim = null, bool ozetle = true, Action<TeshisSonucu> guncellendi = null)
        {
            var sonuc = TaraIc(adim);
            SonTeshis = sonuc.Teshis;
            Kaydet(sonuc.Log, onarimHatasi: false, ozetle: ozetle);
            guncellendi?.Invoke(sonuc.Teshis);
            return sonuc.Teshis;
        }

        private (TeshisSonucu Teshis, string Log) TaraIc(Action<string> adim)
        {
            adim?.Invoke("Kurulum denetleniyor…");
            var metin = new StringBuilder();
            var satirlar = new List<TeshisSatiri>();
            Profil profil = null;
            Manifest manifest = null;
            try
            {
                metin.AppendLine($"{ortam.MakineAdi} DeneyapOnar {ortam.UygulamaSurumu}");
                profil = ortam.ProfilBul(mesaj => metin.AppendLine(mesaj));
                metin.AppendLine($"Hedef kullanıcı: {profil.Ad} | Profil: {profil.Kok}");
                if (profil.YoneticiyeDonuldu)
                    satirlar.Add(new TeshisSatiri("Profil", new Sonuc(Durum.Uyari,
                        $"Konsol kullanıcısı belirlenemedi. Yönetici profili kullanılıyor: {profil.Ad} • {profil.Kok}")));
                manifest = ortam.ManifestOku();
                var sistem = ortam.SistemOlustur(manifest, profil);
                var kontroller = new IKontrol[]
                {
                    new SurucuKontrol(sistem, manifest.Bul("CP210x")),
                    new SurucuKontrol(sistem, manifest.Bul("CH340")),
                    new PortKontrol(sistem, manifest),
                    new IdeKontrol(sistem, manifest.Bul("arduino-ide").version),
                    new PaketKontrol(sistem, manifest.Bul("deneyap:esp32")),
                    new PaketKontrol(sistem, manifest.Bul("arduino:avr"))
                };
                foreach (var kontrol in kontroller)
                {
                    try { satirlar.Add(new TeshisSatiri(kontrol.Ad, kontrol.Calistir(), kontrol)); }
                    catch (Exception hata)
                    { satirlar.Add(new TeshisSatiri(kontrol.Ad, new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message), kontrol)); }
                }
            }
            catch (Exception hata)
            {
                satirlar.Add(new TeshisSatiri("Teşhis", new Sonuc(Durum.Hata, "Teşhis tamamlanamadı: " + hata.Message)));
            }
            foreach (var satir in satirlar)
                metin.AppendLine($"{satir.Ad} | {satir.Sonuc.Durum} | {satir.Sonuc.Mesaj}");
            return (new TeshisSonucu(satirlar, profil, manifest), metin.ToString().TrimEnd('\r', '\n'));
        }

        public OnarimOturumSonucu Onar(
            OnarimHedefi hedef,
            Func<string, bool> sor,
            bool etkilesimli,
            CancellationToken iptal,
            Action<string> baslayanKontrol = null,
            Action<string> adim = null,
            Action<string> mesaj = null,
            Action<TeshisSonucu> teshisGuncellendi = null,
            bool iptaliYay = false)
        {
            if (hedef == null) throw new ArgumentNullException(nameof(hedef));
            if (SonTeshis == null) Tara(adim, ozetle: false, guncellendi: teshisGuncellendi);
            var bildirimler = new List<string>();
            if (SonTeshis.Manifest == null || SonTeshis.Profil == null)
                return new OnarimOturumSonucu(SonTeshis, true, false, false, bildirimler);

            Kaydet($"DeneyapOnar {ortam.UygulamaSurumu} {ortam.MakineAdi} {SonTeshis.Profil.Ad} {SonTeshis.Profil.Kok}");

            bool portAtlandi = false;
            void PortAtlandiYaz()
            {
                if (portAtlandi) return;
                portAtlandi = true;
                const string bilgi = "Bilgi: Kart takılı değil. Port onarımı atlandı.";
                Kaydet(bilgi);
                mesaj?.Invoke(bilgi);
            }

            List<TeshisSatiri> adaylar;
            if (hedef.Hepsi)
            {
                if (SonTeshis.Satirlar.Any(s => s.Kontrol != null && s.Sonuc.Durum == Durum.Hata && s.Sonuc.KartTakiliDegil))
                    PortAtlandiYaz();
                adaylar = SonTeshis.Satirlar.Where(s => s.TopluUygun).ToList();
            }
            else
            {
                adaylar = SonTeshis.Satirlar.Where(s => s.Kontrol != null && s.Kimlik == hedef.TekKimlik).ToList();
            }

            if (adaylar.Count == 0)
                return new OnarimOturumSonucu(SonTeshis, false, false, false, bildirimler);

            var kurulum = ortam.OnarimOlustur(SonTeshis.Profil, SonTeshis.Manifest, sor,
                s => { Kaydet(s); mesaj?.Invoke(s); }, iptal, etkilesimli);
            bool hataVar = false;
            bool yenidenBaslat = false;
            bool durduruldu = false;

            for (int i = 0; i < adaylar.Count; i++)
            {
                if (iptal.IsCancellationRequested) { durduruldu = true; break; }
                var aday = adaylar[i];
                var guncel = SonTeshis.Satirlar.FirstOrDefault(s => s.Ad == aday.Ad);
                if (hedef.Hepsi)
                {
                    if (guncel == null || !guncel.TopluUygun)
                    {
                        if (guncel?.Sonuc.Durum == Durum.Hata && guncel.Sonuc.KartTakiliDegil) PortAtlandiYaz();
                        continue;
                    }
                }
                var kontrol = guncel?.Kontrol ?? aday.Kontrol;
                var sid = SonTeshis.Profil.Sid;
                bool sidUyusmadi = false;
                baslayanKontrol?.Invoke(kontrol.Ad);
                try
                {
                    if (ortam.ProfilBul(s => Kaydet(s)).Sid != sid)
                    {
                        sidUyusmadi = true;
                        if (iptaliYay) throw new OperationCanceledException("Hedef profil değişti.");
                        throw new InvalidOperationException("Konsol kullanıcısı değişti.");
                    }
                    Onarim.Calistir(kontrol, kurulum.Islem, iptal, ad =>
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
                    var hataMetni = kontrol.Ad + " • " + hata.Message;
                    Kaydet(hataMetni, onarimHatasi: true);
                    mesaj?.Invoke("Hata: " + hata.Message);
                    bildirimler.Add(hataMetni);
                }

                var sonraki = TaraIc(adim);
                SonTeshis = sonraki.Teshis;
                yenidenBaslat = kurulum.YenidenBaslat();
                bool profilDegisti = sidUyusmadi || sonraki.Teshis.Profil?.Sid != sid || sonraki.Teshis.Manifest == null;
                if (profilDegisti)
                {
                    hataVar = true;
                    const string uyari = "Konsol kullanıcısı değişti.";
                    if (!sidUyusmadi)
                    {
                        Kaydet(uyari, onarimHatasi: true);
                        mesaj?.Invoke(uyari);
                        bildirimler.Add(uyari);
                    }
                }
                bool kalanVar = false;
                if (hedef.Hepsi && !durduruldu && !iptal.IsCancellationRequested && !yenidenBaslat && !profilDegisti)
                {
                    if (sonraki.Teshis.Satirlar.Any(s => s.Kontrol != null && s.Sonuc.Durum == Durum.Hata && s.Sonuc.KartTakiliDegil))
                        PortAtlandiYaz();
                    kalanVar = adaylar.Skip(i + 1).Any(k =>
                        sonraki.Teshis.Satirlar.Any(s => s.Ad == k.Ad && s.TopluUygun));
                }
                // Ara yeniden teşhisler ham logda kalır; yalnız son teşhis özete düşer.
                Kaydet(sonraki.Log, onarimHatasi: false, ozetle: !kalanVar);
                teshisGuncellendi?.Invoke(sonraki.Teshis);

                if (yenidenBaslat)
                {
                    const string uyari = "Bilgisayarı yeniden başlatın.";
                    Kaydet(uyari);
                    mesaj?.Invoke("Yeniden başlatma gerekli.");
                    bildirimler.Add(uyari);
                    break;
                }
                if (durduruldu || iptal.IsCancellationRequested || profilDegisti || !kalanVar) break;
            }

            if (durduruldu || iptal.IsCancellationRequested)
            {
                durduruldu = true;
                const string uyari = "Onarım durduruldu.";
                Kaydet(uyari);
                mesaj?.Invoke(uyari);
                bildirimler.Add(uyari);
            }

            return new OnarimOturumSonucu(SonTeshis, hataVar, yenidenBaslat, durduruldu, bildirimler);
        }
    }
}
