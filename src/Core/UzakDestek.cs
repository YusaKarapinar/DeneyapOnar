using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace KartOnar
{
    public sealed class SshDurumAnlik
    {
        public string TunelAdresi { get; set; }
        public bool TunelDenenmis { get; set; }
        public string MakineAdi { get; set; }
        public string WifiCiktisi { get; set; }
        public IPAddress[] Ipler { get; set; } = Array.Empty<IPAddress>();
        public bool HizmetAcik { get; set; }
        public DateTime? Bitis { get; set; }
    }

    public interface ISshOrtami
    {
        string OpenSshDurumuOku();
        int HizmetSorguKoduOku();
        string HizmetYoluOku();
        void HizmetiDurdur();
        void HizmetiBaslat();
        void HizmetiYenidenBaslat();
        /// <summary>
        /// Üç güvenlik duvarı adımının kullanacağı süreci başlatır; kural değiştirmez. Adımlardan önce çağrılır,
        /// dönen nesne adımlardan sonra kapatılır.
        /// </summary>
        IDisposable GuvenlikDuvariniHazirla();
        void HazirlikEngeliKoy();
        void YerelAgKuraliniAyarla();
        void YerelAgiDogrulaVeEngeliKaldir();
        /// <summary>Süreyi izleyen hizmeti başlatır veya yeniler, ardından yedek kapanış görevlerini kaydeder.</summary>
        void KapanisGorevleriniKaydet(string betik, DateTimeOffset bitis);
        /// <summary>Eski adlı (DeneyapOnar) güvenlik duvarı kuralı veya görev var mı? Okunamazsa hata verir.</summary>
        bool EskiAdVar();
        void EskiAdlariGecir(string betik);
        /// <summary>cloudflared dosyasını hazırlayıp doğrular. SSH adımlarıyla aynı anda, ayrı iş parçacığında çalışır.</summary>
        string TunelProgramiHazirla(Action<string> log, Action<IndirmeDurumu> indirme, CancellationToken iptal);
        string TunelBaslat(string exe, string protokol);
        void TunelDurdur();
        /// <summary>Eski tünelin hizmeti, görevi, süreci veya kaydı var mı? Okunamazsa veya kapatma sürüyorsa hata verir.</summary>
        bool TunelIziVar();
        void TunelAdresiYaz(string adres);
        void OpenSshMsiKullan(Action<Func<string, int>> kur);
        string KapatBetigiHazirla();
        void KapatBetigiCalistir();
        /// <summary>Kapatma betiğini hiçbir şey değiştirmeden çalıştırır. Betikler engelliyse hata verir.</summary>
        void KapatBetiginiDene();
        void SshDizininiSertlestir(Action durdur);
        bool SilinmeBayragiVar();
        bool AyarVar { get; }
        void AyarVeAnahtarYaz(Func<string, string, string> ayarla, string anahtar, Func<string> hizmetYolu);
        SshDurumAnlik DurumOku();
    }

    public sealed class DestekDurumu
    {
        public string TunelAdresi { get; private set; }
        public bool TunelDenenmis { get; private set; }
        public string Ag { get; }
        public bool Acik { get; }
        public DateTime? Bitis { get; }

        private DestekDurumu(string ag, bool acik, DateTime? bitis)
        {
            Ag = ag;
            Acik = acik;
            Bitis = bitis;
        }

        public static DestekDurumu Olustur(SshDurumAnlik anlik)
        {
            var ipler = anlik.Ipler.Where(UzakDestek.Yerel).Distinct().Select(a => a.ToString()).ToArray();
            var eslesme = Regex.Match(anlik.WifiCiktisi ?? "", @"(?m)^[ \t]*SSID[ \t]*:[ \t]*(.+)$");
            var ssid = eslesme.Success ? eslesme.Groups[1].Value.Trim() : "bilinmiyor";
            var ag = anlik.MakineAdi + " • Wi-Fi " + ssid + Environment.NewLine +
                "IPv4 " + (ipler.Length > 0 ? string.Join(", ", ipler) : "bilinmiyor");
            return new DestekDurumu(ag, anlik.HizmetAcik, anlik.Bitis)
            {
                TunelAdresi = anlik.HizmetAcik && Tunel.Gecerli(anlik.TunelAdresi) ? anlik.TunelAdresi : null,
                TunelDenenmis = anlik.TunelDenenmis
            };
        }

        internal string KalanSure(DateTime simdi) => Bitis == null ? "Kalan süre bilinmiyor" :
            Bitis <= simdi ? "Kapanış bekleniyor" : "Kalan süre " + (Bitis.Value - simdi).ToString(@"hh\:mm\:ss");

        internal bool TunelDenenebilir(DateTime simdi) =>
            Acik && Bitis > simdi && TunelDenenmis && TunelAdresi == null;

        public string Metin(DateTime simdi)
        {
            var durum = !Acik ? "kapalı" : Bitis == null ? "çalışıyor, kapanış görevi bulunamadı" :
                Bitis <= simdi ? "kapanış bekleniyor" :
                "açık • " + (Bitis.Value - simdi).ToString(@"hh\:mm\:ss") + " kaldı";
            var tunel = Tunel.TunelDurumMetni(TunelAdresi, null, Acik && TunelDenenmis);
            return Ag + Environment.NewLine + "SSH " + durum + (tunel == "" ? "" : Environment.NewLine + tunel);
        }

        public int CikisKodu(string hedef, bool yenidenBaslat, DateTime simdi) =>
            yenidenBaslat || Acik && (Bitis == null || Bitis <= simdi) ||
            (hedef == "ac" && !Acik) || (hedef == "kapat" && Acik) ? 1 : 0;
    }

    public sealed class UzakDestek
    {
        public const int SshPortu = 22;
        public const string Anahtar = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIJCxZjNDFnMZwXT8HB+R17YJj6X0Eis3o3vf0/3jeTy/ kartonar-egitmen";
        public const string Yoneticiler = "S-1-5-32-544";
        public const string Sistem = "S-1-5-18";
        public const string BekleyenKurulum = "Windows bekleyen bir OpenSSH kurulumunu tamamlamak için yeniden başlatılmalı.";

        public static bool Bekliyor(string durum, int hizmetKodu) =>
            hizmetKodu == 1072 || string.Equals(durum, "InstallPending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(durum, "UninstallPending", StringComparison.OrdinalIgnoreCase);

        public sealed class DosyaIzni
        {
            // Win32 FILE_WRITE_*, DELETE_CHILD, DELETE, WRITE_DAC, WRITE_OWNER, GENERIC_WRITE/ALL
            public bool Degistirebilir(int maske) => (maske & 0x500D0156) != 0;
            public bool Miras => false;
            public bool Guvenilir(string sahip, IEnumerable<string> yazabilenler) =>
                TamYetkili.Contains(sahip) && yazabilenler.All(s => TamYetkili.Contains(s));
            public string[] TamYetkili => new[] { Yoneticiler, Sistem };
        }
        public static readonly DosyaIzni Acl = new DosyaIzni();
        public static DateTimeOffset Bitis(DateTimeOffset simdi) => simdi.AddHours(2);

        public static bool Yerel(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) return false;
            var b = ip.GetAddressBytes();
            return b[0] > 0 && b[0] < 224 && !(b[0] == 169 && b[1] == 254);
        }

        public static string Ayarla(string metin, string grup = "administrators")
        {
            if (!Regex.IsMatch(grup, @"\A[\p{L}\p{M}\p{N} _-]+\z"))
                throw new InvalidDataException("Yerel yönetici grubu adı geçersiz.");
            string izin = "AllowGroups administrators";
            if (grup != "administrators") izin += " \"" + grup + "\"";
            var satirlar = new List<string> {
                "PasswordAuthentication no", "PubkeyAuthentication yes", "AuthenticationMethods publickey",
                "AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys",
                izin
            };
            foreach (var satir in metin.Replace("\r\n", "\n").Split('\n'))
            {
                var komut = Regex.Split(satir.TrimStart(), @"[\s=]+")[0].ToLowerInvariant();
                switch (komut)
                {
                    case "listenaddress":
                    case "include":
                    case "authorizedkeyscommand":
                    case "trustedusercakeys":
                        throw new InvalidDataException("Özel SSH yapılandırması otomatik değiştirilemiyor: " + komut);
                    case "allowgroups":
                        if (!satir.Equals(izin, StringComparison.Ordinal))
                            throw new InvalidDataException("Özel SSH grup kısıtlaması bulundu.");
                        continue;
                    case "port":
                        if (!Regex.IsMatch(satir, $@"^\s*Port\s+{SshPortu}\s*(#.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                            throw new InvalidDataException("SSH portu 22 olmalıdır.");
                        break;
                    case "passwordauthentication":
                    case "pubkeyauthentication":
                    case "authenticationmethods":
                    case "authorizedkeysfile":
                        continue;
                }
                satirlar.Add(satir);
            }
            return string.Join("\r\n", satirlar).TrimEnd() + "\r\n";
        }

        // Windows bileşeni Installed olsa bile hizmet kaydı eksik olabilir.
        internal static bool SshdKur(Func<bool> hizmetVar, Func<string, int> msi)
        {
            if (hizmetVar()) return false;
            int ilk = msi("/i");
            KomutPolitikasi.MsiMesgulKontrol(ilk);
            if (hizmetVar()) return KomutPolitikasi.MsiYenidenBaslat(ilk);
            if (KomutPolitikasi.MsiYenidenBaslat(ilk)) throw new InvalidOperationException(BekleyenKurulum);

            int onar = msi("/fa");
            KomutPolitikasi.MsiMesgulKontrol(onar);
            if (hizmetVar()) return KomutPolitikasi.MsiYenidenBaslat(onar);
            int kaldir = msi("/x");
            KomutPolitikasi.MsiMesgulKontrol(kaldir);
            int son = msi("/i");
            CikisKarari karar;
            try { karar = KomutPolitikasi.Degerlendir(KomutAraci.MsiKur, son); }
            catch (InvalidOperationException hata) when (son != 1618)
            { throw new InvalidOperationException("OpenSSH kurulumu başarısız. Çıkış kodu " + son, hata); }
            bool yenidenBaslat = KomutPolitikasi.MsiYenidenBaslat(onar) ||
                KomutPolitikasi.MsiYenidenBaslat(kaldir) || karar.YenidenBaslat;
            if (hizmetVar()) return yenidenBaslat;
            if (yenidenBaslat) throw new InvalidOperationException(BekleyenKurulum);
            throw new InvalidOperationException("MSI onarımından sonra sshd hizmeti bulunamadı. Bilgisayarı yeniden başlatıp tekrar deneyin.");
        }

        private readonly ISshOrtami ortam;
        private readonly Action<string> log;
        private readonly Func<DateTimeOffset> saat;
        private readonly Action<string> etkinAdim;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly Func<DateTimeOffset, string> duyuru;
        public bool YenidenBaslat { get; private set; }
        /// <summary>Süre ölçümü için biten aşamanın adını alır.</summary>
        internal Action<string> Asama { get; set; }
        /// <summary>Verilirse bileşen durumu buradan alınır; onay penceresi açıkken başlayan sorgunun sonucudur.</summary>
        internal Func<string> BilesenDurumu { get; set; }

        /// <param name="etkinAdim">Yapılan adımın ekranda gösterilecek adını alır. Günlüğe yazılmaz.</param>
        /// <param name="indirme">Verilirse ilerleme satır satır loglanmaz, yalnız sonuç yazılır.</param>
        /// <param name="duyuru">Kapanış zamanı için sshd sürüm satırına eklenecek metni verir. Null ise eklenmez.</param>
        public UzakDestek(ISshOrtami ortam, Action<string> log, Func<DateTimeOffset> saat = null,
            Action<string> etkinAdim = null, Action<IndirmeDurumu> indirme = null, Func<DateTimeOffset, string> duyuru = null)
        {
            this.duyuru = duyuru;
            this.etkinAdim = etkinAdim ?? (_ => { });
            this.indirme = indirme;
            this.ortam = ortam;
            this.log = log;
            this.saat = saat ?? (() => DateTimeOffset.Now);
        }

        public DestekDurumu DurumOku() => DestekDurumu.Olustur(ortam.DurumOku());

        public int KomutCalistir(string hedef, string protokol)
        {
            if (hedef == "ac") Ac(protokol);
            if (hedef == "kapat")
            {
                log("Uyarı: SSH kapatılıyor. Mevcut SSH bağlantınız kesilecek.");
                Kapat();
            }
            var durum = DurumOku();
            var simdi = saat().LocalDateTime;
            log(durum.Metin(simdi));
            return durum.CikisKodu(hedef, YenidenBaslat, simdi);
        }

        private void Adim(string ad, Action yap)
        {
            var sureOlcer = Stopwatch.StartNew();
            log(ad);
            try { yap(); }
            catch (Exception hata)
            {
                log(GunlukSatiri.DestekHatasi(ad, sureOlcer.ElapsedMilliseconds, hata.Message));
                throw new InvalidOperationException(ad + " başarısız. " + hata.Message, hata);
            }
            log($"{ad} • çıkış 0 • {sureOlcer.ElapsedMilliseconds} ms");
        }

        private void Adim(string ad, string gosterilen, Action yap)
        {
            etkinAdim(gosterilen);
            Adim(ad, yap);
        }

        private bool HizmetVar()
        {
            var kod = ortam.HizmetSorguKoduOku();
            if (Bekliyor(null, kod)) throw new InvalidOperationException(BekleyenKurulum);
            if (kod == 1060) return false;
            if (kod != 0) throw new System.ComponentModel.Win32Exception(kod);
            return true;
        }

        private void OnKontrol()
        {
            // Yavaş olsa da atlanmaz. sshd hizmeti varken de bileşen InstallPending veya
            // UninstallPending olabilir; hizmet kaydı ve DeleteFlag bunu göstermez.
            // Hizmet kaydı ve DeleteFlag, bileşen daha önce sorgulanmış olsa da burada okunur.
            var durum = (BilesenDurumu ?? ortam.OpenSshDurumuOku)();
            log("OpenSSH.Server • " + durum);
            if (Bekliyor(durum, 0) || ortam.SilinmeBayragiVar())
                throw new InvalidOperationException(BekleyenKurulum);
            if (!HizmetVar() && durum == "Installed")
                log("Windows OpenSSH kurulu ancak sshd hizmeti eksik. Gömülü MSI kullanılacak.");
        }

        private void Kur()
        {
            if (HizmetVar()) return;
            // Doğrulanmış MSI aynı dosya kilidi altında tüm denemelerde kullanılır.
            etkinAdim("OpenSSH kuruluyor…");
            ortam.OpenSshMsiKullan(msi =>
            {
                YenidenBaslat |= SshdKur(HizmetVar, kip =>
                {
                    var kod = msi(kip);
                    if (KomutPolitikasi.MsiYenidenBaslat(kod))
                    {
                        YenidenBaslat = true;
                        log(GunlukSatiri.WindowsBaslat);
                    }
                    return kod;
                });
            });
        }

        private string HizmetYolu()
        {
            var exe = ortam.HizmetYoluOku().Trim('"');
            log("sshd hizmet yolu • " + exe);
            if (!Path.IsPathRooted(exe) || !string.Equals(Path.GetFileName(exe), "sshd.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("sshd.exe hizmet yolu doğrulanamadı.");
            return exe;
        }

        private void Gorevler(string betik) => ortam.KapanisGorevleriniKaydet(betik, Bitis(saat()));

        /// <summary>
        /// Eski adlı (DeneyapOnar) kuralları yeni ada taşır ve görevleri yeni kapatma betiğiyle yeniden kaydeder.
        /// Süre görevinin tetikleyicisi korunur; açık destek oturumu kesilmez. Betik tekrar çalıştırılabilir.
        /// Eski ad yoksa PowerShell başlatılmaz. Ön denetim okunamazsa betik çalışır.
        /// Hata olursa destek kapatılır. Geçiş veya kapatma tamamlandıysa true döner.
        /// </summary>
        public bool EskiAdlariGecir()
        {
            try
            {
                if (!ortam.EskiAdVar())
                {
                    log("Eski adlı SSH görevi veya kuralı yok.");
                    return true;
                }
            }
            catch (Exception hata) { log("Eski SSH adları önceden denetlenemedi. " + hata.Message); }
            try
            {
                Adim("Eski adlı SSH görevlerini ve kurallarını taşı", () =>
                {
                    var betik = ortam.KapatBetigiHazirla();
                    ortam.EskiAdlariGecir(betik);
                });
                return true;
            }
            catch (Exception)
            {
                try
                {
                    Kapat();
                    return true;
                }
                catch (Exception hata)
                {
                    log(GunlukSatiri.KapatmaHatasi(hata.Message));
                    return false;
                }
            }
        }

        public void Kapat()
        {
            Adim("Kapatma betiğini hazırla", () => ortam.KapatBetigiHazirla());
            Adim("SSH desteğini kapat", ortam.KapatBetigiCalistir);
        }

        /// <summary>Tünel hizmetinin adı. v0.11.0 ve öncesinde aynı adlı zamanlanmış görevdi.</summary>
        public const string TunelAdi = "KartOnar-SSH-Tunel";
        public const string SureHizmetiAdi = "KartOnar-SSH-Destek";

        public const string YerelAgHazir = "Yerel ağdan bağlanılabilir";
        private const string duvarAdimi = "Güvenlik duvarı ayarlanıyor…";
        private const string izinAdimi = "SSH izinleri denetleniyor…";
        private const string ayarAdimi = "SSH yapılandırılıyor…";

        public void Ac() => Ac("auto");

        public void Ac(string protokol)
        {
            if (protokol != "auto" && protokol != "http2") throw new ArgumentException(nameof(protokol));
            var mevcut = DurumOku();
            if (mevcut.TunelAdresi != null && mevcut.Bitis > saat().LocalDateTime)
            {
                try { Adim("SSH süresini yenile", "Destek süresi yenileniyor…", () => Gorevler(ortam.KapatBetigiHazirla())); }
                catch
                {
                    // Yarım kalan yenileme süreyi izleyen hizmeti kaldırmış olabilir. Destek zamanlayıcısız açık kalmaz.
                    AcilKapat();
                    throw;
                }
                return;
            }
            // Süreç, ilk kullanımdan önceki denetimler sürerken açılır.
            using (ortam.GuvenlikDuvariniHazirla())
            using (var iptal = new CancellationTokenSource())
            {
                Adim("OpenSSH kurulum durumunu denetle", "OpenSSH durumu denetleniyor…", OnKontrol);
                string betik = null;
                Adim("Kapatma betiğini hazırla", "Kapatma betiği hazırlanıyor…", () => betik = ortam.KapatBetigiHazirla());
                Ac(protokol, betik, iptal);
            }
        }

        private void EskiTuneliKapat()
        {
            var izVar = true;
            try
            {
                izVar = ortam.TunelIziVar();
            }
            catch (Exception hata) { log("Eski tünel önceden denetlenemedi. " + hata.Message); }
            if (izVar)
            {
                ortam.TunelDurdur();
                return;
            }
            log("Kapatılacak eski tünel yok.");
            // Kapanışın bütün yolları bu betiği kullanır. Çalışamadığı bilgisayarda (ör. grup ilkesi) destek açılmaz.
            Adim("Kapatma betiğinin çalıştığını doğrula", ortam.KapatBetiginiDene);
        }

        private void AcilKapat()
        {
            // Ekran bildirimi acil kapatmayı engelleyemez.
            try { etkinAdim("SSH kapatılıyor…"); }
            catch (Exception) { }
            try { Kapat(); }
            catch (Exception hata) { log(GunlukSatiri.KapatmaHatasi(hata.Message)); }
        }

        private static void IndirmeyiDurdur(Task program, CancellationTokenSource iptal)
        {
            try
            {
                iptal.Cancel();
                program?.Wait();
            }
            catch (AggregateException) { /* Asıl hatayı çağıran bildirir. */ }
        }

        private void Ac(string protokol, string betik, CancellationTokenSource iptal)
        {
            var gunluk = new BekletilenGunluk(log, indirme);
            Task<string> program = null;
            try
            {
                // Yerel TCP engeli, eski bir tünelin loopback erişimini kesmez.
                etkinAdim("Eski tünel kapatılıyor…");
                EskiTuneliKapat();
                // Yalnız dosya hazırlanır. Tünel, SSH doğrulandıktan sonra başlar.
                program = TunelPrograminiHazirla(gunluk, iptal.Token);
                Adim("İlk başlatma sırasında TCP 22 erişimini engelle", duvarAdimi, ortam.HazirlikEngeliKoy);
                Adim("SSH dizinini güvenli hale getir", izinAdimi, () => ortam.SshDizininiSertlestir(ortam.HizmetiDurdur));
                Adim("OpenSSH kurulumunu kontrol et", "OpenSSH kurulumu denetleniyor…", Kur);
                Adim("Hizmet öncesi SSH izinlerini doğrula", izinAdimi, () => ortam.SshDizininiSertlestir(ortam.HizmetiDurdur));
                Adim("İlk yapılandırmayı oluştur", ayarAdimi, () =>
                {
                    if (!ortam.AyarVar) ortam.HizmetiDurdur();
                    ortam.HizmetiBaslat();
                    if (!ortam.AyarVar) throw new FileNotFoundException("sshd başlatıldı ancak sshd_config oluşmadı.");
                });
                Adim("Anahtar, ACL ve sshd_config denetimi", ayarAdimi, () => ortam.AyarVeAnahtarYaz(
                    (metin, grup) => AtolyeDuyurusu.Ekle(Ayarla(metin, grup), duyuru?.Invoke(Bitis(saat()))), Anahtar, HizmetYolu));
                Adim("TCP 22 erişimini yerel ağla sınırla", duvarAdimi, ortam.YerelAgKuraliniAyarla);
                Adim("Açılış ve süre görevlerini kaydet", "Kapanış görevleri kaydediliyor…", () => Gorevler(betik));
                Adim("SSH hizmetini yeniden başlat", "SSH hizmeti yeniden başlatılıyor…", ortam.HizmetiYenidenBaslat);
                Adim("Yerel ağ erişimini aç", "Yerel ağ erişimi açılıyor…", ortam.YerelAgiDogrulaVeEngeliKaldir);
                Asama?.Invoke("yerel ağ");
            }
            catch
            {
                AcilKapat();
                // Erişim kapandıktan sonra indirmeyi durdur ve yarım dosyanın silinmesini bekle.
                IndirmeyiDurdur(program, iptal);
                throw;
            }

            TuneliAc(protokol, program, gunluk, iptal);
        }

        internal void TuneliYenidenDene()
        {
            if (!DurumOku().TunelDenenebilir(saat().LocalDateTime))
                throw new InvalidOperationException("Destek durumu değişti. Bağlantıyı yeniden kontrol et.");

            using (var iptal = new CancellationTokenSource())
            {
                var gunluk = new BekletilenGunluk(log, indirme);
                var program = TunelPrograminiHazirla(gunluk, iptal.Token);
                TuneliAc("auto", program, gunluk, iptal);
            }
        }

        private Task<string> TunelPrograminiHazirla(BekletilenGunluk gunluk, CancellationToken iptal) =>
            Task.Run(() => ortam.TunelProgramiHazirla(gunluk.Yaz,
                indirme == null ? (Action<IndirmeDurumu>)null : gunluk.Ilerlet, iptal));

        private void TuneliAc(string protokol, Task<string> program, BekletilenGunluk gunluk, CancellationTokenSource iptal)
        {
            try
            {
                log("Cloudflare tüneli açılıyor.");
                etkinAdim(YerelAgHazir + " · " + (program.IsCompleted ? "Tünel açılıyor…" : "Tünel programı hazırlanıyor…"));
                gunluk.Birak();
                var exe = program.GetAwaiter().GetResult();
                etkinAdim(YerelAgHazir + " · Tünel açılıyor…");
                var adres = Tunel.TunelUrlAyristir(ortam.TunelBaslat(exe, protokol));
                if (adres == null) throw new InvalidDataException("Tünel adresi bulunamadı.");
                ortam.TunelAdresiYaz(adres);
                log("Tünel açıldı.");
                Asama?.Invoke("tünel");
            }
            catch (Exception hata)
            {
                IndirmeyiDurdur(program, iptal);
                log(GunlukSatiri.TunelAcilamadi + " " + hata.Message);
                try
                {
                    ortam.TunelDurdur();
                    ortam.TunelAdresiYaz("");
                }
                catch (Exception temizlik) { log("Tünel temizlenemedi. " + temizlik.Message); }
            }
        }
    }
}
