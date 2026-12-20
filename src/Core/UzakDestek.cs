using System;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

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
        string Ps(string kod);
        string TunelBaslat(string protokol);
        void TunelDurdur();
        void TunelAdresiYaz(string adres);
        void OpenSshMsiKullan(Action<Func<string, int>> kur);
        string KapatBetigiHazirla();
        void KapatBetigiCalistir();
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
                TunelAdresi = anlik.HizmetAcik && TunelPlani.Gecerli(anlik.TunelAdresi) ? anlik.TunelAdresi : null,
                TunelDenenmis = anlik.TunelDenenmis
            };
        }

        public string Metin(DateTime simdi)
        {
            var durum = !Acik ? "kapalı" : Bitis == null ? "çalışıyor, kapanış görevi bulunamadı" :
                Bitis <= simdi ? "kapanış bekleniyor" :
                "açık • " + (Bitis.Value - simdi).ToString(@"hh\:mm\:ss") + " kaldı";
            var tunel = TunelPlani.TunelDurumMetni(TunelAdresi, null, Acik && TunelDenenmis);
            return Ag + Environment.NewLine + "SSH " + durum + (tunel == "" ? "" : Environment.NewLine + tunel);
        }

        public int CikisKodu(string hedef, bool yenidenBaslat, DateTime simdi) =>
            yenidenBaslat || Acik && (Bitis == null || Bitis <= simdi) ||
            (hedef == "ac" && !Acik) || (hedef == "kapat" && Acik) ? 1 : 0;
    }

    public sealed class UzakDestek
    {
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
                        if (!Regex.IsMatch(satir, @"^\s*Port\s+22\s*(#.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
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
        public bool YenidenBaslat { get; private set; }

        public UzakDestek(ISshOrtami ortam, Action<string> log, Func<DateTimeOffset> saat = null)
        {
            this.ortam = ortam;
            this.log = log;
            this.saat = saat ?? (() => DateTimeOffset.Now);
        }

        public DestekDurumu DurumOku() => DestekDurumu.Olustur(ortam.DurumOku());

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

        private void Durdur() => ortam.Ps("if ((Get-Service sshd -ErrorAction SilentlyContinue).Status -eq 'Running') { Stop-Service sshd -Force }");

        private bool HizmetVar()
        {
            var kod = int.Parse(ortam.Ps(@"& ""$env:SystemRoot\System32\sc.exe"" qc sshd | Out-Null
$LASTEXITCODE"), CultureInfo.InvariantCulture);
            if (Bekliyor(null, kod)) throw new InvalidOperationException(BekleyenKurulum);
            if (kod == 1060) return false;
            if (kod != 0) throw new System.ComponentModel.Win32Exception(kod);
            return true;
        }

        private void OnKontrol()
        {
            var durum = ortam.Ps("(Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State");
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
            var exe = ortam.Ps("(Get-CimInstance Win32_Service -Filter 'Name=''sshd''').PathName").Trim('"');
            log("sshd hizmet yolu • " + exe);
            if (!Path.IsPathRooted(exe) || !string.Equals(Path.GetFileName(exe), "sshd.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("sshd.exe hizmet yolu doğrulanamadı.");
            return exe;
        }

        private static string GorevOrtak(string betik) =>
            @"$eylem = New-ScheduledTaskAction -Execute (Join-Path $PSHOME 'powershell.exe') -Argument '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File """ +
                betik.Replace("'", "''") + @"""'
$ayar = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$hesap = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
";

        private void Gorevler(string betik, bool yalnizSure = false)
        {
            string zaman = Bitis(saat()).UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
            ortam.Ps(@"$son = [DateTimeOffset]::Parse('" + zaman + @"',[CultureInfo]::InvariantCulture).LocalDateTime
" + GorevOrtak(betik) + (yalnizSure ? "" : @"Register-ScheduledTask -TaskName KartOnar-SSH-Acilis -Trigger (New-ScheduledTaskTrigger -AtStartup) -Principal $hesap -Action $eylem -Settings $ayar -Force | Out-Null
") + @"Register-ScheduledTask -TaskName KartOnar-SSH-Sure -Trigger (New-ScheduledTaskTrigger -Once -At $son) -Principal $hesap -Action $eylem -Settings $ayar -Force | Out-Null");
        }

        /// <summary>
        /// Eski adlı (DeneyapOnar) kuralları yeni ada taşır ve görevleri yeni kapatma betiğiyle yeniden kaydeder.
        /// Süre görevinin tetikleyicisi korunur; açık destek oturumu kesilmez. Betik tekrar çalıştırılabilir.
        /// Hata olursa destek kapatılır. Geçiş veya kapatma tamamlandıysa true döner.
        /// </summary>
        public bool EskiAdlariGecir()
        {
            try
            {
                Adim("Eski adlı SSH görevlerini ve kurallarını taşı", () =>
                {
                    var betik = ortam.KapatBetigiHazirla();
                    ortam.Ps(GecisBetigi(betik));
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

        internal static string GecisBetigi(string betik)
        {
            using (var akim = typeof(UzakDestek).Assembly.GetManifestResourceStream("ad-gecisi.ps1"))
            using (var okuyucu = new StreamReader(akim))
                return GorevOrtak(betik) + okuyucu.ReadToEnd();
        }

        public void Kapat()
        {
            Adim("Kapatma betiğini hazırla", () => ortam.KapatBetigiHazirla());
            Adim("SSH desteğini kapat", ortam.KapatBetigiCalistir);
        }

        public const string TunelGorevi = "KartOnar-SSH-Tunel";

        public void Ac() => Ac("auto");

        public void Ac(string protokol)
        {
            if (protokol != "auto" && protokol != "http2") throw new ArgumentException(nameof(protokol));
            var mevcut = DurumOku();
            if (mevcut.TunelAdresi != null && mevcut.Bitis > saat().LocalDateTime)
            {
                Adim("SSH süresini yenile", () => Gorevler(ortam.KapatBetigiHazirla(), yalnizSure: true));
                return;
            }
            Adim("OpenSSH kurulum durumunu denetle", OnKontrol);
            string betik = null;
            Adim("Kapatma betiğini hazırla", () => betik = ortam.KapatBetigiHazirla());
            const string engel = "KartOnar-SSH-Hazirlik";
            try
            {
                // Yerel TCP engeli, eski bir tünelin loopback erişimini kesmez.
                ortam.TunelDurdur();
                Adim("İlk başlatma sırasında TCP 22 erişimini engelle", () => ortam.Ps(
                    "Get-NetFirewallRule -Name " + engel + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule; " +
                    "New-NetFirewallRule -Name " + engel + " -DisplayName " + engel +
                    " -Action Block -Direction Inbound -Protocol TCP -LocalPort 22 -Profile Any | Out-Null"));
                Adim("SSH dizinini güvenli hale getir", () => ortam.SshDizininiSertlestir(Durdur));
                Adim("OpenSSH kurulumunu kontrol et", Kur);
                Adim("Hizmet öncesi SSH izinlerini doğrula", () => ortam.SshDizininiSertlestir(Durdur));
                Adim("İlk yapılandırmayı oluştur", () =>
                {
                    if (!ortam.AyarVar) Durdur();
                    ortam.Ps("if ((Get-Service sshd).Status -ne 'Running') { Start-Service sshd }");
                    if (!ortam.AyarVar) throw new FileNotFoundException("sshd başlatıldı ancak sshd_config oluşmadı.");
                });
                Adim("Anahtar, ACL ve sshd_config denetimi", () => ortam.AyarVeAnahtarYaz(Ayarla, Anahtar, HizmetYolu));
                Adim("TCP 22 erişimini yerel ağla sınırla", () => ortam.Ps(@"
Get-NetFirewallRule -Direction Inbound -Action Allow -Enabled True | Where-Object {
    $f = $_ | Get-NetFirewallPortFilter
    $f.Protocol -in 'TCP','6','Any' -and $f.LocalPort -contains '22'
} | Disable-NetFirewallRule | Out-Null
Get-NetFirewallRule -Name KartOnar-SSH -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -Name KartOnar-SSH -DisplayName 'KartOnar SSH' -Direction Inbound -Action Allow -Profile Any -Protocol TCP -LocalPort 22 -RemoteAddress LocalSubnet | Out-Null"));
                Adim("Açılış ve süre görevlerini kaydet", () => Gorevler(betik));
                Adim("SSH hizmetini yeniden başlat", () => ortam.Ps("Set-Service sshd -StartupType Manual; Restart-Service sshd"));
                Adim("Yerel ağ erişimini aç", () => ortam.Ps(@"
if ((Get-Service sshd).Status -ne 'Running') { throw 'sshd baslatilamadi' }
if (Get-NetFirewallProfile -PolicyStore ActiveStore | Where-Object Enabled -ne 'True') { throw 'Windows Guvenlik Duvari kapali' }
$kural = Get-NetFirewallRule -Name KartOnar-SSH -PolicyStore ActiveStore
if ($kural.Enabled -ne 'True' -or ($kural | Get-NetFirewallAddressFilter).RemoteAddress -notcontains 'LocalSubnet') {
    throw 'Yerel ag kurali dogrulanamadi'
}
Remove-NetFirewallRule -Name " + engel));
            }
            catch
            {
                try { Kapat(); }
                catch (Exception hata) { log(GunlukSatiri.KapatmaHatasi(hata.Message)); }
                throw;
            }

            try
            {
                log("Cloudflare tüneli açılıyor.");
                var adres = TunelPlani.TunelUrlAyristir(ortam.TunelBaslat(protokol));
                if (adres == null) throw new InvalidDataException("Tünel adresi bulunamadı.");
                ortam.TunelAdresiYaz(adres);
                log("Tünel açıldı.");
            }
            catch (Exception hata)
            {
                log("Yerel ağ SSH açık · Tünel açılamadı. " + hata.Message);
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
