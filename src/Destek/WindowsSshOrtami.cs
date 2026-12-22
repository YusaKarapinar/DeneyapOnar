using System;
using System.Globalization;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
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
        private static readonly string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        private static readonly TimeSpan SureSiniri = TimeSpan.FromMinutes(10);
        private readonly Action<string> log;
        private readonly IKomut komut;

        public WindowsSshOrtami(Action<string> log = null)
        {
            this.log = log ?? (_ => { });
            komut = new Komut(this.log);
        }

        private string Ps(string kod) => Ps(komut, kod);

        private static string Ps(IKomut komut, string kod)
        {
            var metin = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                // trap içinde yalın throw asıl hatayı "ScriptHalted" yapar; break onu korur.
                "trap { $e = $_.Exception; while ($e) { if ($e.NativeErrorCode -eq 1072) { exit 1072 }; $e = $e.InnerException }; break }; " + kod;
            return komut.Calistir(new KomutIstegi(KomutAraci.PowerShell, ps,
                "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(metin)))
            {
                LogMetni = kod,
                SureSiniri = SureSiniri,
                CiktiyiLogla = false
            }).Cikti;
        }

        public void HizmetiDurdur() => Ps("if ((Get-Service sshd -ErrorAction SilentlyContinue).Status -eq 'Running') { Stop-Service sshd -Force }");

        public int HizmetSorguKoduOku() => int.Parse(Ps(@"& ""$env:SystemRoot\System32\sc.exe"" qc sshd | Out-Null
$LASTEXITCODE"), CultureInfo.InvariantCulture);

        public string OpenSshDurumuOku() => Ps("(Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State");

        public string HizmetYoluOku() => Ps("(Get-CimInstance Win32_Service -Filter 'Name=''sshd''').PathName");

        public void HazirlikEngeliKoy() => Ps(HazirlikEngeliKoyBetigi);

        public void YerelAgKuraliniAyarla() => Ps(YerelAgKuraliniAyarlaBetigi);

        public void YerelAgiDogrulaVeEngeliKaldir() => Ps(YerelAgiDogrulaVeEngeliKaldirBetigi);

        public void HizmetiYenidenBaslat() => Ps("Set-Service sshd -StartupType Manual; Restart-Service sshd");

        public void HizmetiBaslat() => Ps("if ((Get-Service sshd).Status -ne 'Running') { Start-Service sshd }");

        public void KapanisGorevleriniKaydet(string betik, DateTimeOffset bitis) =>
            Ps(KapanisGorevleriBetigi(betik, bitis));

        public void EskiAdlariGecir(string betik) => Ps(GecisBetigi(betik));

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

        private void KapatBetigiCalistir(bool yalnizTunel) =>
            komut.Calistir(new KomutIstegi(KomutAraci.PowerShell, ps,
                "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + betik + "\"" +
                (yalnizTunel ? " -YalnizTunel" : ""))
            {
                SureSiniri = SureSiniri,
                CiktiyiLogla = false
            });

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
                    windows.Indir(url, hedef, iptal, d =>
                    {
                        if (indirme == null || d.Son) log(d.Metin);
                        indirme?.Invoke(d);
                    }, paket.size);
                }, iptal: iptal);
            var exe = depo.Al(paket, hedef =>
            {
                try
                {
                    var kod = Encoding.ASCII.GetString(Kaynak("yerel.ps1"));
                    return Ps(komut, "& {\n" + kod + "\n} -Paket tunel -Hedef '" + hedef.Replace("'", "''") +
                        "' -Sha '" + paket.sha256 + "'").Trim() == "True";
                }
                catch (Exception hata) when (!iptal.IsCancellationRequested)
                {
                    log("Yerel indirme başarısız. " + hata.Message);
                    return false;
                }
            });
            if (indirme != null) log(GunlukSatiri.Dogrulandi(exe));
            return exe;
        }

        public string TunelBaslat(string exe, string protokol)
        {
            KorumaliDizin.Dogrula(exe);
            Yollar.BaglantiEngelle(Path.Combine(KorumaliDizin.LogDizini, "tunel.log"));
            var cikti = Ps("& {\n" + Encoding.UTF8.GetString(Kaynak("tunel.ps1")) +
                "\n} -Exe '" + exe.Replace("'", "''") + "' -Protokol '" + protokol.Replace("'", "''") + "'").Trim();
            foreach (var satir in cikti.Split('\r', '\n').Where(s => s.StartsWith("Tunel sureleri: ", StringComparison.Ordinal)))
                log(satir);
            return cikti;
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
                try { durum.Bitis = (DateTime)zamanlayici.GetFolder(@"\").GetTask("KartOnar-SSH-Sure").NextRunTime; }
                catch (System.Runtime.InteropServices.COMException) { }
                catch (System.IO.FileNotFoundException) { }
                durum.TunelDenenmis = File.Exists(tunel);
                if (durum.TunelDenenmis)
                {
                    try
                    {
                        KorumaliDizin.Dogrula(tunel);
                        var boyut = new FileInfo(tunel).Length;
                        if (boyut > 0 && boyut <= 100 &&
                            (int)zamanlayici.GetFolder(@"\").GetTask(UzakDestek.TunelGorevi).State == 4)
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
