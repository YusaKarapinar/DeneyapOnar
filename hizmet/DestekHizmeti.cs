using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

namespace KartOnar
{
    /// <summary>
    /// Uzak destek açıkken çalışan geçici hizmet. Süre dolunca kapat.ps1'i çalıştırır; betik bu hizmeti de kaldırır.
    /// Windows enerji tasarrufunda SYSTEM görevlerini erteleyebildiği için süre Görev Zamanlayıcı'ya bırakılmaz.
    /// </summary>
    internal sealed class DestekHizmeti : ServiceBase
    {
        private const int DenetimAraligi = 2000, YenidenDenemeAraligi = 60000, KapatmaSiniri = 600000;
        private readonly ManualResetEvent dur = new ManualResetEvent(false);
        private readonly string betik;

        private DestekHizmeti(string ad, string betik)
        {
            ServiceName = ad;
            AutoLog = false;
            this.betik = betik;
        }

        /// <param name="args">Hizmet adı ve kapat.ps1 yolu. İkisi de hizmet kaydından gelir.</param>
        private static int Main(string[] args)
        {
            if (args.Length != 2) return 1;
            Run(new DestekHizmeti(args[0], args[1]));
            return 0;
        }

        // Ön plan iş parçacığı: kapat.ps1 hizmeti durdurunca süreç, betik bitene kadar yaşar.
        protected override void OnStart(string[] args) => new Thread(Bekle).Start();

        protected override void OnStop() => dur.Set();

        private void Bekle()
        {
            int aralik;
            do
            {
                aralik = DenetimAraligi;
                if (!SureDoldu()) continue;
                if (Kapat())
                {
                    // Betik hizmeti kaldırmadıysa (eski sürümün betiği) aynı işi yineleme.
                    if (!dur.WaitOne(0)) Stop();
                    return;
                }
                aralik = YenidenDenemeAraligi;
            } while (!dur.WaitOne(aralik));
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        // Duvar saati ve açılıştan beri geçen süre ayrı ayrı sınırdır; önce dolan geçerlidir. İkisi de uykuyu sayar,
        // ikincisi saat geri alınınca değişmez. Değerler geçici (volatile) anahtardadır: bilgisayar yeniden
        // başlayınca kaybolur ve destek hemen kapatılır.
        private bool SureDoldu()
        {
            try
            {
                using (var anahtar = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\" + ServiceName + @"\Sure"))
                    return !(anahtar?.GetValue("Bitis") is long bitis) || DateTime.UtcNow.Ticks >= bitis ||
                        !(anahtar.GetValue("BitisTik") is long tik) || (long)GetTickCount64() >= tik;
            }
            catch (Exception) { return true; }
        }

        private bool Kapat()
        {
            try
            {
                Yaz("Kapatma başladı.");
                using (var surec = new Process())
                {
                    surec.StartInfo = new ProcessStartInfo(
                        Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                        "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + betik + "\"")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    surec.OutputDataReceived += (s, e) => Yaz(e.Data);
                    surec.ErrorDataReceived += (s, e) => Yaz(e.Data);
                    surec.Start();
                    surec.BeginOutputReadLine();
                    surec.BeginErrorReadLine();
                    if (!surec.WaitForExit(KapatmaSiniri))
                    {
                        surec.Kill();
                        Yaz("Kapatma zaman aşımına uğradı.");
                        return false;
                    }
                    surec.WaitForExit();
                    Yaz("Kapatma bitti, çıkış " + surec.ExitCode + ".");
                    return surec.ExitCode == 0;
                }
            }
            catch (Exception hata)
            {
                Yaz("Kapatma çalıştırılamadı. " + hata.Message);
                return false;
            }
        }

        // Günlük yalnız bilgidir; yazılamaması kapatmayı bozmaz.
        private void Yaz(string satir)
        {
            if (string.IsNullOrEmpty(satir)) return;
            try
            {
                lock (dur)
                    File.AppendAllText(Path.Combine(Path.GetDirectoryName(betik), "logs", "destek-hizmeti.log"),
                        DateTime.Now.ToString("s") + " " + satir + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
