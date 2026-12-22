using System;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal sealed partial class WindowsSshOrtami : ISshOrtami
    {
        public static TcpConnectionInformation[] BaglantilariOku() =>
            IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();

        private static readonly string veri = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        private static readonly string kok = KorumaliDizin.Kok;
        private static readonly string ssh = Path.Combine(veri, "ssh");
        private static readonly string betik = Path.Combine(kok, "kapat.ps1");
        private readonly Action<string> log;
        private readonly IKomut komut;
        private readonly WindowsHizmeti sshd = new WindowsHizmeti("sshd", SureSiniri);
        private readonly SureHizmeti sureHizmeti = new SureHizmeti(UzakDestek.SureHizmetiAdi);
        private readonly TunelHizmeti tunelHizmeti = new TunelHizmeti(UzakDestek.TunelAdi);

        public WindowsSshOrtami(Action<string> log = null)
        {
            this.log = log ?? (_ => { });
            komut = new Komut(this.log);
        }

        private string Ps(string kod, string modul) => Ps(komut, kod, log, modul);

        // Adımların içindeki hizmet süreleri günlükte ayrı görünür.
        private void Hizmet(string islem, Action yap)
        {
            var saat = Stopwatch.StartNew();
            try { yap(); }
            finally { log("sshd hizmeti • " + islem + " • " + saat.ElapsedMilliseconds + " ms"); }
        }

        public void HizmetiDurdur() => Hizmet("durdurma", sshd.Durdur);

        public int HizmetSorguKoduOku() => sshd.SorguKodu();

        public string OpenSshDurumuOku() => Ps("(Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State", "Dism");

        public string HizmetYoluOku() => sshd.Yol();

        public void HazirlikEngeliKoy() => Ps(HazirlikEngeliKoyBetigi, "NetSecurity");

        public void YerelAgKuraliniAyarla() => Ps(YerelAgKuraliniAyarlaBetigi, "NetSecurity");

        public void YerelAgiDogrulaVeEngeliKaldir()
        {
            SureIzleniyorDogrula();
            Ps(YerelAgiDogrulaVeEngeliKaldirBetigi, "NetSecurity");
            // Bu arada başlayan kapatma sshd yeniden açılmadan önce geçmiş olabilir. Hata, desteği kapattırır.
            SureIzleniyorDogrula();
        }

        // Yedek görev de kapatmayı başlatabilir. Önce bitmesi beklenir; süreyi izleyen kalmadıysa hata verilir.
        private void SureIzleniyorDogrula()
        {
            var kilit = Path.Combine(kok, KapatmaKilidi.Dosya);
            Yollar.BaglantiEngelle(kilit);
            KapatmaKilidi.Bekle(kilit, TimeSpan.FromMinutes(2));
            if (!(sureHizmeti.BitisOku() > DateTime.Now))
                throw new InvalidOperationException("Destek süresini izleyen hizmet çalışmıyor.");
        }

        public void HizmetiYenidenBaslat() => Hizmet("yeniden başlatma", sshd.ElleBaslatYapVeYenidenBaslat);

        public void HizmetiBaslat() => Hizmet("başlatma", sshd.Baslat);

        // Önce hizmet: başlamazsa görevlerdeki eski süre uzatılmaz.
        public void KapanisGorevleriniKaydet(string betik, DateTimeOffset bitis)
        {
            sureHizmeti.Baslat(SureHizmetiExesi(), betik, bitis);
            Ps(KapanisGorevleriBetigi(betik, bitis), "ScheduledTasks");
        }

        // Program exe'nin gömülü kaynağından yazılır. Çalışan exe'nin diskteki kopyası, öğrencinin
        // değiştirebildiği bir klasörde olabileceği için kaynak olarak kullanılmaz.
        private static string SureHizmetiExesi()
        {
            var program = Kaynak("KartOnar-Destek.exe");
            string sha;
            using (var hash = SHA256.Create())
                sha = BitConverter.ToString(hash.ComputeHash(program)).Replace("-", "").ToLowerInvariant();
            var dizin = Path.Combine(kok, "cache", sha);
            var exe = Path.Combine(dizin, "KartOnar-Destek.exe");
            Yollar.BaglantiEngelle(exe);
            KorumaliDizin.Kilitle(dizin);
            KorumaliDizin.Dogrula(dizin);
            var gecerli = false;
            if (File.Exists(exe))
                try
                {
                    PaketDeposu.Dogrula(exe, sha);
                    gecerli = true;
                }
                catch (InvalidDataException) { }
            if (!gecerli) Yaz(exe, program, aday => PaketDeposu.Dogrula(aday, sha));
            KorumaliDizin.Dogrula(exe);
            return exe;
        }

        public bool EskiAdVar() => EskiAdBul();

        public void EskiAdlariGecir(string betik) => Ps(GecisBetigi(betik), "NetSecurity, ScheduledTasks");

        private static FileSecurity Izin()
        {
            var acl = new FileSecurity();
            acl.SetAccessRuleProtection(!UzakDestek.Acl.Miras, false);
            acl.SetOwner(new SecurityIdentifier(UzakDestek.Yoneticiler));
            foreach (var sid in UzakDestek.Acl.TamYetkili)
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid),
                    FileSystemRights.FullControl, AccessControlType.Allow));
            return acl;
        }

        private static bool Guvenilir(FileSystemSecurity acl) => KorumaliDizin.Guvenilir(acl);

        public void SshDizininiSertlestir(Action durdur)
        {
            KorumaliDizin.KoruVeAyir(ssh, log, durdur);
            // Miras değişmeden önce yazılabilir dosyaları belirle.
            var supheli = Directory.Exists(ssh) ? SshDosyalari().Where(Guvenilmez).ToArray() : Array.Empty<string>();
            KorumaliDizin.Kilitle(ssh);
            if (!Guvenilir(Directory.GetAccessControl(ssh)))
                throw new UnauthorizedAccessException("SSH dizininin sahipliği veya izinleri doğrulanamadı.");
            foreach (var yol in supheli.Union(SshDosyalari().Where(Guvenilmez), StringComparer.OrdinalIgnoreCase).ToArray())
            {
                durdur();
                Yollar.BaglantiEngelle(yol);
                var yedek = yol + "." + Guid.NewGuid().ToString("N") + ".bak";
                File.Move(yol, yedek);
                log("Güvenilmeyen SSH dosyası ayrıldı: " + yedek);
            }
        }

        private static System.Collections.Generic.IEnumerable<string> SshDosyalari() =>
            new[] { Path.Combine(ssh, "sshd_config"), Path.Combine(ssh, "administrators_authorized_keys") }
                .Concat(Directory.GetFiles(ssh, "ssh_host_*_key"))
                .Concat(Directory.GetFiles(ssh, "ssh_host_*_key.pub"));

        private static bool Guvenilmez(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            return File.Exists(yol) && !Guvenilir(File.GetAccessControl(yol));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string kaynak, string hedef, uint secenekler);

        private static void Yaz(string yol, byte[] veri, Action<string> dogrula = null)
        {
            Yollar.BaglantiEngelle(yol);
            var gecici = yol + "." + Guid.NewGuid().ToString("N");
            try
            {
                using (var akim = new FileStream(gecici, FileMode.CreateNew, FileSystemRights.FullControl,
                    FileShare.None, 4096, FileOptions.None, Izin()))
                    akim.Write(veri, 0, veri.Length);
                if (!Guvenilir(File.GetAccessControl(gecici)))
                    throw new UnauthorizedAccessException("Dosya izinleri doğrulanamadı: " + yol);
                dogrula?.Invoke(gecici);
                if (!MoveFileEx(gecici, yol, 1 | 8))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { if (File.Exists(gecici)) File.Delete(gecici); }
        }

        private static byte[] Kaynak(string ad)
        {
            using (var akim = typeof(WindowsSshOrtami).Assembly.GetManifestResourceStream(ad))
            using (var bellek = new MemoryStream())
            {
                akim.CopyTo(bellek);
                return bellek.ToArray();
            }
        }

        public bool SilinmeBayragiVar() =>
            (int?)Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\sshd", "DeleteFlag", 0) == 1;

        public void OpenSshMsiKullan(Action<Func<string, int>> kur)
        {
            var dosya = Path.Combine(kok, Guid.NewGuid().ToString("N") + ".msi");
            Yaz(dosya, Kaynak("OpenSSH.msi"));
            try
            {
                using (var kilit = File.OpenRead(dosya))
                {
                    PaketDeposu.Dogrula(dosya, Manifest.Oku().Bul("Win32-OpenSSH").sha256);
                    var msi = Komut.SistemAraci("msiexec.exe");
                    kur(kip =>
                    {
                        var arg = kip + " \"" + dosya + "\" /qn /norestart";
                        var kod = komut.HamCalistir(new KomutIstegi(KomutAraci.MsiKur, msi, arg)
                        {
                            LogMetni = "msiexec " + arg,
                            SureSiniri = SureSiniri,
                            CiktiyiLogla = false
                        }).Kod;
                        return kod;
                    });
                }
            }
            finally { File.Delete(dosya); }
        }

        public bool AyarVar => File.Exists(Path.Combine(ssh, "sshd_config"));

        public void AyarVeAnahtarYaz(Func<string, string, string> ayarla, string anahtarMetni, Func<string> hizmetYolu)
        {
            var ayar = Path.Combine(ssh, "sshd_config");
            var anahtar = Path.Combine(ssh, "administrators_authorized_keys");
            Yollar.BaglantiEngelle(ayar);
            Yollar.BaglantiEngelle(anahtar);
            var grup = new SecurityIdentifier(UzakDestek.Yoneticiler).Translate(typeof(NTAccount))
                .Value.Split('\\').Last().ToLowerInvariant();
            var metin = ayarla(File.ReadAllText(ayar), grup);
            foreach (var yol in new[] { ayar, anahtar })
                if (File.Exists(yol)) Yaz(yol + "." + Guid.NewGuid().ToString("N") + ".bak", File.ReadAllBytes(yol));
            var exe = hizmetYolu();
            Yaz(ayar, new UTF8Encoding(false).GetBytes(metin), aday =>
                komut.Calistir(new KomutIstegi(KomutAraci.Varsayilan, exe, "-t -f \"" + aday + "\"")
                {
                    LogMetni = "",
                    SureSiniri = SureSiniri,
                    CiktiyiLogla = false
                }));
            Yaz(anahtar, Encoding.ASCII.GetBytes(anahtarMetni + "\r\n"));
        }

        public string KapatBetigiHazirla()
        {
            KorumaliDizin.Kilitle(kok);
            Yaz(betik, Kaynak("kapat.ps1"));
            return betik;
        }

        public void KapatBetigiCalistir() => KapatBetigiCalistir(false);
        public void TunelDurdur() => KapatBetigiCalistir(true);

        private void KapatBetigiCalistir(bool yalnizTunel)
        {
            var istek = new KomutIstegi(KomutAraci.PowerShell, ps,
                "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + betik + "\"" +
                (yalnizTunel ? " -YalnizTunel" : ""))
            {
                SureSiniri = SureSiniri,
                CiktiyiLogla = false
            };
            var sonuc = komut.HamCalistir(istek);
            // Kapatma başarısız olsa da adım süreleri günlüğe yazılır.
            SureleriYaz(sonuc.Cikti, "Kapatma sureleri: ");
            KomutPolitikasi.Uygula(istek, sonuc, log);
        }

        private void SureleriYaz(string cikti, string bas)
        {
            foreach (var satir in cikti.Split('\r', '\n').Where(s => s.StartsWith(bas, StringComparison.Ordinal)))
                log(satir);
        }

        private static readonly string tunel = Path.Combine(kok, "tunel.txt");

        // SSH adımlarıyla aynı anda çalışır. Satırları karışmasın diye sınıfın log ve komut alanlarını kullanmaz.
        public string TunelProgramiHazirla(Action<string> log, Action<IndirmeDurumu> indirme, CancellationToken iptal)
        {
            var komut = new Komut(log, iptal);
            var paket = Manifest.Oku().Bul("cloudflared");
            var windows = new WindowsOnarimOrtami();
            var depo = new PaketDeposu(windows.PayloadDizini, Path.Combine(kok, "cache"),
                (url, hedef) =>
                {
                    if (indirme != null) log(GunlukSatiri.Indiriliyor(url));
                    var basla = DateTime.Now;
                    try
                    {
                        windows.Indir(url, hedef, iptal, d =>
                        {
                            if (indirme == null || d.Son) log(d.Metin);
                            indirme?.Invoke(d);
                        }, paket.size);
                    }
                    // Bu satırlar SSH adımları bitince yazılır; gerçek saatler metindedir.
                    finally { log(GunlukSatiri.IndirmeSaatleri("internet", basla, DateTime.Now)); }
                }, iptal: iptal);
            var exe = depo.Al(paket, hedef =>
            {
                var basla = DateTime.Now;
                try
                {
                    var kod = Encoding.ASCII.GetString(Kaynak("yerel.ps1"));
                    return Ps(komut, "& {\n" + kod + "\n} -Paket tunel -Hedef '" + hedef.Replace("'", "''") +
                        "' -Sha '" + paket.sha256 + "'", log).Trim() == "True";
                }
                catch (Exception hata) when (!iptal.IsCancellationRequested)
                {
                    log("Yerel indirme başarısız. " + hata.Message);
                    return false;
                }
                finally { log(GunlukSatiri.IndirmeSaatleri("yerel ağ", basla, DateTime.Now)); }
            });
            if (indirme != null) log(GunlukSatiri.Dogrulandi(exe));
            return exe;
        }

        public string TunelBaslat(string exe, string protokol)
        {
            KorumaliDizin.Dogrula(exe);
            SureyiHizmeteTasi();
            var gunluk = Path.Combine(KorumaliDizin.LogDizini, "tunel.log");
            Yollar.BaglantiEngelle(gunluk);
            return tunelHizmeti.Baslat("\"" + exe + "\" tunnel --no-autoupdate --url ssh://127.0.0.1:22 --logfile \"" +
                gunluk + "\" --protocol " + protokol, gunluk, TimeSpan.FromSeconds(60), () =>
                {
                    SureIzleniyorDogrula();
                    if (!sshd.CalisiyorMu()) throw new InvalidOperationException("SSH kapatıldı.");
                }, log);
        }

        // Destek eski sürümle açıldıysa süre yalnız görevdedir ve diskteki kapat.ps1 tünel hizmetini tanımaz.
        // Kalan süre uzatılmadan hizmete geçer; eski tünel görevi varsa kaldırılır.
        private void SureyiHizmeteTasi()
        {
            if (sureHizmeti.BitisOku() != null) return;
            dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            zamanlayici.Connect();
            var bitis = GorevBitisi(zamanlayici) as DateTime?;
            if (!(bitis > DateTime.Now)) throw new InvalidOperationException("SSH süresi doldu.");
            KapanisGorevleriniKaydet(KapatBetigiHazirla(), new DateTimeOffset(bitis.Value));
            TunelDurdur();
        }

        public void TunelAdresiYaz(string adres) => Yaz(tunel, Encoding.ASCII.GetBytes(adres));

        public SshDurumAnlik DurumOku()
        {
            var ipler = NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up)
                .SelectMany(a => a.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                .ToArray();
            var durum = new SshDurumAnlik { MakineAdi = Environment.MachineName, Ipler = ipler };
            try
            {
                durum.WifiCiktisi = new Komut().Calistir(new KomutIstegi(KomutAraci.Netsh, Komut.SistemAraci("netsh.exe"), "wlan show interfaces")
                {
                    SureSiniri = TimeSpan.FromSeconds(15),
                    CiktiyiLogla = false
                }).Cikti;
            }
            catch (Exception) { /* Konum izni veya WLAN hizmeti olmayabilir. */ }
            using (var servis = new ServiceController("sshd"))
            {
                try { durum.HizmetAcik = servis.Status == ServiceControllerStatus.Running; }
                catch (InvalidOperationException hata) when ((hata.InnerException as System.ComponentModel.Win32Exception)?.NativeErrorCode == 1060)
                { return durum; }
            }
            if (durum.HizmetAcik)
            {
                dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                zamanlayici.Connect();
                try { durum.Bitis = sureHizmeti.BitisOku(); }
                catch (Exception hata) { log("Destek süresi okunamadı. " + hata.Message); }
                // Hizmeti kurmayan eski sürüm veya pilot betiği süreyi yalnız görevde tutar.
                if (durum.Bitis == null) durum.Bitis = GorevBitisi(zamanlayici);
                durum.TunelDenenmis = File.Exists(tunel);
                if (durum.TunelDenenmis)
                {
                    try
                    {
                        KorumaliDizin.Dogrula(tunel);
                        var boyut = new FileInfo(tunel).Length;
                        if (boyut > 0 && boyut <= 100 && (tunelHizmeti.CalisiyorMu() ||
                            (int)zamanlayici.GetFolder(@"\").GetTask(UzakDestek.TunelAdi).State == 4))
                            durum.TunelAdresi = File.ReadAllText(tunel);
                    }
                    catch (FileNotFoundException) { }
                    catch (COMException hata) when (hata.ErrorCode == unchecked((int)0x80070002)) { }
                    catch (Exception hata) { log("Tünel durumu okunamadı. " + hata.Message); }
                }
            }
            return durum;
        }
    }
}
